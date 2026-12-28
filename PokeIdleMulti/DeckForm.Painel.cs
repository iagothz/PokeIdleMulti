using System.Text.Json.Nodes;
using Microsoft.Data.Sqlite;
using PokeIdleDeck.Painel.Analise;
using PokeIdleDeck.Painel.Apresentacao;
using PokeIdleDeck.Painel.Automacao;
using PokeIdleDeck.Painel.Catalogos;
using PokeIdleDeck.Painel.Configuracao;
using PokeIdleDeck.Painel.Conta;
using PokeIdleDeck.Painel.Dominio;
using PokeIdleDeck.Painel.Dominio.Sessao;
using PokeIdleDeck.Painel.Persistencia;
using PokeIdleDeck.Painel.Protocolo;
using PokeIdleDeck.Painel.Registro;

namespace PokeIdleMulti;

internal sealed partial class DeckForm
{
    private ImportadorExtensao _importador = null!;

    private static string VersaoDeck => Application.ProductVersion.Split('+')[0];

    private string RaizDoBackup() => _selfTest ? Path.Combine(_root, "downloads") : PastaDownloads.Caminho();

    private void AbrirPasta(string pasta)
    {
        try
        {
            Directory.CreateDirectory(pasta);
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe", $"\"{pasta}\"") { UseShellExecute = true });
        }
        catch (Exception erro) when (erro is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        {
            _logPainel.Error("Falha ao abrir a pasta", new Dictionary<string, object?> { ["tipo"] = erro.GetType().Name, ["hresult"] = erro.HResult });
            DeckBox.Show(this, $"Não foi possível abrir a pasta:{Environment.NewLine}{erro.Message}", Text);
        }
    }

    private async Task ImportarComSegurancaAsync(int conta, bool forcar)
    {
        try
        {
            await _importador.ImportarAsync(conta, _panes[conta].Core, _servicos[conta], forcar);
        }
        catch (Exception erro)
        {
            _logPainel.Error("Falha inesperada na importação da extensão", new Dictionary<string, object?> { ["conta"] = conta + 1, ["tipo"] = erro.GetType().Name });
            _servicos[conta].FalharImportacao("erro inesperado");
        }
    }

    private void AgendarImportacao(int conta, TimeSpan espera)
    {
        if (IsDisposed || !IsHandleCreated)
            return;
        BeginInvoke(async () =>
        {
            await Task.Delay(espera);
            if (!IsDisposed)
                await ImportarComSegurancaAsync(conta, false);
        });
    }

    private void CriarPainel()
    {
        var pasta = Path.Combine(_root, "painel");
        if (_selfTest && Directory.Exists(pasta))
            Directory.Delete(pasta, true);
        if (_selfTest)
        {
            Directory.CreateDirectory(_root);
            File.WriteAllText(Path.Combine(_root, "painel.json"), "{\"sessaoMinimaMs\":0}");
        }
        var (config, avisos) = ConfigPainel.Carregar(Path.Combine(_root, "painel.json"));
        _configPainel = config;
        _logArquivoPainel = new LogArquivoRotativo(Path.Combine(pasta, "logs"), config.NivelLog, config.Logs.MaxBytesPorSegmento, config.Logs.MaxSegmentos);
        _logPainel = _logArquivoPainel.ComModulo("deck");
        foreach (var aviso in avisos)
            _logPainel.Warn(aviso);
        _importador = new ImportadorExtensao(_logArquivoPainel.ComModulo("importacao"), _selfTest ? ["https://deck.test"] : ["https://pokeidle.io"]);
        _importador.ExtensaoDesligada += _ => RefreshExtensionButtonsAsync().ContinueWith(t => _logPainel.Error("Falha ao atualizar os botões de extensão", null, t.Exception), TaskContinuationOptions.OnlyOnFaulted);
        var raizBackup = RaizDoBackup();
        var rotuloBackup = GravadorBackup.RotuloDa(raizBackup, PastaDownloads.Caminho());
        for (int i = 0; i < Accounts; i++)
        {
            int indice = i;
            var pane = _panes[i];
            var servico = new ServicoConta(i, pasta, _logArquivoPainel, pane.PostarNoPainelAsync, config)
            {
                RaizBackup = raizBackup,
                RotuloBackup = rotuloBackup,
                Versao = VersaoDeck,
            };
            pane.PainelMensagem += (_, bruto) => servico.ReceberDaPagina(bruto);
            pane.PaginaReiniciando += _ =>
            {
                servico.ReiniciarPagina();
                AgendarImportacao(indice, TimeSpan.FromSeconds(20));
            };
            servico.BancoAberto += () => AgendarImportacao(indice, TimeSpan.FromSeconds(5));
            servico.Mudou += instantaneo =>
            {
                if (IsDisposed || !IsHandleCreated)
                    return;
                BeginInvoke(() =>
                {
                    MostrarPausa();
                    if (_config.PainelConta == indice)
                        _painel.Mostrar(instantaneo);
                });
            };
            _servicos[i] = servico;
        }
        _painel.Width = _config.PainelLargura;
        _painel.Log = _logPainel.ComModulo("painel");
        _painel.Consulta = _servicos[_config.PainelConta];
        _painel.MostrarContas(_config.AccountNames, _config.PainelConta);
        IniciarAbaLives();
        _painel.Aba = _config.PainelAba;
        _painel.DetalhesSessao = _config.PainelSessaoDetalhes;
        _painel.MetaAlterada += nivel => _servicos[_config.PainelConta].DefinirMetaTreinador(nivel);
        _painel.FiltrosHunts = FiltrosHuntsDoConfig();
        _painel.FiltrosHuntsAlterados += f =>
        {
            _config.PainelHuntsCriterio = f.Criterio == Criterio.Xp ? "xp" : "lucro";
            _config.PainelHuntsSoLiberadas = f.SoLiberadas;
            _config.PainelHuntsComBonus = f.ComBonus;
            _config.PainelHuntsFonte = f.Fonte;
            _config.PainelHuntsAvancado = f.Avancado;
            SaveConfig();
        };
        _painel.AvisoSazonalConfirmado += desde => _servicos[_config.PainelConta].ConfirmarAvisoSazonal(desde);
        _painel.TopCatchPedido += () => _servicos[_config.PainelConta].PedirTopCatch(true);
        _painel.PularHuntTopCatch += slug => _servicos[_config.PainelConta].PularHuntTopCatch(slug);
        _painel.PreferenciasAutomacaoAlteradas += (mudar, nick) => _servicos[_config.PainelConta].AlterarPreferenciasAutomacao(mudar, nick);
        _painel.CancelarViagem += () => _servicos[_config.PainelConta].CancelarViagem();
        _painel.RetomarAutomacaoPedido += () => _servicos[_config.PainelConta].RetomarAutomacao();
        AbaOpcoes.Versao = VersaoDeck;
        AbaOpcoes.RaizBackup = GravadorBackup.RotuloDa(RaizDoBackup(), PastaDownloads.Caminho());
        var opcoes = _painel.Opcoes;
        opcoes.BackupAutomaticoAlterado += ligado => _servicos[_config.PainelConta].DefinirBackupAutomatico(ligado);
        opcoes.Reconectar = _config.ReconectarSozinho;
        opcoes.ReconectarAlterado += ligado =>
        {
            _config.ReconectarSozinho = ligado;
            foreach (var pane in _panes)
                pane.ReconnectOn = ligado;
            SaveConfig();
            _logPainel.Info("Reconectar sozinho alterado", new Dictionary<string, object?> { ["ligado"] = ligado });
        };
        opcoes.DefinirJanela(_config.MinimizarParaBandeja, _config.AvisosWindows);
        opcoes.JanelaAlterada += (bandeja, avisos) =>
        {
            _config.MinimizarParaBandeja = bandeja;
            _config.AvisosWindows = avisos;
            SaveConfig();
            _bandeja?.Aplicar(bandeja, avisos);
            _logPainel.Info("Bandeja e avisos alterados", new Dictionary<string, object?> { ["bandeja"] = bandeja, ["avisos"] = avisos });
        };
        _bandeja = new Bandeja(this, _logPainel.ComModulo("bandeja"));
        _bandeja.Aplicar(_config.MinimizarParaBandeja, _config.AvisosWindows);
        opcoes.FazerBackupPedido += () => _servicos[_config.PainelConta].FazerBackup();
        opcoes.ImportarBackupPedido += textos => _servicos[_config.PainelConta].ImportarBackup(textos);
        opcoes.LimparHistoricoPedido += () => _servicos[_config.PainelConta].LimparHistorico();
        opcoes.ReimportarPedido += () =>
        {
            var conta = _config.PainelConta;
            _ = ImportarComSegurancaAsync(conta, true);
        };
        opcoes.AbrirPastaBackupPedido += nick =>
        {
            var raiz = _servicos[_config.PainelConta].RaizBackup;
            if (raiz is null)
                return;
            var gravador = new GravadorBackup(raiz);
            var pasta = Backup.PastaDaConta(nick) is { } conta ? gravador.PastaDa(conta) : Path.Combine(raiz, Backup.PastaRaiz);
            AbrirPasta(pasta);
        };
        opcoes.AbrirLogsPedido += () => AbrirPasta(Path.Combine(_root, "painel", "logs"));
        _painel.ComprarAnuncioPedido += (id, preco, nick) => _servicos[_config.PainelConta].ComprarAnuncio(id, preco, nick);
        _painel.AutoVendaPedida += (ativo, nick) => _servicos[_config.PainelConta].DefinirAutoVenda(ativo, nick);
        _painel.VarrerMercadoPedido += nick => _servicos[_config.PainelConta].VarrerMercado(nick);
        _painel.PararMercadoPedido += nick => _servicos[_config.PainelConta].PararMercado(nick);
        _painel.PreferenciasMercadoAlteradas += (mudar, nick) => _servicos[_config.PainelConta].AlterarPreferenciasMercado(mudar, nick);
        _painel.ViajarPedido += slug => _servicos[_config.PainelConta].Viajar(slug);
        _painel.DetalhesAlternados += aberto =>
        {
            _config.PainelSessaoDetalhes = aberto;
            SaveConfig();
        };
        _painel.Mostrar(_servicos[_config.PainelConta].Atual);
        _painel.ContaEscolhida += EscolherContaDoPainel;
        _painel.AbaEscolhida += aba =>
        {
            _config.PainelAba = aba;
            SaveConfig();
        };
        _divisor.SplitterMoved += (_, _) =>
        {
            _config.PainelLargura = _painel.Width;
            SaveConfig();
        };
        AplicarVisibilidadePainel();
        _logPainel.Info("Painel iniciado", new Dictionary<string, object?> { ["visivel"] = _config.PainelVisivel, ["conta"] = _config.PainelConta + 1 });
    }

    private FiltrosHunts FiltrosHuntsDoConfig() => new(
        _config.PainelHuntsCriterio == "xp" ? Criterio.Xp : Criterio.Lucro,
        _config.PainelHuntsSoLiberadas,
        _config.PainelHuntsComBonus,
        _config.PainelHuntsFonte,
        _config.PainelHuntsAvancado);

    private void EscolherContaDoPainel(int conta)
    {
        _config.PainelConta = conta;
        _painel.Consulta = _servicos[conta];
        _painel.Mostrar(_servicos[conta].Atual);
        SaveConfig();
    }

    private void AlternarPainel()
    {
        _config.PainelVisivel = !_config.PainelVisivel;
        AplicarVisibilidadePainel();
        SaveConfig();
    }

    private void AplicarVisibilidadePainel()
    {
        _painel.Visible = _divisor.Visible = _config.PainelVisivel;
        _painelButton.Checked = _config.PainelVisivel;
    }

    private Bandeja? _bandeja;
    private readonly GeradorAvisos[] _avisos = Enumerable.Range(0, Accounts).Select(_ => new GeradorAvisos()).ToArray();

    private void AvisarPeloWindows()
    {
        for (var i = 0; i < Accounts; i++)
        {
            if (_panes[i].Off)
            {
                _avisos[i].Reiniciar();
                continue;
            }
            foreach (var aviso in _avisos[i].Avaliar(FotoConta.De(_servicos[i].Atual), Environment.TickCount64))
                _bandeja?.Avisar(_config.AccountNames[i], aviso.Texto);
        }
    }

    private void AtualizarPainel()
    {
        if (_painel.Visible)
            _painel.Mostrar(_servicos[_config.PainelConta].Atual);
    }

    private async Task CarregarCatalogosAsync()
    {
        var log = _logPainel.ComModulo("catalogos");
        try
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
            var (especies, itens) = await CarregadorCatalogos.CarregarAsync(_configPainel.Jogo, new FontesHttp(http, _configPainel.Jogo.Origem), log, _painelCancelamento.Token);
            foreach (var servico in _servicos.Where(s => s is not null))
                servico.DefinirCatalogos(especies, itens);
        }
        catch (OperationCanceledException) when (_painelCancelamento.IsCancellationRequested)
        {
        }
        catch (Exception erro)
        {
            log.Error("Falha ao carregar os catálogos do jogo", null, erro);
        }
    }

    private void FecharPainel()
    {
        _bandeja?.Dispose();
        _fotosLives.Dispose();
        _painelCancelamento.Cancel();
        try
        {
            if (!Task.WhenAll(_servicos.Where(s => s is not null).Select(s => s.DisposeAsync().AsTask())).Wait(TimeSpan.FromSeconds(3)))
                _logPainel.Warn("Serviços do painel não fecharam em 3 s");
        }
        catch (Exception erro)
        {
            _logPainel.Error("Falha ao fechar os serviços do painel", null, erro);
        }
        _logPainel.Info("Painel fechado");
        _logArquivoPainel?.Dispose();
    }

    private async Task SelfTestPainelAsync(Action<string, bool, string> check, Func<Func<bool>, int, Task<bool>> esperar)
    {
        const string Socket = """
            (() => {
              window.__estadoSocket = 1;
              const ws = new WebSocket('wss://deck.test/');
              Object.defineProperty(ws, 'readyState', { get: () => window.__estadoSocket, configurable: true });
              window.__enviados = [];
              window.__jogo = 0;
              ws.addEventListener('message', () => window.__jogo++);
              ws.send = d => window.__enviados.push(JSON.parse(d));
              window.__msg = o => ws.dispatchEvent(new MessageEvent('message', { data: JSON.stringify(o) }));
              return 1;
            })()
            """;
        const string Extensao = """
            (() => {
              window.__ext = 0;
              const Anterior = window.WebSocket;
              window.WebSocket = new Proxy(Anterior, {
                construct(t, a, n) { const ws = Reflect.construct(t, a, n); ws.addEventListener('message', () => window.__ext++); return ws; },
              });
              return 1;
            })()
            """;
        static string Welcome(string nick) =>
            "window.__msg({ t: 'welcome', token: 'segredo-painel', hunts: [{ slug: 'bellsprout', nome: 'Bellsprout', nivel: 1, especies: [] }], " +
            "estado: { cheio: true, nick: '" + nick + "', email: 'painel@teste.invalid', level: 7, gold: 100, huntSlug: 'bellsprout' } }); 1";
        Task<string> Eval(int conta, string script) => _panes[conta].WebView.ExecuteScriptAsync(script);
        async Task<string> Enviados(int conta) => await Eval(conta, "JSON.stringify(window.__enviados.map(m => m.t))");

        if (!_config.PainelVisivel)
            AlternarPainel();
        _painel.SelecionarConta(0);

        await Eval(0, Socket);
        await Eval(0, Welcome("teste"));
        bool chegou = await esperar(() => _servicos[0].Atual is { Nick: "teste", HuntSlug: "bellsprout", Level: 7 } && _painel.TextoStatus.Contains("Bellsprout"), 3);
        check("painel: o welcome da conta 1 chega ao serviço; o painel mostra conectado, o nick e a hunt",
            chegou && _painel.TextoStatus.StartsWith("● conectado") && _painel.TextoStatus.Contains("Bellsprout") && _painel.TextoStatus.Contains("Nv 7"),
            $"status='{_painel.TextoStatus}' nick={_servicos[0].Atual.Nick}");

        await Eval(1, Socket);
        await Eval(1, Welcome("outra"));
        await esperar(() => _servicos[1].Atual.Nick == "outra", 3);
        _painel.SelecionarConta(1);
        string mostrado = _painel.TextoStatus;
        string mandados = await Enviados(0) + await Enviados(1);
        check("painel: trocar a conta no seletor troca o que aparece e não manda nada ao jogo",
            mostrado.Contains("outra") && _config.PainelConta == 1 && mandados == "\"[]\"\"[]\"",
            $"status='{mostrado}' conta={_config.PainelConta + 1} enviados={mandados}");
        _painel.SelecionarConta(0);

        var enviado = await _servicos[0].EnviarLeituraAsync(Comando.TopCatchPedir());
        string socket = await Enviados(0);
        await Eval(0, "window.__estadoSocket = 3; 1");
        await Task.Delay(1000);
        var semConexao = await _servicos[0].EnviarLeituraAsync(Comando.TopCatchPedir());
        await Eval(0, "window.__estadoSocket = 1; 1");
        check("painel: comando vai pelo socket e volta enviado; sem socket aberto volta sem-conexao",
            enviado.Enviado && socket.Contains("topcatch.pedir") && semConexao.Motivo == MotivoRecusa.SemConexao,
            $"1º={enviado} socket={socket} 2º={semConexao}");

        await Eval(0, Extensao);
        await Eval(0, Socket);
        long antes = _servicos[0].Atual.Processadas;
        await Eval(0, "for (let i = 0; i < 25; i++) window.__msg({ t: 'estado', estado: { gold: 1000 + i } }); 1");
        bool todas = await esperar(() => _servicos[0].Atual.Processadas - antes >= 25, 3);
        await Task.Delay(300);
        string jogo = await Eval(0, "window.__jogo");
        string extensao = await Eval(0, "window.__ext");
        long painel = _servicos[0].Atual.Processadas - antes;
        check("painel: com a extensão de teste carregada, o jogo, a extensão e o painel recebem a mesma mensagem",
            todas && jogo == "25" && extensao == "25" && painel == 25 && _servicos[0].Atual.Gold == 1024,
            $"jogo={jogo} extensão={extensao} painel={painel} gold={_servicos[0].Atual.Gold}");

        int cargas = _panes[0].Loads;
        _panes[0].Reload();
        bool recarregou = await esperar(() => _panes[0].Loads > cargas && _panes[0].Status == PaneStatus.Ok, 20);
        await Eval(0, Socket);
        await Task.Delay(1000);
        var depois = await _servicos[0].EnviarLeituraAsync(Comando.TopCatchPedir());
        string socketNovo = await Enviados(0);
        check("painel: recarregar a página troca o socket acompanhado",
            recarregou && depois.Enviado && socketNovo.Contains("topcatch.pedir"),
            $"recarregou={recarregou} resultado={depois} socket={socketNovo}");

        var estado = WindowState;
        var limites = Bounds;
        WindowState = FormWindowState.Normal;
        Bounds = new Rectangle(Location, new Size(1280, 800));
        await Task.Delay(600);
        var fora = _bar.Items.Cast<ToolStripItem>()
            .Where(i => i.Available && (i.Placement != ToolStripItemPlacement.Main || !_bar.ClientRectangle.Contains(i.Bounds)))
            .Select(i => string.IsNullOrEmpty(i.Text) ? i.GetType().Name : i.Text).ToList();
        check("painel: a barra lateral mostra todos os itens, sem overflow, com a janela em 1280x800",
            !_bar.OverflowButton.Visible && fora.Count == 0,
            $"fora=[{string.Join(", ", fora)}] barra={_bar.Bounds} janela={Bounds.Size}");
        Bounds = limites;
        WindowState = estado;

        string banco = Path.Combine(_root, "painel", NomeArquivoConta.De("teste"));
        string pastaLogs = Path.Combine(_root, "painel", "logs");
        var arquivos = Directory.Exists(pastaLogs) ? Directory.GetFiles(pastaLogs) : Array.Empty<string>();
        var textos = arquivos.Select(LerCompartilhado).ToList();
        bool vazou = textos.Any(t => t.Contains("segredo-painel") || t.Contains("painel@teste.invalid"));
        check("painel: o banco da conta 1 foi criado com o nick e o log do painel não tem token",
            File.Exists(banco) && arquivos.Length > 0 && !vazou,
            $"banco={File.Exists(banco)} logs={arquivos.Length} vazou={vazou}");

        await SelfTestSessaoAsync(check, esperar, Eval, Socket, banco);
    }

    private async Task SelfTestSessaoAsync(Action<string, bool, string> check, Func<Func<bool>, int, Task<bool>> esperar, Func<int, string, Task<string>> eval, string socket, string banco)
    {
        const string WelcomeSessao = "window.__msg({ t: 'welcome', hunts: [{ slug: 'bellsprout', nome: 'Bellsprout', nivel: 1, especies: [] }], " +
            "itensNossos: [{ id: 11, name: 'Poção Teste', category: 'potion', npcPrice: 10 }], " +
            "estado: { cheio: true, nick: 'teste', level: 7, gold: 100, huntSlug: 'bellsprout' } }); 1";
        static string Batalha(int mortes) =>
            "window.__msg({ t: 'batalha', ev: Array.from({ length: " + mortes + " }, () => ({ k: 'morte', quem: 'selvagem', xp: 5, ouro: 10 })).concat([{ k: 'cura', itemId: 11 }]) }); 1";

        _painel.SelecionarConta(0);
        _painel.Aba = PainelLateral.AbaPadrao;
        await eval(0, socket);
        await eval(0, WelcomeSessao);
        await esperar(() => _servicos[0].Atual.Nick == "teste", 3);
        await eval(0, Batalha(20));
        bool abriu = await esperar(() => _painel.TextoDaAbaSessao.Contains("20 abates"), 5);
        string texto = _painel.TextoDaAbaSessao;
        check("painel: uma batalha fingida abre a sessão, e a aba Sessão mostra a hunt, os abates e os consumíveis",
            abriu && texto.Contains("Bellsprout") && texto.Contains("Poção Teste"),
            $"texto='{Resumir(texto)}'");

        string faixa = _painel.TextoDaFaixa;
        check("painel: a faixa de resumo mostra \"medindo…\" antes de 2 min ativos",
            faixa.Contains("XP/h: medindo…") && faixa.Contains("Lucro/h: medindo…"),
            $"faixa='{faixa}'");

        int cargas = _panes[0].Loads;
        _panes[0].Reload();
        bool recarregou = await esperar(() => _panes[0].Loads > cargas && _panes[0].Status == PaneStatus.Ok, 20);
        await eval(0, socket);
        await eval(0, WelcomeSessao);
        await esperar(() => _servicos[0].Atual.Nick == "teste", 3);
        await eval(0, Batalha(5));
        bool continuou = await esperar(() => _painel.TextoDaAbaSessao.Contains("25 abates"), 5);
        _painel.DetalhesSessao = true;
        await Task.Delay(1500);
        string imagem = Path.Combine(Path.GetTempPath(), "PokeIdleDeck-sessao.png");
        using (var bmp = new Bitmap(_painel.Width, _painel.Height))
        {
            _painel.DrawToBitmap(bmp, new Rectangle(Point.Empty, _painel.Size));
            bmp.Save(imagem);
        }
        _painel.DetalhesSessao = _config.PainelSessaoDetalhes;
        check("painel: a sessão continua depois de recarregar a página na mesma hunt",
            recarregou && continuou,
            $"recarregou={recarregou} texto='{Resumir(_painel.TextoDaAbaSessao)}'");

        await eval(0, "window.__msg({ t: 'estado', estado: { huntSlug: 'outra' } }); 1");
        JsonNode? gravada = null;
        bool gravou = await esperar(() => (gravada = SessaoGravada(banco, "bellsprout")) is not null && gravada["aberta"]?.GetValue<bool>() == false, 5);
        check("painel: trocar de hunt grava a sessão no banco da conta",
            gravou && gravada?["abates"]?.GetValue<int>() == 25,
            $"gravada={gravada?.ToJsonString().Length ?? 0} bytes aberta={gravada?["aberta"]} abates={gravada?["abates"]}");

        await SelfTestHuntsAsync(check, esperar, eval, socket, banco);
    }

    private async Task SelfTestHuntsAsync(Action<string, bool, string> check, Func<Func<bool>, int, Task<bool>> esperar, Func<int, string, Task<string>> eval, string socket, string banco)
    {
        static string WelcomeHunts(string diaSazonal) =>
            "window.__msg({ t: 'welcome', hunts: [" +
            "{ slug: 'bellsprout', nome: 'Bellsprout', nivel: 1, especies: [] }, " +
            "{ slug: 'oddish', nome: 'Oddish', nivel: 3, especies: [] }, " +
            "{ slug: 'geodude', nome: 'Geodude', nivel: 5, especies: [] }], " +
            "estado: { cheio: true, nick: 'teste', level: 7, gold: 100, huntSlug: 'bellsprout'" + diaSazonal + " } }); 1";
        var filtrosAntes = _painel.FiltrosHunts;
        var abaAntes = _painel.Aba;
        _painel.SelecionarConta(0);
        _painel.FiltrosHunts = filtrosAntes with { Criterio = Criterio.Lucro };
        _painel.Aba = "hunts";
        await eval(0, socket);
        await eval(0, WelcomeHunts(""));
        bool listou = await esperar(() => _painel.TextoDaAbaHunts is var t && t.Contains("Bellsprout") && t.Contains("Oddish") && t.Contains("Geodude"), 5);
        string texto = _painel.TextoDaAbaHunts;
        bool temCard = texto.Contains("Vá para") || texto.Contains("Você já está") || texto.Contains("empate com") || texto.Contains(VistaHunts.TextoSemRecomendacao);
        check("painel: a aba Hunts lista as hunts do welcome, sem catálogo, com o card de recomendação",
            listou && temCard && (texto.Contains("XP/h") || texto.Contains("Lucro/h")),
            $"texto='{Resumir(texto)}'");

        _painel.EscolherCriterioHunts(Criterio.Xp);
        bool trocou = await esperar(() => _painel.TextoDaAbaHunts.Contains("Ordenado por XP/h"), 3);
        string json = System.Text.Json.JsonSerializer.Serialize(_config);
        check("painel: trocar o critério para XP/h reordena a aba e fica salvo no deck.json",
            trocou && _config.PainelHuntsCriterio == "xp" && json.Contains("\"PainelHuntsCriterio\":\"xp\""),
            $"trocou={trocou} config={_config.PainelHuntsCriterio}");

        string imagem = Path.Combine(Path.GetTempPath(), "PokeIdleDeck-hunts.png");
        await Task.Delay(800);
        using (var bmp = new Bitmap(_painel.Width, _painel.Height))
        {
            _painel.DrawToBitmap(bmp, new Rectangle(Point.Empty, _painel.Size));
            bmp.Save(imagem);
        }

        long agora = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        long fimOntem = agora + 3_600_000;
        long fimHoje = fimOntem + DiaSazonal.DiaMs;
        await eval(0, WelcomeHunts($", diaSazonal: {{ tipo: 'FIRE', fim: {fimOntem} }}"));
        await Task.Delay(500);
        await eval(0, WelcomeHunts($", diaSazonal: {{ tipo: 'WATER', fim: {fimHoje} }}"));
        bool apareceu = await esperar(() => _painel.TextoDoAvisoSazonal?.Contains("de FIRE para WATER") == true, 5);
        string? aviso = _painel.TextoDoAvisoSazonal;
        _painel.ConfirmarAvisoSazonal();
        string esperado = (fimHoje - DiaSazonal.DiaMs).ToString(System.Globalization.CultureInfo.InvariantCulture);
        bool gravou = await esperar(() => LerMetaDoBanco(banco, AplicacaoConta.ChaveSazonalVisto) == esperado, 5);
        await Task.Delay(300);
        check("painel: o aviso do dia sazonal aparece e some com \"Entendi\"",
            apareceu && gravou && _painel.TextoDoAvisoSazonal is null,
            $"aviso='{aviso}' gravou={gravou} depois='{_painel.TextoDoAvisoSazonal}'");

        _painel.FiltrosHunts = filtrosAntes;
        _config.PainelHuntsCriterio = filtrosAntes.Criterio == Criterio.Xp ? "xp" : "lucro";
        _painel.Aba = abaAntes;
        await SelfTestTopCatchAsync(check, esperar, eval, socket);
        await SelfTestAutomacaoAsync(check, esperar, eval, socket);
    }

    private static readonly string[] ComandosDeAcao = ["hunt.select", "auto.set", "shop.buy", "ball.throw", "team.active", "outland.tier", "passe.resgatar", "prey.roletar", "prey.escolher", "market.comprar", "torre.entrar", "torre.escolher", "centro.ir", "centro.curar", "shop.autoVendaDepot"];

    private void SalvarAba(string arquivo)
    {
        using var bmp = new Bitmap(_painel.Width, _painel.Height);
        _painel.DrawToBitmap(bmp, new Rectangle(Point.Empty, _painel.Size));
        bmp.Save(Path.Combine(Path.GetTempPath(), arquivo));
    }

    private async Task SelfTestTopCatchAsync(Action<string, bool, string> check, Func<Func<bool>, int, Task<bool>> esperar, Func<int, string, Task<string>> eval, string socket)
    {
        string semana = TopCatch.SemanaDe(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
        var abaAntes = _painel.Aba;
        _painel.SelecionarConta(0);
        _painel.Aba = "topcatch";
        await eval(0, socket);
        await eval(0, "window.__msg({ t: 'welcome', hunts: [{ slug: 'bellsprout', nome: 'Bellsprout', nivel: 1, especies: [{ pokeId: 69, pontos: 1 }] }], " +
            "estado: { cheio: true, nick: 'teste', level: 7, gold: 100, huntSlug: 'bellsprout', topCatch: { s: '" + semana + "', n: 3, r: 0 } } }); 1");
        await eval(0, "window.__msg({ t: 'topCatch', s: '" + semana + "', n: 3, e: [['1', 1], ['4', 1], ['7', 1]] }); 1");
        bool desenhou = await esperar(() => _painel.TextoDaAbaTopCatch.Contains("3 espécies na semana") && _painel.TextoDaAbaTopCatch.Contains("Bellsprout"), 5);
        await Task.Delay(500);
        SalvarAba("PokeIdleDeck-topcatch.png");
        check("painel: a aba Top Catch desenha o placar da semana e onde pegar",
            desenhou && _painel.TextoDaAbaTopCatch.Contains("Próximo marco"),
            $"texto='{Resumir(_painel.TextoDaAbaTopCatch)}'");
        _painel.Aba = abaAntes;
    }

    private const string TextoPausarTudo = "⏸ Pausar tudo";
    private const string TextoRetomarTudo = "▶ Retomar tudo";
    private static readonly TimeSpan DuracaoPausa = TimeSpan.FromMinutes(30);

    private bool AlgumaPausada => _servicos.Any(s => s.Atual.Modelo?.Automacao?.PausaAte is not null);

    private void AlternarPausa()
    {
        if (AlgumaPausada)
            RetomarTudo();
        else
            PausarTudo();
    }

    private void PausarTudo()
    {
        var ate = DateTimeOffset.UtcNow + DuracaoPausa;
        foreach (var s in _servicos)
            s.PausarAutomacao(ate);
        _logPainel.Info("Automação pausada em todas as contas", new Dictionary<string, object?> { ["minutos"] = DuracaoPausa.TotalMinutes });
        MostrarPausa(true);
    }

    private void RetomarTudo()
    {
        foreach (var s in _servicos)
            s.RetomarAutomacao();
        _logPainel.Info("Automação retomada em todas as contas");
        MostrarPausa(false);
    }

    private void MostrarPausa(bool? forcar = null)
    {
        var pausado = forcar ?? AlgumaPausada;
        var texto = pausado ? TextoRetomarTudo : TextoPausarTudo;
        if (_pausaButton.Text != texto)
        {
            _pausaButton.Text = texto;
            _pausaButton.ForeColor = pausado ? Theme.Warn : Theme.Text;
        }
    }

    private async Task SelfTestAutomacaoAsync(Action<string, bool, string> check, Func<Func<bool>, int, Task<bool>> esperar, Func<int, string, Task<string>> eval, string socket)
    {
        var abaAntes = _painel.Aba;
        _painel.SelecionarConta(0);
        _painel.Aba = "automacao";
        await eval(0, socket);
        await eval(0, "window.__msg({ t: 'welcome', hunts: [{ slug: 'bellsprout', nome: 'Bellsprout', nivel: 1, especies: [] }, { slug: 'oddish', nome: 'Oddish', nivel: 3, especies: [] }], " +
            "catalogoBolas: [{ id: 1, name: 'Poke Ball', priceGold: 10, catchRate: 1 }], " +
            "estado: { cheio: true, nick: 'teste', level: 50, gold: 100, huntSlug: 'bellsprout', balls: { '1': 5 }, passe: { ultimo: 0, degrau: 0 } } }); 1");
        await esperar(() => _servicos[0].Atual.Nick == "teste", 3);
        var servico = _servicos[0];
        servico.SalvarPreferenciasAutomacao(PreferenciasAutomacao.Padrao with { Modo = ModoAutomacao.Recomendar, Passe = true });
        servico.Viajar("oddish");
        bool simulou = await esperar(() => servico.Atual.Modelo?.Automacao?.Comandos.Count(c => c.Situacao == SituacaoComando.Simulado) >= 1, 6);
        bool aviso = await esperar(() => _painel.TextoDaAbaAutomacao.Contains(VistaAutomacao.TextoModo(ModoAutomacao.Recomendar)), 3);
        await Task.Delay(500);
        SalvarAba("PokeIdleDeck-automacao.png");
        check("painel: a aba Automação mostra o modo Recomendar e registra as decisões como simuladas",
            simulou && aviso && _painel.TextoDaAbaAutomacao.Contains("simulado"),
            $"comandos={servico.Atual.Modelo?.Automacao?.Comandos.Count} texto='{Resumir(_painel.TextoDaAbaAutomacao)}'");
        var acoes = new List<string>();
        for (int i = 0; i < Accounts; i++)
        {
            string bruto = await eval(i, "JSON.stringify((window.__enviados || []).map(m => m && m.t))");
            var lista = JsonNode.Parse(System.Text.Json.JsonSerializer.Deserialize<string>(bruto) ?? "[]")?.AsArray() ?? [];
            acoes.AddRange(lista.Select(n => n?.GetValue<string>() ?? "").Where(t => ComandosDeAcao.Contains(t)).Select(t => $"conta{i + 1}:{t}"));
        }
        check("painel: em modo simulação nenhum comando de ação chega ao jogo em nenhuma conta",
            acoes.Count == 0,
            $"acoes=[{string.Join(", ", acoes)}]");
        servico.SalvarPreferenciasAutomacao(PreferenciasAutomacao.Padrao with
        {
            Modo = ModoAutomacao.Automatico,
            AutomaticoConfirmado = true,
            Passe = true,
        });
        servico.ReceberDaPagina("painel:{\"tipo\":\"conexao\",\"recebidoEm\":1,\"dados\":{\"aberta\":false}}");
        bool segurou = await esperar(() => servico.Atual.Modelo?.Automacao?.Comandos.Any(c => c.Situacao == SituacaoComando.Segurado && c.Motivo == "sem conexão") == true, 6);
        bool mostrouSegurado = await esperar(() => _painel.TextoDaAbaAutomacao.Contains("segurado: sem conexão"), 3);
        check("painel: no Automático sem conexão com o jogo a ação fica segurada e o histórico diz o motivo",
            segurou && mostrouSegurado,
            $"texto='{Resumir(_painel.TextoDaAbaAutomacao)}'");
        PausarTudo();
        PausarTudo();
        bool pausou = await esperar(() => _painel.TextoDaAbaAutomacao.Contains("Pausado · volta em 30 min") && _pausaButton.Text == TextoRetomarTudo, 3);
        _painel.RolarAutomacaoAoTopo();
        await Task.Delay(300);
        SalvarAba("PokeIdleDeck-automacao-pausa.png");
        AlternarPausa();
        bool retomou = await esperar(() => !_painel.TextoDaAbaAutomacao.Contains("Pausado") && _pausaButton.Text == TextoPausarTudo, 3);
        check("painel: F8 sempre pausa por 30 min (repetir não retoma), mostra na aba e o botão Retomar tudo retoma",
            pausou && retomou,
            $"pausou={pausou} retomou={retomou} botão='{_pausaButton.Text}'");
        _painel.RolarAutomacaoAteDiario();
        await Task.Delay(300);
        SalvarAba("PokeIdleDeck-automacao-diario.png");
        string hojePrey = PokeIdleDeck.Painel.Dominio.PreyDoDia.ChaveDoDia(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
        long hojePasse = PokeIdleDeck.Painel.Dominio.PasseBatalha.Dia(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
        await eval(0, "window.__msg({ t: 'estado', estado: { level: 50, passe: { ultimo: " + hojePasse + ", degrau: 7 }, automation: { preyCartela2: 1, prey: { dia: '" + hojePrey +
            "', cartelas: [{ lista: [43, 69], pk: 43, bonus: 'captura', est: 2, n: [0, 0, 0] }, { lista: [150], bonus: 'spawn', est: 3, n: [0, 0, 0] }] } } } }); 1");
        bool diario = await esperar(() => _painel.TextoDaAbaAutomacao.Contains("Dia 7 de 30 · já coletado hoje") && _painel.TextoDaAbaAutomacao.Contains("+6% de captura · 2★"), 5);
        await Task.Delay(300);
        _painel.RolarAutomacaoAteDiario();
        await Task.Delay(300);
        SalvarAba("PokeIdleDeck-automacao-diario.png");
        check("painel: a aba Automação mostra o dia do Passe e as cartelas do Prey", diario, $"texto='{Resumir(_painel.TextoDaAbaAutomacao)}'");
        servico.ReceberDaPagina("painel:{\"tipo\":\"conexao\",\"recebidoEm\":1,\"dados\":{\"aberta\":true}}");
        servico.CancelarViagem();
        await eval(0, "window.__msg({ t: 'batalha', ev: [{ k: 'autoVendaDepot', ativo: true }] }); 1");
        servico.SalvarPreferenciasAutomacao(PreferenciasAutomacao.Padrao with { Modo = ModoAutomacao.Recomendar });
        bool venda = await esperar(() => _painel.TextoDaAbaAutomacao.Contains(VistaAutomacao.TextoNoJogo) && _painel.TextoDaAbaAutomacao.Contains("Auto Venda do jogo: ligada"), 5);
        _painel.RolarAutomacaoAteAutoVenda();
        await Task.Delay(300);
        SalvarAba("PokeIdleDeck-automacao-autovenda.png");
        check("painel: a aba Automação mostra o estado da Auto Venda do jogo e o que passou para o próprio jogo", venda, $"texto='{Resumir(_painel.TextoDaAbaAutomacao)}'");
        bool semTeto = _painel.TextoDoTeto.Length == 0;
        await eval(0, "window.__msg({ t: 'estado', estado: { teto: { maxDepot: 5000, maxColecao: 5000, anunciadosDepot: 5000, anunciadosColecao: 4800, leilaoColecao: 0 } } }); 1");
        bool teto = await esperar(() => _painel.TextoDoTeto.Contains("): a captura parou\nColeção quase cheia: 4.8") && _painel.TextoDaAbaAutomacao.Contains(" / 5.000 · Coleção 4.8"), 5);
        await Task.Delay(300);
        _painel.RolarAutomacaoAteAutoVenda();
        await Task.Delay(300);
        SalvarAba("PokeIdleDeck-teto.png");
        string textoTeto = _painel.TextoDoTeto;
        await eval(0, "window.__msg({ t: 'estado', estado: { teto: null } }); 1");
        bool sumiu = await esperar(() => _painel.TextoDoTeto.Length == 0, 5);
        check("painel: o aviso de Depot e Coleção cheios aparece com o limite do jogo e some depois", semTeto && teto && sumiu, $"antes={semTeto} depois={sumiu} texto='{textoTeto}'");
        _painel.RolarAutomacaoAoTopo();
        servico.SalvarPreferenciasAutomacao(PreferenciasAutomacao.Padrao);
        _painel.Aba = abaAntes;
        await SelfTestAbas4aAsync(check, esperar, eval, socket);
    }

    private async Task SelfTestAbas4aAsync(Action<string, bool, string> check, Func<Func<bool>, int, Task<bool>> esperar, Func<int, string, Task<string>> eval, string socket)
    {
        var abaAntes = _painel.Aba;
        _painel.SelecionarConta(0);
        await eval(0, socket);
        await eval(0, "window.__msg({ t: 'welcome', hunts: [{ slug: 'bellsprout', nome: 'Bellsprout', nivel: 1, especies: [{ pokeId: 69, pontos: 1 }] }], " +
            "catalogoBolas: [{ id: 1, name: 'Poke Ball', priceGold: 10, catchRate: 1 }], " +
            "estado: { cheio: true, nick: 'teste', level: 7, gold: 100, huntSlug: 'bellsprout', bolas: { '1': 5 } } }); 1");
        await esperar(() => _servicos[0].Atual.Nick == "teste", 3);
        await eval(0, "window.__msg({ t: 'batalha', ev: [{ k: 'morte', quem: 'selvagem', xp: 5, ouro: 10 }] }); 1");
        var abas = new (string Chave, string Nome, Func<string, bool> Ok)[]
        {
            ("progresso", "Progresso", t => t.Length > 0 && !t.Contains(VistaProgresso.TextoSemLogin)),
            ("time", "Time", t => t.Contains("Seu time em Bellsprout")),
            ("economia", "Economia", t => t.Contains("Economia em Bellsprout")),
            ("drops", "Drops", t => t.Length > 0 && !t.Contains(VistaDrops.TextoSemLogin)),
            ("bestiario", "Bestiário", t => t.Length > 0 && !t.Contains(VistaBestiario.TextoSemLogin)),
            ("historico", "Histórico", t => t.Contains("Bellsprout")),
        };
        foreach (var (chave, nome, ok) in abas)
        {
            _painel.Aba = chave;
            bool desenhou = await esperar(() => ok(_painel.TextoDaAba(chave)), 8);
            await Task.Delay(400);
            SalvarAba($"PokeIdleDeck-{chave}.png");
            check($"painel: a aba {nome} desenha o conteúdo da conta depois do welcome",
                desenhou,
                $"texto='{Resumir(_painel.TextoDaAba(chave))}'");
        }
        await SelfTestLimitesAsync(check, esperar, eval);
        await SelfTestContaEscondidaAsync(check);
        await SelfTestPotencialAsync(check, esperar, eval);
        _painel.Aba = "mercado";
        bool instrucao = await esperar(() => _painel.TextoDaAba("mercado").Contains("Clique em Varrer"), 5);
        await eval(0, "window.__msg({ t: 'market', aba: 'vitrine', pagina: 0, total: 9, porPagina: 24, ordem: 'baratos', linhas: [" +
            "{ id: 777, tipo: 'pokemon', moeda: 'gold', preco: 1500000, qtd: 1, vendedor: 'outro', ficha: { speciesId: 69, nome: 'Bellsprout', level: 120, nota: 9.5, ivTotal: 100, quality: 1.5, shiny: false, refinoTotal: 0 } }]" +
            ".concat([1, 2, 3, 4, 5, 6, 7, 8].map(i => ({ id: 800 + i, tipo: 'pokemon', moeda: 'gold', preco: 4000000 + i * 1000, qtd: 1, vendedor: 'outro', ficha: { speciesId: 69, nome: 'Bellsprout', level: 120, nota: 9.5, ivTotal: 100, quality: 1.5, shiny: false, refinoTotal: 0 } }))) }); 1");
        bool gravou = await esperar(() => _painel.TextoDaAba("mercado").Contains("9 anúncios ativos") && _painel.TextoDaAba("mercado").Contains("Bellsprout 120 9,5 100 +0 1,5"), 8);
        await Task.Delay(400);
        SalvarAba("PokeIdleDeck-mercado.png");
        var larguraDoPainel = _painel.Width;
        var estreito = (Justo: _painel.MercadoMostraJusto, Cabe: _painel.MercadoCabe);
        _painel.Width = 780;
        await Task.Delay(400);
        SalvarAba("PokeIdleDeck-mercado-largo.png");
        var largo = (Justo: _painel.MercadoMostraJusto, Cabe: _painel.MercadoCabe);
        _painel.Width = larguraDoPainel;
        await Task.Delay(300);
        check("painel: o Mercado mostra Justo e Fonte no painel largo e nenhuma coluna sai da tabela",
            !estreito.Justo && estreito.Cabe && largo.Justo && largo.Cabe,
            $"estreito={estreito} largo={largo}");
        _painel.RolarMercadoAteCompra();
        await Task.Delay(300);
        SalvarAba("PokeIdleDeck-mercado-compra.png");
        _servicos[0].ComprarAnuncio("777", 1_500_000, "teste");
        bool semSaldo = await esperar(() => _painel.TextoDaAba("mercado") is var t && (t.Contains("Coins insuficientes") || t.Contains("Sem conexão com o jogo")), 5);
        string enviadosMercado = await eval(0, "JSON.stringify(window.__enviados.map(m => m.t))");
        check("painel: comprar sem Coins ou sem conexão explica o motivo e não envia nada ao jogo",
            semSaldo && !enviadosMercado.Contains("market.comprar") && !enviadosMercado.Contains("market.anuncio"),
            $"semSaldo={semSaldo} enviados={enviadosMercado} texto='{_painel.TextoDaAba("mercado")}'");
        check("painel: a aba Mercado grava a vitrine recebida no banco da conta e mostra os totais",
            instrucao && gravou,
            $"texto='{Resumir(_painel.TextoDaAba("mercado"))}'");
        await SelfTestLivesAsync(check, esperar);
        await SelfTestOpcoesAsync(check, esperar, eval);
        _painel.Aba = abaAntes;
    }

    private async Task SelfTestLimitesAsync(Action<string, bool, string> check, Func<Func<bool>, int, Task<bool>> esperar, Func<int, string, Task<string>> eval)
    {
        _painel.Aba = "economia";
        await eval(0, "window.__msg({ t: 'tetosDoDia', faltaMs: 37500000, tetos: [{ itemId: 70017, hoje: 1000, teto: 1000 }, { itemId: 70011, hoje: 3120, teto: 5000 }, " +
            "{ itemId: 70013, hoje: 2894, teto: 5000 }, { itemId: 70012, hoje: 3007, teto: 5000 }, { itemId: 70000, hoje: 84210, teto: 200000 }] }); 1");
        bool mostrou = await esperar(() => _painel.TextoDaAba("economia") is var t && t.Contains("Fragmento de ovo shiny acabou por hoje") && t.Contains("Boss Token 84.210 de 200"), 15);
        _painel.Economia.RolarAteLimites();
        await Task.Delay(400);
        SalvarAba("PokeIdleDeck-economia-limites.png");
        string enviados = await eval(0, "JSON.stringify(window.__enviados.map(m => m.t))");
        check("painel: a aba Economia mostra o limite de drops do dia que o jogo informa",
            mostrou,
            $"enviados={enviados} texto='{Resumir(_painel.TextoDaAba("economia"))}'");
        await eval(0, "window.__msg({ t: 'welcome', hunts: [{ slug: 'bellsprout', nome: 'Bellsprout', nivel: 1, especies: [{ pokeId: 69, pontos: 1 }] }, " +
            "{ slug: 'outland-1', nome: 'Outland Teste', nivel: 5, area: 'outland', especies: [{ pokeId: 69, pontos: 1 }] }], " +
            "estado: { cheio: true, nick: 'teste', level: 600, gold: 100, huntSlug: 'bellsprout' } }); 1");
        await eval(0, "window.__msg({ t: 'tetosDoDia', faltaMs: 37500000, tetos: [{ itemId: 70013, hoje: 5000, teto: 5000 }, { itemId: 70000, hoje: 184210, teto: 200000 }] }); 1");
        _painel.Aba = "drops";
        _painel.Drops.Ver("70013", null);
        bool porItem = await esperar(() => _painel.TextoDaAba("drops").Contains("O limite do servidor acabou por hoje (5.000)"), 15);
        await Task.Delay(400);
        SalvarAba("PokeIdleDeck-drops-limite-item.png");
        _painel.Drops.Ver(null, "outland-1");
        bool porHunt = await esperar(() => _painel.TextoDaAba("drops") is var t && t.Contains("acabou por hoje") && t.Contains("O por hora já conta o limite diário"), 5);
        await Task.Delay(400);
        SalvarAba("PokeIdleDeck-drops-limite-hunt.png");
        check("painel: a aba Drops conta o limite do dia por item e por hunt", porItem && porHunt,
            $"item={porItem} hunt={porHunt} texto='{Resumir(_painel.TextoDaAba("drops"))}'");
        _painel.Drops.Ver(null, null);
    }

    private static async Task SelfTestContaEscondidaAsync(Action<string, bool, string> check)
    {
        using var conta = new AccountPane(0);
        _ = conta.WebView.Handle;
        string motivo = "";
        try
        {
            await Task.Run(() => conta.PostarNoPainelAsync("{}")).WaitAsync(TimeSpan.FromSeconds(5));
        }
        catch (Exception erro) when (erro is InvalidOperationException or TimeoutException)
        {
            motivo = erro.Message;
        }
        check("painel: o comando chega ao navegador da conta que ainda não apareceu na tela (Foco)",
            !conta.IsHandleCreated && motivo == "A conta não tem página aberta",
            $"janela={conta.IsHandleCreated} motivo='{motivo}'");
    }

    private async Task SelfTestPotencialAsync(Action<string, bool, string> check, Func<Func<bool>, int, Task<bool>> esperar, Func<int, string, Task<string>> eval)
    {
        _painel.Aba = "time";
        await eval(0, "window.__msg({ t: 'welcome', hunts: [{ slug: 'bellsprout', nome: 'Bellsprout', nivel: 1, especies: [{ pokeId: 69, pontos: 1 }] }], " +
            "tabelaTipos: { FIRE: { GRASS: 2, BUG: 2, ICE: 2, STEEL: 2 }, GRASS: { WATER: 2, GROUND: 2, ROCK: 2 }, ICE: { GRASS: 2, GROUND: 2, FLYING: 2, DRAGON: 2 }, BUG: { GRASS: 2, PSYCHIC: 2, DARK: 2 }, STEEL: { ICE: 2, ROCK: 2, FAIRY: 2 } }, " +
            "estado: { cheio: true, nick: 'teste', level: 1572, gold: 100, huntSlug: 'bellsprout', activeId: 1, bolas: { '1': 5 }, pokemons: [" +
            "{ id: 1, speciesId: 6, level: 1572, nome: 'Charizard', tipos: ['FIRE', 'FLYING'], slot: 0, quality: 1.6, potencia: 2 }, " +
            "{ id: 2, speciesId: 2050, level: 702, nome: 'Furious Scizor', tipos: ['BUG', 'STEEL'], slot: 1, quality: 1.765, potencia: 3 }, " +
            "{ id: 3, speciesId: 460, level: 276, nome: 'Abomasnow', tipos: ['GRASS', 'ICE'], slot: 2, quality: 1.51, potencia: 3 }, " +
            "{ id: 4, speciesId: 192, level: 671, nome: 'Sunflora', tipos: ['GRASS'], quality: 1.58, potencia: 3 }] } }); 1");
        bool projetou = await esperar(() => _painel.TextoDaAba("time") is var t && t.Contains("Treinar até o nv 702: ") && t.Contains("Abomasnow (nv 276 → 702"), 15);
        string comPotencial = _painel.TextoDaAba("time");
        _painel.Time.RolarAteElementos();
        await Task.Delay(400);
        SalvarAba("PokeIdleDeck-time-potencial.png");
        _painel.Time.Potencial = false;
        bool semProjecao = await esperar(() => _painel.TextoDaAba("time") is var t && t.Contains("Time sugerido") && !t.Contains("→"), 8);
        _painel.Time.RolarAteElementos();
        await Task.Delay(400);
        SalvarAba("PokeIdleDeck-time-atual.png");
        _painel.Time.Potencial = true;
        check("painel: o time por elementos projeta o nível-alvo e volta ao nível atual com o potencial desligado",
            projetou && semProjecao,
            $"projetou={projetou} semProjecao={semProjecao} texto='{comPotencial}'");
    }

    private async Task SelfTestOpcoesAsync(Action<string, bool, string> check, Func<Func<bool>, int, Task<bool>> esperar, Func<int, string, Task<string>> eval)
    {
        _painel.Aba = "opcoes";
        bool desenhou = await esperar(() => _painel.TextoDaAba("opcoes").Contains(VistaOpcoes.TituloBackup) && _painel.TextoDaAba("opcoes").Contains("Login capturado: sim"), 8);
        var arquivo = Path.Combine(_root, "downloads", Backup.PastaRaiz, "teste", Backup.NomeDaParte(0));
        _servicos[0].FazerBackup();
        bool gravou = await esperar(() => File.Exists(arquivo) && _painel.TextoDaAba("opcoes").Contains("Backup gravado em "), 8);
        check("painel: a aba Opções mostra o backup e o diagnóstico; Fazer backup agora grava o arquivo da conta",
            desenhou && gravou,
            $"arquivo={File.Exists(arquivo)} texto='{Resumir(_painel.TextoDaAba("opcoes"))}'");

        var sessao = PokeIdleDeck.Painel.Dominio.Sessao.Sessao.NovaSessao("bellsprout", "Bellsprout", DateTimeOffset.UtcNow.AddHours(-3).ToUnixTimeMilliseconds());
        sessao.Id = "importada-da-extensao";
        sessao.MsAtivo = 600_000;
        sessao.Fim = sessao.Inicio + 600_000;
        sessao.Abates = 42;
        sessao.Aberta = false;
        var criar = "window.__idb = ''; (async () => {" +
            "await new Promise(ok => { const d = indexedDB.deleteDatabase('pokeidle-helper'); d.onsuccess = d.onerror = d.onblocked = () => ok(); });" +
            "const db = await new Promise((ok, falha) => { const r = indexedDB.open('pokeidle-helper', 2);" +
            "r.onupgradeneeded = () => { const d = r.result; d.createObjectStore('sessoes', { keyPath: 'id' }); d.createObjectStore('logs', { keyPath: 'id', autoIncrement: true });" +
            "d.createObjectStore('meta'); d.createObjectStore('anunciosMercado', { keyPath: 'id' }); d.createObjectStore('vendasMercado', { keyPath: 'chave' }); };" +
            "r.onsuccess = () => ok(r.result); r.onerror = () => falha(r.error); });" +
            "await new Promise((ok, falha) => { const tx = db.transaction(['sessoes', 'meta', 'logs'], 'readwrite');" +
            $"tx.objectStore('sessoes').put({JsonSessao.Serializar(sessao)}); tx.objectStore('meta').put(7, 'teste.importado');" +
            "tx.objectStore('logs').put({ segmento: 1, nivel: 'info', msg: 'x' }); tx.oncomplete = ok; tx.onerror = () => falha(tx.error); });" +
            "db.close(); window.__idb = 'ok'; })().catch(e => { window.__idb = 'erro ' + e; }); 1";
        await eval(0, criar);
        var idb = "";
        for (var i = 0; i < 50 && !idb.Contains("ok") && !idb.Contains("erro"); i++)
        {
            await Task.Delay(100);
            idb = await eval(0, "window.__idb");
        }
        await _importador.ImportarAsync(0, _panes[0].Core, _servicos[0], true);
        bool importou = await esperar(() => _servicos[0].Atual.Modelo?.Importacao is { Feita: true, Contagens: { } c } && c.GetValueOrDefault("sessoes") == 1 && c.GetValueOrDefault("logs") == 1
            && _painel.TextoDaAba("opcoes").Contains("Importados em"), 8);
        await Task.Delay(400);
        SalvarAba("PokeIdleDeck-opcoes.png");
        _painel.Opcoes.RolarAteJanela();
        await Task.Delay(300);
        SalvarAba("PokeIdleDeck-opcoes-janela.png");
        var bandeja = _bandeja!;
        var janelaAntes = WindowState;
        bool desligada = !bandeja.Visivel;
        bandeja.Aplicar(true, false);
        WindowState = FormWindowState.Minimized;
        bool escondeu = await esperar(() => bandeja.Escondida && bandeja.Visivel, 3);
        string pagina = await eval(0, "document.visibilityState");
        bandeja.Restaurar();
        bool voltou = await esperar(() => !bandeja.Escondida && WindowState == janelaAntes, 3);
        bandeja.Aplicar(_config.MinimizarParaBandeja, _config.AvisosWindows);
        check("janela: com a opção ligada, minimizar tira o Deck da barra de tarefas e o ícone da bandeja traz de volta",
            desligada && escondeu && voltou && !bandeja.Visivel,
            $"desligada={desligada} escondeu={escondeu} voltou={voltou} pagina={pagina} estado={WindowState} antes={janelaAntes} escondida={bandeja.Escondida} icone={bandeja.Visivel}");
        _painel.Aba = "historico";
        bool noHistorico = await esperar(() => _servicos[0].Atual.Modelo?.SessoesSalvas >= 2, 5);
        check("painel: a importação lê o IndexedDB da extensão na página e a sessão importada entra no histórico",
            idb.Contains("ok") && importou && noHistorico,
            $"idb={idb} importacao={_servicos[0].Atual.Modelo?.Importacao} sessoes={_servicos[0].Atual.Modelo?.SessoesSalvas}");
    }

    private static string? LerMetaDoBanco(string banco, string chave)
    {
        try
        {
            using var conexao = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = banco, Mode = SqliteOpenMode.ReadOnly, Pooling = false }.ToString());
            conexao.Open();
            using var cmd = conexao.CreateCommand();
            cmd.CommandText = "SELECT valor FROM meta WHERE chave = $chave;";
            cmd.Parameters.AddWithValue("$chave", chave);
            return cmd.ExecuteScalar() as string;
        }
        catch (SqliteException)
        {
            return null;
        }
    }

    private static string Resumir(string texto) => texto.Length > 240 ? texto[..240].ReplaceLineEndings(" / ") + "…" : texto.ReplaceLineEndings(" / ");

    private static JsonNode? SessaoGravada(string banco, string hunt)
    {
        try
        {
            using var conexao = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = banco, Mode = SqliteOpenMode.ReadOnly, Pooling = false }.ToString());
            conexao.Open();
            using var cmd = conexao.CreateCommand();
            cmd.CommandText = "SELECT json FROM sessoes WHERE huntSlug = $hunt AND id <> 'importada-da-extensao' ORDER BY inicio DESC LIMIT 1;";
            cmd.Parameters.AddWithValue("$hunt", hunt);
            return cmd.ExecuteScalar() is string json ? JsonNode.Parse(json) : null;
        }
        catch (SqliteException)
        {
            return null;
        }
    }

    private static string LerCompartilhado(string caminho)
    {
        using var fluxo = new FileStream(caminho, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var leitor = new StreamReader(fluxo);
        return leitor.ReadToEnd();
    }
}
