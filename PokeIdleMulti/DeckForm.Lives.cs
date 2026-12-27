using System.ComponentModel;
using System.Diagnostics;
using System.Text.Json;
using PokeIdleDeck.Painel.Apresentacao;
using PokeIdleDeck.Painel.Dominio;
using PokeIdleDeck.Painel.Registro;

namespace PokeIdleMulti;

internal sealed partial class DeckForm : IAcoesLives
{
    private const string AbaDasLives = "lives";
    private static readonly SiteLive[] SitesDasLives = [SiteLive.Twitch, SiteLive.Kick];
    private static readonly TimeSpan ValidadeDoSaldo = TimeSpan.FromMinutes(30);
    private static readonly TimeSpan ValidadeDaTwitch = TimeSpan.FromMinutes(2);
    private static readonly TimeSpan ValidadeDaKick = TimeSpan.FromMinutes(10);
    private static readonly TimeSpan EntreLeituras = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan PausaPorErro = TimeSpan.FromMinutes(10);
    private static readonly TimeSpan EsperaDaTroca = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan DuracaoDaMensagem = TimeSpan.FromMinutes(2);

    private readonly BonusSummary?[] _bonusLives = new BonusSummary?[Accounts];
    private readonly Dictionary<(SiteLive Site, string Canal), (DetalheCanal Detalhe, DateTime Em)> _detalhes = new();
    private readonly Dictionary<(int Conta, SiteLive Site, string Canal), SaldoCanal> _saldosLives = new();
    private readonly HashSet<(int Conta, SiteLive Site, string Canal)> _resgatando = new();
    private readonly Dictionary<(int Conta, SiteLive Site), DateTime> _semLogin = new();
    private readonly Dictionary<SiteLive, DateTime> _pausaLeitura = new();
    private readonly (string Texto, DateTime Em)?[] _mensagensLives = new (string, DateTime)?[Accounts];
    private ILogPainel _logLives = null!;
    private FotosCanais _fotosLives = null!;
    private DateTime _proximaLeituraLives;
    private bool _lendoLives;
    private Func<string, bool>? _confirmarResgate;

    private static LiveSite Interno(SiteLive site) => site == SiteLive.Kick ? LiveSite.Kick : LiveSite.Twitch;

    private static SiteLive Externo(LiveSite site) => site == LiveSite.Kick ? SiteLive.Kick : SiteLive.Twitch;

    private static BonusLive? Externo(KickReward? bonus) => bonus switch
    {
        KickReward.Xp => BonusLive.Xp,
        KickReward.Capture => BonusLive.Captura,
        KickReward.Lure => BonusLive.Shiny,
        _ => null,
    };

    private static KickReward? Interno(BonusLive? bonus) => bonus switch
    {
        BonusLive.Xp => KickReward.Xp,
        BonusLive.Captura => KickReward.Capture,
        BonusLive.Shiny => KickReward.Lure,
        _ => null,
    };

    private PointsRedeemer Resgatador(int conta, SiteLive site) => (site == SiteLive.Kick ? _redeemKick : _redeemTwitch)[conta];

    private KickReward?[] BonusEscolhidos(SiteLive site) => site == SiteLive.Kick ? _config.RedeemKick : _config.RedeemTwitch;

    private BonusSite? BonusNoJogo(int conta, SiteLive site) =>
        _bonusLives[conta] is { Connected: true } resumo ? site == SiteLive.Kick ? resumo.Kick : resumo.Twitch : null;

    private bool AbaLivesVisivel => _painel.Visible && Visible && WindowState != FormWindowState.Minimized && _painel.Aba == AbaDasLives;

    private void IniciarAbaLives()
    {
        _logLives = _logPainel.ComModulo("lives");
        var pastaFotos = Path.Combine(_root, "fotos-canais");
        if (_selfTest && Directory.Exists(pastaFotos))
            Directory.Delete(pastaFotos, true);
        _fotosLives = new FotosCanais(pastaFotos, _logLives, _selfTest ? new FotosDeTeste() : null);
        _fotosLives.Chegou += () => _painel.Lives.FotoChegou();
        _painel.Lives.Acoes = this;
        _painel.Lives.Foto = _fotosLives.Obter;
        _painel.FonteLives = () => MomentoDasLives(_config.PainelConta);
    }

    private void GuardarDetalhes(LiveSite site, string canal, DetalheCanal detalhe)
    {
        var chave = (Externo(site), canal);
        if (detalhe.NoAr is null && _detalhes.TryGetValue(chave, out var antes))
            detalhe = antes.Detalhe with { NoAr = null, Espectadores = null };
        _detalhes[chave] = (detalhe, DateTime.Now);
    }

    private MomentoLives MomentoDasLives(int conta) => new(conta, _config.AccountNames[conta])
    {
        Ligada = _config.LivesAccounts.Contains(conta + 1),
        ContaParada = _panes[conta].Off,
        Guarda = _config.BonusGuard[conta],
        BauTwitch = _config.ClaimTwitchBonus,
        Mensagem = _mensagensLives[conta] is { } m && DateTime.Now - m.Em < DuracaoDaMensagem ? m.Texto : null,
        Sites = SitesDasLives.Select(s => MomentoDoSite(conta, s)).ToList(),
        Resgates = VistaLives.UltimosResgates(_redeemLog.LinesOf(conta)),
    };

    private SiteLives MomentoDoSite(int conta, SiteLive site)
    {
        var interno = Interno(site);
        var resgatador = Resgatador(conta, site);
        var jogo = _panes[conta].Off ? null : BonusNoJogo(conta, site);
        var abertas = LivesOpen(conta, interno);
        var fechadas = _config.Limits(interno)[conta].Closed;
        var canais = LiveChannels(interno).Concat(abertas).Distinct(StringComparer.OrdinalIgnoreCase);
        return new SiteLives(site)
        {
            Vagas = _config.Limits(interno)[conta].SlotsOf(_config.Lives(interno)),
            Bonus = Externo(BonusEscolhidos(site)[conta]),
            Vinculado = jogo?.Linked,
            Restam = jogo is null ? null : new Dictionary<BonusLive, int>
            {
                [BonusLive.Xp] = jogo.Left.GetValueOrDefault("xp"),
                [BonusLive.Captura] = jogo.Left.GetValueOrDefault("captura"),
                [BonusLive.Shiny] = jogo.Left.GetValueOrDefault("shiny"),
            },
            Problema = SemLogin(conta, site) ? $"Entre na {site} nesta conta: menu Lives → Mostrar as lives."
                : resgatador.Stopped is string parado ? $"Resgate parado: {parado}." : null,
            Canais = canais.Select(c => MomentoDoCanal(conta, site, c, abertas.Contains(c), fechadas.Contains(c))).ToList(),
        };
    }

    private CanalLive MomentoDoCanal(int conta, SiteLive site, string canal, bool aberta, bool fechada)
    {
        var detalhe = _detalhes.TryGetValue((site, canal), out var d) ? d.Detalhe : DetalheCanal.Desconhecido;
        var noAr = EstaNoAr(site, canal, detalhe);
        var (_, ganho, semRender) = Resgatador(conta, site).Info(canal);
        return new CanalLive(canal)
        {
            Nome = detalhe.Nome,
            Foto = detalhe.Foto,
            Aberta = aberta,
            NoAr = noAr,
            FechadaPorVoce = fechada,
            Espectadores = noAr == true ? detalhe.Espectadores : null,
            Saldo = SaldoDe(conta, site, canal),
            GanhoHora = ganho,
            SemRenderMin = semRender,
            Resgatando = _resgatando.Contains((conta, site, canal)),
        };
    }

    private bool? EstaNoAr(SiteLive site, string canal, DetalheCanal detalhe)
    {
        var interno = Interno(site);
        var conferido = (site == SiteLive.Kick ? _kickLive : _twitchLive).GetValueOrDefault(canal);
        return _lives.Any(l => l is not null) || _official.IsOfficial(interno, canal, DateTime.Now) ? conferido ?? detalhe.NoAr : detalhe.NoAr;
    }

    private SaldoCanal? SaldoDe(int conta, SiteLive site, string canal)
    {
        var doResgate = Resgatador(conta, site).Info(canal).Saldo;
        return _saldosLives.TryGetValue((conta, site, canal), out var lido) && (doResgate is null || lido.Em > doResgate.Em) ? lido : doResgate;
    }

    private bool SemLogin(int conta, SiteLive site) =>
        _semLogin.ContainsKey((conta, site)) || (site == SiteLive.Kick ? _redeemKick[conta].NoLogin : _twitchLogin[conta] == false);

    private void MensagemLives(int conta, string? texto)
    {
        _mensagensLives[conta] = texto is null ? null : (texto, DateTime.Now);
        _painel.AtualizarLives();
    }

    private async Task<(string? Token, string? Device)> LoginDoSiteAsync(int conta, SiteLive site)
    {
        var login = site == SiteLive.Kick ? (await ReadKickTokenAsync(conta), null) : await ReadTwitchLoginAsync(conta);
        if (login.Item1 is null)
            _semLogin[(conta, site)] = DateTime.Now;
        else
            _semLogin.Remove((conta, site));
        return login;
    }

    private Task<string> LerSaldoAsync(SiteLive site, string canal, string token, string? device, KickReward bonus) => site == SiteLive.Kick
        ? PointsRedeemer.KickReadAsync(KickReadApi, canal, token, bonus)
        : PointsRedeemer.TwitchReadAsync(TwitchReadApi, canal, token, device, bonus);

    private async Task LerParaAbaLivesAsync()
    {
        if (_lendoLives || !AbaLivesVisivel || DateTime.Now < _proximaLeituraLives)
            return;
        _lendoLives = true;
        try
        {
            var conta = _config.PainelConta;
            if (!await LerDetalhesAsync())
                await LerProximoSaldoAsync(conta);
        }
        catch (Exception erro)
        {
            _logLives.Error("Falha ao ler os canais das lives", null, erro);
        }
        finally
        {
            _lendoLives = false;
            _proximaLeituraLives = DateTime.Now + EntreLeituras;
            if (!IsDisposed)
                _painel.AtualizarLives();
        }
    }

    private bool PrecisaDeDetalhe(SiteLive site, string canal, TimeSpan validade) =>
        !_detalhes.TryGetValue((site, canal), out var d) || DateTime.Now - d.Em >= validade;

    private async Task<bool> LerDetalhesAsync()
    {
        if (_selfTest)
            return false;
        var twitch = LiveChannels(LiveSite.Twitch);
        if (twitch.Any(c => PrecisaDeDetalhe(SiteLive.Twitch, c, ValidadeDaTwitch)))
        {
            foreach (var (canal, detalhe) in await TwitchLive.LiveAsync(twitch))
                GuardarDetalhes(LiveSite.Twitch, canal, detalhe);
            return true;
        }
        if (LiveChannels(LiveSite.Kick).FirstOrDefault(c => PrecisaDeDetalhe(SiteLive.Kick, c, ValidadeDaKick)) is not { } kick)
            return false;
        GuardarDetalhes(LiveSite.Kick, kick, await KickLive.DetailAsync(kick));
        return true;
    }

    private async Task LerProximoSaldoAsync(int conta)
    {
        if (_panes[conta].Off)
            return;
        foreach (var site in SitesDasLives)
        {
            if (_pausaLeitura.TryGetValue(site, out var ate) && DateTime.Now < ate)
                continue;
            if (_semLogin.TryGetValue((conta, site), out var conferido) && DateTime.Now - conferido < TimeSpan.FromMinutes(1))
                continue;
            var canal = LiveChannels(Interno(site)).FirstOrDefault(c => SaldoDe(conta, site, c) is not { } s || DateTime.Now - s.Em >= ValidadeDoSaldo);
            if (canal is null)
                continue;
            var (token, device) = await LoginDoSiteAsync(conta, site);
            if (token is null)
                continue;
            var bonus = BonusEscolhidos(site)[conta];
            var saldo = LeituraLives.Saldo(await LerSaldoAsync(site, canal, token, device, bonus ?? KickReward.Xp), DateTime.Now);
            if (saldo.Pontos is null)
            {
                _pausaLeitura[site] = DateTime.Now + PausaPorErro;
                _logLives.Warn("Saldo de canal não lido", new Dictionary<string, object?> { ["conta"] = conta + 1, ["site"] = site.ToString(), ["motivo"] = saldo.Problema });
            }
            if (BonusEscolhidos(site)[conta] == bonus)
                _saldosLives[(conta, site, canal)] = bonus is null ? saldo with { Custo = null, Horas = null, Titulo = null, Pausado = false, Oferta = OfertaBonus.Desconhecida } : saldo;
            return;
        }
    }

    private async void Vigiar(int conta, Task tarefa, string falha)
    {
        try
        {
            await tarefa;
        }
        catch (Exception erro)
        {
            _logLives.Error(falha, null, erro);
            if (!IsDisposed)
                MensagemLives(conta, $"{falha}. Veja o log em Opções.");
        }
        finally
        {
            if (!IsDisposed)
                _painel.AtualizarLives();
        }
    }

    public void LigarLives(int conta, bool ligar)
    {
        if (_config.LivesAccounts.Contains(conta + 1) != ligar)
            Vigiar(conta, ToggleLivesAsync(conta), "Falha ao ligar ou desligar as lives");
    }

    public void MudarBonusLive(int conta, SiteLive site, BonusLive? bonus)
    {
        var escolhido = Interno(bonus);
        if (BonusEscolhidos(site)[conta] == escolhido)
            return;
        BonusEscolhidos(site)[conta] = escolhido;
        Resgatador(conta, site).Restart();
        _guard.Restart(conta, Interno(site));
        foreach (var chave in _saldosLives.Keys.Where(k => k.Conta == conta && k.Site == site).ToList())
            _saldosLives.Remove(chave);
        _pausaLeitura.Remove(site);
        _proximaLeituraLives = DateTime.MinValue;
        if (site == SiteLive.Kick)
            _kickRedeemAt = DateTime.Now + EsperaDaTroca;
        else
            _twitchPointsAt = DateTime.Now + EsperaDaTroca;
        SaveConfig();
        _logLives.Info("Bônus do resgate alterado", new Dictionary<string, object?> { ["conta"] = conta + 1, ["site"] = site.ToString(), ["bonus"] = bonus?.ToString() ?? "nenhum" });
        _painel.AtualizarLives();
    }

    public void MudarGuarda(int conta, bool ligar)
    {
        _config.BonusGuard[conta] = ligar;
        SaveConfig();
    }

    public void MudarBau(bool ligar)
    {
        _config.ClaimTwitchBonus = ligar;
        SaveConfig();
    }

    public void FecharCanal(int conta, SiteLive site, string canal)
    {
        CloseLive(conta, Interno(site), canal);
        _painel.AtualizarLives();
    }

    public void AbrirCanal(int conta, SiteLive site, string canal)
    {
        ReopenLive(conta, Interno(site), canal);
        _painel.AtualizarLives();
    }

    public void MostrarPontos(int conta, SiteLive site) => ShowPoints(conta, Interno(site));

    public void AbrirNoNavegador(SiteLive site, string canal)
    {
        if (!LeituraLives.CanalValido(canal))
        {
            MensagemLives(_config.PainelConta, "O nome deste canal não forma um endereço válido.");
            return;
        }
        try
        {
            Process.Start(new ProcessStartInfo(site == SiteLive.Kick ? $"https://kick.com/{canal}" : $"https://www.twitch.tv/{canal}") { UseShellExecute = true });
        }
        catch (Exception erro) when (erro is Win32Exception or InvalidOperationException)
        {
            _logLives.Error("Falha ao abrir o navegador", null, erro);
            MensagemLives(_config.PainelConta, "Não consegui abrir o navegador padrão.");
        }
    }

    public void AbrirRegistro() => ShowRedeemLog();

    public void AbrirLote() => ShowBulkRedeem();

    public void AbrirConfigLives() => Vigiar(_config.PainelConta, EditChannelsAsync(), "Falha ao salvar a configuração das lives");

    public void ResgatarAgora(int conta, SiteLive site, string canal) => Vigiar(conta, ResgatarAgoraAsync(conta, site, canal), "Falha no resgate pela aba Lives");

    private async Task ResgatarAgoraAsync(int conta, SiteLive site, string canal)
    {
        if (_panes[conta].Off)
        {
            MensagemLives(conta, "A conta está desligada no Deck. Ligue-a para resgatar.");
            return;
        }
        var resgatador = Resgatador(conta, site);
        var escolhido = BonusEscolhidos(site)[conta];
        var vinculado = BonusNoJogo(conta, site)?.Linked;
        if (ResgateManual.ImpedimentoDaConta(site, Externo(escolhido), vinculado, resgatador.Stopped) is string impedimento || escolhido is not KickReward bonus)
        {
            MensagemLives(conta, ResgateManual.ImpedimentoDaConta(site, Externo(escolhido), vinculado, resgatador.Stopped));
            return;
        }
        using var trava = resgatador.Hold(canal);
        if (trava is null)
        {
            MensagemLives(conta, $"Há outro resgate em andamento em {canal}. Espere 2 minutos e confira o saldo.");
            return;
        }
        var chave = (conta, site, canal);
        _resgatando.Add(chave);
        try
        {
            MensagemLives(conta, $"Conferindo o saldo em {canal}…");
            var (token, device) = await LoginDoSiteAsync(conta, site);
            if (token is null)
            {
                MensagemLives(conta, $"Entre na {site} nesta conta antes de resgatar.");
                return;
            }
            var leitura = await LerSaldoAsync(site, canal, token, device, bonus);
            if (resgatador.Apply(canal, leitura) is string aviso)
                _panes[conta].Note(aviso);
            var saldo = LeituraLives.Saldo(leitura, DateTime.Now);
            if ((ResgateManual.ImpedimentoDaConta(site, Externo(bonus), vinculado, resgatador.Stopped) ?? ResgateManual.ImpedimentoDoSaldo(saldo)) is string motivo)
            {
                MensagemLives(conta, motivo);
                return;
            }
            bool Mudou() => IsDisposed || _config.PainelConta != conta || BonusEscolhidos(site)[conta] != bonus || _panes[conta].Off || resgatador.Stopped is not null;
            if (Mudou() || !Confirmar(ResgateManual.Confirmacao(_config.AccountNames[conta], site, canal, Externo(bonus)!.Value, saldo, vinculado)) || Mudou())
            {
                if (!IsDisposed)
                    MensagemLives(conta, "Resgate cancelado. Nenhum ponto foi gasto.");
                return;
            }
            MensagemLives(conta, $"Resgatando em {canal}…");
            await EnviarResgateAsync(conta, site, canal, bonus, saldo, TituloDaLeitura(leitura), token, device);
        }
        finally
        {
            _resgatando.Remove(chave);
        }
    }

    private bool Confirmar(string texto) => _confirmarResgate is { } responder
        ? responder(texto)
        : DeckBox.Confirm(this, texto, VistaLives.TituloConfirmar, VistaLives.VerboConfirmar, danger: true);

    private static string TituloDaLeitura(string leitura)
    {
        using var doc = JsonDocument.Parse(leitura);
        return doc.RootElement.GetProperty("title").GetString()!;
    }

    private async Task EnviarResgateAsync(int conta, SiteLive site, string canal, KickReward bonus, SaldoCanal antes, string titulo, string token, string? device)
    {
        var resgatador = Resgatador(conta, site);
        var interno = Interno(site);
        var custo = antes.Custo!.Value;
        var esperado = new ExpectedReward(custo, titulo);
        var enviado = false;
        string Script(string c)
        {
            enviado = true;
            return site == SiteLive.Kick
                ? resgatador.KickScript(KickApi, c, token, bonus, esperado)
                : resgatador.TwitchScript(TwitchApi, c, token, device, bonus, claim: false, expect: esperado);
        }
        _redeemLog.Add(conta, _config.AccountNames[conta], interno, $"{canal}: resgate pedido na aba Lives ({custo} pontos)");
        var resposta = _lives[conta] is LivesWindow janela && janela.Channels(interno).Contains(canal)
            ? (await janela.EvalLivesAsync(interno, Script, canal)).Select(r => r.Result).FirstOrDefault() ?? ""
            : await RunInChannelAsync(conta, interno, canal, Script(canal));
        if (IsDisposed)
            return;
        var desfecho = enviado ? ResgateManual.Desfecho(resposta) : DesfechoResgate.NaoFeito;
        _logLives.Info("Resgate pela aba Lives", new Dictionary<string, object?> { ["conta"] = conta + 1, ["site"] = site.ToString(), ["custo"] = custo, ["desfecho"] = desfecho.ToString() });
        if (desfecho == DesfechoResgate.Incerto)
        {
            await ConferirIncertoAsync(conta, site, canal, bonus, antes, token, device);
            return;
        }
        if (enviado && resgatador.Apply(canal, resposta) is string nota)
            _panes[conta].Note(nota);
        _saldosLives.Remove((conta, site, canal));
        var sobrou = resgatador.Info(canal).Saldo?.Pontos;
        MensagemLives(conta, desfecho switch
        {
            DesfechoResgate.Resgatado => $"Resgatei {ResgateManual.Nome(Externo(bonus)!.Value)} em {canal}" + (sobrou is int s ? $". Sobraram {ResgateManual.Numero(s)} pontos." : "."),
            DesfechoResgate.Mudou => $"O preço ou o pacote mudou em {canal}. Nada foi resgatado; confira e tente de novo.",
            DesfechoResgate.Recusado => $"A {site} recusou o resgate em {canal}. O motivo está no Registro.",
            _ => $"O resgate em {canal} não foi feito. Confira o saldo e tente de novo.",
        });
    }

    private async Task ConferirIncertoAsync(int conta, SiteLive site, string canal, KickReward bonus, SaldoCanal antes, string token, string? device)
    {
        var resgatador = Resgatador(conta, site);
        resgatador.MarkUncertain(canal);
        resgatador.Apply(canal, "");
        await Task.Delay(_selfTest ? TimeSpan.FromMilliseconds(200) : TimeSpan.FromSeconds(5));
        var leitura = await LerSaldoAsync(site, canal, token, device, bonus);
        if (IsDisposed)
            return;
        var depois = LeituraLives.Saldo(leitura, DateTime.Now);
        if (depois.Pontos is not null)
            resgatador.Apply(canal, leitura);
        _saldosLives[(conta, site, canal)] = depois;
        var texto = depois.Pontos is not int pontos ? "e o saldo também não foi lido. Confira no site antes de tentar de novo."
            : antes.Pontos - pontos >= antes.Custo / 2 ? $"mas o saldo caiu para {ResgateManual.Numero(pontos)}: o resgate deve ter passado."
            : $"e o saldo continua em {ResgateManual.Numero(pontos)}. Não repeti o resgate.";
        MensagemLives(conta, $"A {site} não respondeu ao resgate em {canal}, {texto}");
        _redeemLog.Add(conta, _config.AccountNames[conta], Interno(site), $"{canal}: o resgate pedido na aba Lives ficou sem resposta (saldo {antes.Pontos} → {depois.Pontos?.ToString() ?? "?"}); não repeti");
    }

    private async Task SelfTestLivesAsync(Action<string, bool, string> check, Func<Func<bool>, int, Task<bool>> esperar)
    {
        var abaAntes = _painel.Aba;
        var kickAntes = _config.KickChannels;
        var twitchAntes = _config.TwitchChannels;
        var resgateKick = _config.RedeemKick.ToArray();
        var resgateTwitch = _config.RedeemTwitch.ToArray();
        var cookies = _panes[0].Core!.CookieManager;
        cookies.AddOrUpdateCookie(cookies.CreateCookie("session_token", "123%7Cabc", "kick.com", "/"));
        cookies.AddOrUpdateCookie(cookies.CreateCookie("auth-token", "tok123", ".twitch.tv", "/"));
        cookies.AddOrUpdateCookie(cookies.CreateCookie("unique_id", "dev123", ".twitch.tv", "/"));
        try
        {
            _config.KickChannels = ["biscoitao", "canalvazio", "canallongodemaisparacaberinteironalinha"];
            _config.TwitchChannels = ["tftoddy", "rodil"];
            _config.RedeemKick[0] = KickReward.Capture;
            _config.RedeemTwitch[0] = KickReward.Xp;
            _redeemKick[0].Restart();
            _redeemTwitch[0].Restart();
            _fakePausedRewards.Clear();
            _fakeRedeems.Clear();
            _fakeTwitch.Clear();
            _fakePoints["biscoitao"] = 1210;
            _fakePoints["canalvazio"] = 120;
            _fakePoints["canallongodemaisparacaberinteironalinha"] = 3400;
            _fakeTwitchPoints["tftoddy"] = 690;
            _fakeTwitchPoints["rodil"] = 45;
            _saldosLives.Clear();
            _semLogin.Clear();
            _pausaLeitura.Clear();
            _bonusLives[0] = new BonusSummary
            {
                Connected = true,
                Twitch = new BonusSite { Linked = true, Left = new() { ["xp"] = 7_500, ["captura"] = 1_200 } },
                Kick = new BonusSite { Linked = false },
            };
            void Detalhe(LiveSite site, string canal, bool noAr, int? assistindo, string? foto, string nome) =>
                GuardarDetalhes(site, canal, new DetalheCanal(noAr, noAr ? assistindo : null, LeituraLives.Foto(foto), nome));
            Detalhe(LiveSite.Twitch, "tftoddy", true, 1843, "https://static-cdn.jtvnw.net/teste/ok.png", "TFToddy");
            Detalhe(LiveSite.Twitch, "rodil", false, null, "https://static-cdn.jtvnw.net/teste/grande.png", "Rodil");
            Detalhe(LiveSite.Kick, "biscoitao", true, 312, "https://files.kick.com/teste/ok.webp", "Biscoitao");
            Detalhe(LiveSite.Kick, "canalvazio", false, null, "https://evil.example/ok.png", "CanalVazio");
            Detalhe(LiveSite.Kick, "canallongodemaisparacaberinteironalinha", true, 12_345, null, "CanalLongoDemaisParaCaberInteiroNaLinha");

            _painel.SelecionarConta(0);
            _painel.Aba = AbaDasLives;
            for (int i = 0; i < 8; i++)
            {
                _proximaLeituraLives = DateTime.MinValue;
                await LerParaAbaLivesAsync();
            }
            string texto() => _painel.TextoDaAba(AbaDasLives);
            bool leu = await esperar(() => texto().Contains("690 / 300 (1 h)") && texto().Contains("1.210 / 500 (1 h)") && texto().Contains("120 / 500 (1 h)"), 5);
            int leituras = _fakeTwitch.Count(p => p.StartsWith("leitura", StringComparison.Ordinal));
            _proximaLeituraLives = DateTime.MinValue;
            await LerParaAbaLivesAsync();
            await Task.Delay(800);
            SalvarAba("PokeIdleDeck-lives.png");
            _painel.Lives.RolarAteCanais();
            await Task.Delay(300);
            SalvarAba("PokeIdleDeck-lives-canais.png");
            check("painel: a aba Lives mostra bônus, vínculo, canais e saldo, e não relê o que leu há menos de 30 min",
                leu && texto().Contains("2 h 05 min") && texto().Contains("não vinculada") && texto().Contains("offline")
                && leituras == 2 && _fakeTwitch.Count == 2 && _fakeRedeems.Count == 0,
                $"leituras={leituras} depois={_fakeTwitch.Count} resgates={_fakeRedeems.Count} texto='{texto()}'");

            bool fotos = _fotosLives.Obter(new Uri("https://static-cdn.jtvnw.net/teste/ok.png")) is not null
                && await esperar(() => _fotosLives.Obter(new Uri("https://files.kick.com/teste/ok.webp")) is not null && FotosDeTeste.Pedidos == 3, 3);
            bool recusou = _fotosLives.Obter(new Uri("https://static-cdn.jtvnw.net/teste/grande.png")) is null;
            int pedidos = FotosDeTeste.Pedidos;
            bool semHostEstranho = _fotosLives.Obter(new Uri("https://evil.example/ok.png")) is null && FotosDeTeste.Pedidos == pedidos;
            using (var outra = new FotosCanais(Path.Combine(_root, "fotos-canais"), _logLives, new FotosDeTeste()))
                fotos &= await esperar(() => outra.Obter(new Uri("https://static-cdn.jtvnw.net/teste/ok.png")) is not null, 3) && FotosDeTeste.Pedidos == pedidos;
            check("lives: a foto do canal vem em PNG e WebP, com limite de tamanho, só dos hosts da Twitch e da Kick, e é guardada em disco",
                fotos && recusou && semHostEstranho && pedidos == 3, $"fotos={fotos} recusou={recusou} host={semHostEstranho} pedidos={pedidos}");

            ((IAcoesLives)this).ResgatarAgora(0, SiteLive.Kick, "biscoitao");
            bool semVinculo = await esperar(() => texto().Contains("os pontos voltariam"), 3) && _fakeRedeems.Count == 0;
            _bonusLives[0]!.Kick!.Linked = true;
            string pergunta = "";
            _confirmarResgate = t =>
            {
                pergunta = t;
                _painel.SelecionarConta(1);
                return true;
            };
            await ResgatarAgoraAsync(0, SiteLive.Kick, "biscoitao");
            bool cancelouPelaConta = _fakeRedeems.Count == 0;
            _painel.SelecionarConta(0);
            _confirmarResgate = _ => false;
            await ResgatarAgoraAsync(0, SiteLive.Kick, "biscoitao");
            bool cancelouNaPergunta = _fakeRedeems.Count == 0 && texto().Contains("Resgate cancelado");
            _confirmarResgate = _ => _fakePausedRewards.Add("cap");
            await ResgatarAgoraAsync(0, SiteLive.Kick, "biscoitao");
            bool mudou = _fakeRedeems.Count == 0 && texto().Contains("O preço ou o pacote mudou");
            _fakePausedRewards.Clear();
            check("lives: Resgatar agora não gasta sem vínculo, sem confirmação, com a conta trocada ou com o pacote diferente do confirmado",
                semVinculo && cancelouPelaConta && cancelouNaPergunta && mudou && pergunta.Contains("Gasta 500 dos 1.210 pontos e sobram 710"),
                $"vinculo={semVinculo} conta={cancelouPelaConta} pergunta={cancelouNaPergunta} mudou={mudou} resgates={_fakeRedeems.Count} texto='{pergunta}' aba='{texto()}'");

            _confirmarResgate = _ => true;
            var primeiro = ResgatarAgoraAsync(0, SiteLive.Kick, "biscoitao");
            await ResgatarAgoraAsync(0, SiteLive.Kick, "biscoitao");
            bool segundoRecusado = texto().Contains("Há outro resgate em andamento") || !primeiro.IsCompleted;
            await primeiro;
            check("lives: Resgatar agora gasta uma vez só, mesmo com dois cliques, e entra nos últimos resgates",
                segundoRecusado && _fakeRedeems.Count == 1 && _fakePoints["biscoitao"] == 710 && texto().Contains("Resgatei Captura em biscoitao")
                && _redeemLog.LinesOf(0).Any(l => l.Contains("biscoitao: resgatou ", StringComparison.Ordinal)),
                $"resgates={string.Join(" | ", _fakeRedeems)} saldo={_fakePoints["biscoitao"]} texto='{texto()}'");

            _fakePoints["biscoitao"] = 1210;
            await ResgatarAgoraAsync(0, SiteLive.Kick, "biscoitao");
            check("lives: com os pontos devolvidos pelo jogo, Resgatar agora para em vez de gastar de novo",
                _fakeRedeems.Count == 1 && _redeemKick[0].Stopped is not null && texto().Contains("está parado"),
                $"resgates={_fakeRedeems.Count} parado={_redeemKick[0].Stopped} texto='{texto()}'");
            _redeemKick[0].Restart();

            _redeemKick[0].KickScript(KickApi, "canalvazio", "x", KickReward.Xp);
            _redeemKick[0].Apply("canalvazio", "");
            check("lives: um resgate automático sem resposta segura o canal para não gastar duas vezes",
                _redeemKick[0].Hold("canalvazio") is null && _redeemKick[0].Blocked("canalvazio"), "");

            _fakeRedeems.Clear();
            _fakePoints["biscoitao"] = 1000;
            _fakePoints["yetz"] = 1000;
            _config.RedeemKick[0] = KickReward.Xp;
            _redeemKick[0].Restart();
            _fakeKickAfterRedeem = _ => MudarBonusLive(0, SiteLive.Kick, null);
            await RedeemKickAsync();
            _fakeKickAfterRedeem = null;
            int depoisDaTroca = _fakeRedeems.Count;
            _config.RedeemKick[0] = KickReward.Capture;
            _redeemKick[0].Restart();

            _fakeTwitchPoints["rodil"] = 900;
            var guardaAntes = _config.BonusGuard[0];
            _config.BonusGuard[0] = true;
            _guard.Restart();
            var vencendo = new BonusSummary { Connected = true, Twitch = new BonusSite { Linked = true, Left = new() { ["xp"] = 60 } } };
            _fakeTwitchAfterRead = _ => MudarGuarda(0, false);
            _fakeTwitch.Clear();
            await GuardBonusAsync(0, vencendo);
            _fakeTwitchAfterRead = null;
            bool guardaLeu = _fakeTwitch.Any(p => p.StartsWith("leitura rodil", StringComparison.Ordinal));
            bool guardaParou = !_fakeTwitch.Any(p => p.StartsWith("resgate", StringComparison.Ordinal)) && _fakeTwitchPoints["rodil"] == 900;
            _config.BonusGuard[0] = guardaAntes;
            _fakeTwitchPoints["rodil"] = 45;
            _fakeTwitch.Clear();
            check("lives: trocar o bônus ou desligar a guarda no meio interrompe os resgates seguintes",
                depoisDaTroca == 1 && guardaLeu && guardaParou, $"resgates={depoisDaTroca} leu={guardaLeu} parou={guardaParou} pedidos={string.Join(" | ", _fakeTwitch)}");

            await ResgatarAgoraAsync(0, SiteLive.Twitch, "tftoddy");
            check("lives: Resgatar agora na Twitch resgata o bônus escolhido da conta",
                _fakeTwitchPoints["tftoddy"] == 390 && _fakeTwitch.Count(p => p.StartsWith("resgate tftoddy xp 300", StringComparison.Ordinal)) == 1,
                $"saldo={_fakeTwitchPoints["tftoddy"]} pedidos={string.Join(" | ", _fakeTwitch)} texto='{texto()}'");

            var itens = _painel.Lives.AbrirMenuDe(SiteLive.Twitch, "rodil");
            bool abriu = _painel.Lives.MenuAberto;
            _painel.SelecionarConta(1);
            bool fechou = await esperar(() => !_painel.Lives.MenuAberto, 3);
            _painel.SelecionarConta(0);
            check("lives: o menu do canal explica por que não resgata e fecha ao trocar de conta",
                abriu && fechou && itens[0] == "Resgatar agora (faltam 255 pontos) [off]" && itens[^1] == "Abrir no navegador",
                $"abriu={abriu} fechou={fechou} itens={string.Join(" | ", itens)}");

            _painel.Lives.EscolherBonus(SiteLive.Twitch, 0);
            check("lives: mudar o bônus grava só na conta mostrada",
                _config.RedeemTwitch[0] is null && _config.RedeemTwitch.Skip(1).SequenceEqual(resgateTwitch.Skip(1)) && _config.RedeemKick[0] == KickReward.Capture,
                $"twitch={string.Join(",", _config.RedeemTwitch)} kick={string.Join(",", _config.RedeemKick)}");
        }
        finally
        {
            _confirmarResgate = null;
            _fakeKickAfterRedeem = null;
            _fakeTwitchAfterRead = null;
            _bonusLives[0] = null;
            _config.KickChannels = kickAntes;
            _config.TwitchChannels = twitchAntes;
            _config.RedeemKick = resgateKick;
            _config.RedeemTwitch = resgateTwitch;
            _saldosLives.Clear();
            _painel.Aba = abaAntes;
        }
    }

    private sealed class FotosDeTeste : HttpMessageHandler
    {
        private const string Webp = "UklGRiIAAABXRUJQVlA4IBYAAAAwAQCdASoBAAEADsD+JaQAA3AAAAAA";

        private static int _pedidos;

        public static int Pedidos => Volatile.Read(ref _pedidos);

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref _pedidos);
            var grande = request.RequestUri!.AbsolutePath.Contains("grande", StringComparison.Ordinal);
            var dados = grande ? new byte[300 * 1024] : request.RequestUri.Host == "files.kick.com" ? Convert.FromBase64String(Webp) : Png();
            return Task.FromResult(new HttpResponseMessage { Content = new ByteArrayContent(dados) });
        }

        private static byte[] Png()
        {
            using var imagem = new Bitmap(70, 70);
            using (var g = Graphics.FromImage(imagem))
                g.Clear(Color.SteelBlue);
            using var saida = new MemoryStream();
            imagem.Save(saida, System.Drawing.Imaging.ImageFormat.Png);
            return saida.ToArray();
        }
    }
}
