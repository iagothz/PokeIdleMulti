using System.Collections.Concurrent;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading.Channels;
using PokeIdleDeck.Painel.Automacao;
using PokeIdleDeck.Painel.Configuracao;
using PokeIdleDeck.Painel.Dominio;
using PokeIdleDeck.Painel.Persistencia;
using PokeIdleDeck.Painel.Protocolo;
using PokeIdleDeck.Painel.Registro;

namespace PokeIdleDeck.Painel.Conta;

public sealed class ServicoConta : IAsyncDisposable, IConsultaConta
{
    private const string PrefixoResultado = MensagemPagina.Prefixo + "{\"tipo\":\"resultadoComando\"";
    private const string PrefixoDiagnostico = MensagemPagina.Prefixo + "{\"tipo\":\"diagnostico\"";
    private const string PrefixoConexao = MensagemPagina.Prefixo + "{\"tipo\":\"conexao\"";
    private static readonly TimeSpan Inatividade = TimeSpan.FromSeconds(90);
    private static readonly TimeSpan EsperaResposta = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan IntervaloEvento = TimeSpan.FromMilliseconds(250);
    private static readonly TimeSpan IntervaloAvisoDescarte = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan IntervaloTique = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan IntervaloTiqueMercado = TimeSpan.FromMilliseconds(250);
    private static readonly TimeSpan IntervaloCheckpoint = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan IntervaloBackup = TimeSpan.FromMinutes(5);

    private readonly string _pastaBancos;
    private readonly ILogPainel _log;
    private readonly Func<string, Task> _postarNaPagina;
    private readonly TimeProvider _relogio;
    private readonly Channel<(string Bruto, int Geracao, int Conexao)> _fila;
    private readonly Channel<Action> _acoes = Channel.CreateUnbounded<Action>(new UnboundedChannelOptions { SingleReader = true });
    private readonly AplicacaoConta _aplicacao;
    private readonly LimitadorComandos _limitador = new();
    private readonly ConcurrentDictionary<int, TaskCompletionSource<ResultadoComando>> _pendentes = new();
    private readonly CancellationTokenSource _cancelamento = new();
    private readonly object _travaEvento = new();
    private readonly Task _laco;
    private readonly Task _relogioTique;
    private readonly Task _relogioMercado;

    private volatile Instantaneo _base;
    private volatile BancoConta? _banco;
    private volatile bool _estadoRecebeuWelcome;
    private volatile bool _socketAberto;
    private int _conexao;
    private volatile int _conexaoDoLogin;
    private volatile TaskCompletionSource _portao = Liberado();
    private string? _nickComFalha;
    private long _ultimaMensagemTicks = -1;
    private long _descartadas;
    private long _processadas;
    private long _descartadasAvisadas;
    private DateTimeOffset _ultimoAvisoDescarte = DateTimeOffset.MinValue;
    private DateTimeOffset _ultimaEmissao = DateTimeOffset.MinValue;
    private bool _emissaoAgendada;
    private int _proximoId;
    private int _geracao;
    private int _geracaoAplicada;
    private string? _nickAtual;
    private DateTimeOffset _ultimoCheckpoint;
    private DateTimeOffset _ultimoBackup;
    private bool _encerrado;
    private int _descartado;

    public ServicoConta(int conta, string pastaBancos, ILogPainel log, Func<string, Task> postarNaPagina, ConfigPainel? config = null, TimeProvider? relogio = null, int capacidadeFila = 2000)
    {
        _pastaBancos = pastaBancos;
        _log = log.ComModulo("conta" + (conta + 1));
        _postarNaPagina = postarNaPagina;
        _relogio = relogio ?? TimeProvider.System;
        _aplicacao = new AplicacaoConta(_log, config ?? ConfigPainel.Padrao, AgoraMs);
        var postador = new PostadorJogo(c => EnviarAsync(c), a => _acoes.Writer.TryWrite(a), _log.ComModulo("automacao"));
        postador.Resultado += (id, enviado, recusa) =>
        {
            _aplicacao.Automacao.AoResultado(id, enviado, recusa);
            PublicarModelo();
        };
        postador.ResultadoPorTipo += _aplicacao.AoResultadoComandoMercado;
        _aplicacao.MercadoMudou += PublicarModelo;
        _aplicacao.DefinirPostador(postador.Postar);
        _aplicacao.DefinirConexao(() => _socketAberto && _estadoRecebeuWelcome && _conexaoDoLogin == Volatile.Read(ref _conexao));
        _base = new Instantaneo(conta, false, null, null, null, null, null, null, 0, 0);
        _ultimoCheckpoint = _relogio.GetUtcNow();
        _ultimoBackup = _ultimoCheckpoint;
        _aplicacao.SessaoEncerrada += BackupAutomatico;
        _fila = Channel.CreateBounded<(string, int, int)>(
            new BoundedChannelOptions(capacidadeFila) { FullMode = BoundedChannelFullMode.DropOldest, SingleReader = true },
            _ => Interlocked.Increment(ref _descartadas));
        _laco = Task.Run(() => ProcessarAsync(_cancelamento.Token));
        _relogioTique = Task.Run(() => TiquesAsync(_cancelamento.Token));
        _relogioMercado = Task.Run(() => TiquesMercadoAsync(_cancelamento.Token));
    }

    public event Action<Instantaneo>? Mudou;

    public event Action? BancoAberto;

    public string? RaizBackup { get; init; }

    public string? RotuloBackup { get; init; }

    public string Versao { get; init; } = "0.0.0";

    public void FazerBackup() => NoLaco(() => FazerBackupAgora());

    public void ImportarBackup(IReadOnlyList<string> textos) => NoLaco(() => _aplicacao.ImportarBackup(textos));

    public void DefinirBackupAutomatico(bool ligado) => NoLaco(() => _aplicacao.DefinirBackupAutomatico(ligado));

    public void LimparHistorico() => NoLaco(_aplicacao.LimparHistorico);

    public Task<bool> ImportacaoPendenteAsync() => NoLacoAsync(() => _banco is not null && !_aplicacao.Importacao.Feita);

    public Task<string?> IniciarImportacaoAsync() => NoLacoAsync(() =>
    {
        if (_banco is null)
            return null;
        _aplicacao.IniciarImportacao();
        return (string?)_banco.Nick;
    });

    public Task<int> ImportarLoteAsync(string loja, JsonArray registros, int? totalDaLoja) => NoLacoAsync(() => _aplicacao.ImportarLote(loja, registros, totalDaLoja));

    public Task<bool> ConcluirImportacaoAsync() => NoLacoAsync(_aplicacao.ConcluirImportacao);

    public void FalharImportacao(string motivo) => NoLaco(() => _aplicacao.FalharImportacao(motivo));

    private Task<T> NoLacoAsync<T>(Func<T> funcao)
    {
        var espera = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        var aceito = _acoes.Writer.TryWrite(() =>
        {
            try
            {
                espera.SetResult(funcao());
            }
            catch (Exception erro)
            {
                espera.SetException(erro);
            }
            PublicarModelo();
        });
        if (!aceito)
            espera.SetCanceled();
        return espera.Task;
    }

    public Instantaneo Atual
    {
        get
        {
            var ticks = Interlocked.Read(ref _ultimaMensagemTicks);
            DateTimeOffset? ultima = ticks < 0 ? null : new DateTimeOffset(ticks, TimeSpan.Zero);
            var conectado = _estadoRecebeuWelcome && ultima is { } u && _relogio.GetUtcNow() - u < Inatividade;
            return _base with { Conectado = conectado, UltimaMensagemEm = ultima, Descartadas = Interlocked.Read(ref _descartadas), Processadas = Interlocked.Read(ref _processadas) };
        }
    }

    internal BancoConta? Banco => _banco;

    public void ReceberDaPagina(string bruto)
    {
        if (bruto is null || !bruto.StartsWith(MensagemPagina.Prefixo, StringComparison.Ordinal))
            return;
        if (bruto.StartsWith(PrefixoResultado, StringComparison.Ordinal))
        {
            ResolverResultado(bruto);
            return;
        }
        if (bruto.StartsWith(PrefixoConexao, StringComparison.Ordinal))
        {
            LerConexao(bruto);
            return;
        }
        if (!bruto.StartsWith(PrefixoDiagnostico, StringComparison.Ordinal))
            Interlocked.Exchange(ref _ultimaMensagemTicks, _relogio.GetUtcNow().UtcTicks);
        _fila.Writer.TryWrite((bruto, Volatile.Read(ref _geracao), Volatile.Read(ref _conexao)));
    }

    public void DefinirCatalogos(CatalogoEspecies especies, CatalogoItens itens) =>
        _acoes.Writer.TryWrite(() => _aplicacao.DefinirCatalogos(especies, itens));

    public void DefinirMetaTreinador(int? nivel) =>
        _acoes.Writer.TryWrite(() =>
        {
            _aplicacao.DefinirMetaTreinador(nivel);
            PublicarModelo();
        });

    public void ConfirmarAvisoSazonal(long desde) =>
        _acoes.Writer.TryWrite(() =>
        {
            _aplicacao.ConfirmarAvisoSazonal(desde);
            PublicarModelo();
        });

    public void SalvarPreferenciasAutomacao(PreferenciasAutomacao preferencias) =>
        NoLaco(() => _aplicacao.SalvarPreferenciasAutomacao(preferencias));

    public void AlterarPreferenciasAutomacao(Func<PreferenciasAutomacao, PreferenciasAutomacao> mudar, string? nickEsperado) =>
        NoLaco(() => _aplicacao.AlterarPreferenciasAutomacao(mudar, nickEsperado));

    public void VarrerMercado(string? nickEsperado) => NoLaco(() => _aplicacao.VarrerMercado(nickEsperado));

    public void PararMercado(string? nickEsperado) => NoLaco(() => _aplicacao.PararMercado(nickEsperado));

    public void AlterarPreferenciasMercado(Func<PreferenciasMercado, PreferenciasMercado> mudar, string? nickEsperado) =>
        NoLaco(() => _aplicacao.AlterarPreferenciasMercado(mudar, nickEsperado));

    public void ComprarAnuncio(string id, double preco, string? nickEsperado) => NoLaco(() => _aplicacao.ComprarAnuncio(id, preco, nickEsperado));

    public void DefinirAutoVenda(bool ativo, string? nickEsperado) => NoLaco(() => _aplicacao.DefinirAutoVenda(ativo, nickEsperado));

    public void Viajar(string slug) => NoLaco(() => _aplicacao.Automacao.Viajar(slug));

    public void CancelarViagem() => NoLaco(() => _aplicacao.Automacao.CancelarViagem());

    public void PedirTopCatch(bool ranking) => NoLaco(() => _aplicacao.Automacao.PedirTopCatch(ranking));

    public void PularHuntTopCatch(string slug) => NoLaco(() => _aplicacao.Automacao.PularHuntTopCatch(slug));

    public Task<T> Consultar<T>(Func<AplicacaoConta, T> consulta)
    {
        var resposta = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        if (!_acoes.Writer.TryWrite(() =>
            {
                try
                {
                    resposta.TrySetResult(consulta(_aplicacao));
                }
                catch (Exception erro)
                {
                    resposta.TrySetException(erro);
                }
            }))
            resposta.TrySetCanceled();
        return resposta.Task;
    }

    private void NoLaco(Action acao) =>
        _acoes.Writer.TryWrite(() =>
        {
            acao();
            PublicarModelo();
        });

    public Task<ResultadoComando> EnviarLeituraAsync(Comando? comando, CancellationToken ct = default) =>
        comando is not null && Comandos.DeLeitura.Contains(comando.T)
            ? EnviarAsync(comando, ct)
            : Task.FromResult(Registrar(new ResultadoComando(0, comando?.T ?? "", false, MotivoRecusa.Invalido)));

    public void PausarAutomacao(DateTimeOffset ate) => NoLaco(() => _aplicacao.PausarAutomacao(ate.ToUnixTimeMilliseconds()));

    public void RetomarAutomacao() => NoLaco(_aplicacao.RetomarAutomacao);

    private void LerConexao(string bruto)
    {
        try
        {
            var dados = JsonNode.Parse(bruto.AsSpan(MensagemPagina.Prefixo.Length).ToString())?["dados"];
            var aberta = dados?["aberta"]?.GetValue<bool>() == true;
            var nova = aberta && dados?["nova"]?.GetValue<bool>() == true;
            if (nova || (_socketAberto && !aberta))
                Interlocked.Increment(ref _conexao);
            if (aberta != _socketAberto)
                _log.Info(aberta ? "Conexão com o jogo aberta" : "Conexão com o jogo fechada");
            _socketAberto = aberta;
        }
        catch (Exception erro) when (erro is System.Text.Json.JsonException or InvalidOperationException or FormatException)
        {
            _log.Warn("Aviso de conexão inválido da página", null, erro);
        }
    }

    internal async Task<ResultadoComando> EnviarAsync(Comando? comando, CancellationToken ct = default)
    {
        if (comando is null)
            return Registrar(new ResultadoComando(0, "", false, MotivoRecusa.Invalido));
        if (!_limitador.Permitir(comando.T, _relogio.GetUtcNow().ToUnixTimeMilliseconds()))
            return Registrar(new ResultadoComando(0, comando.T, false, MotivoRecusa.Limite));
        var id = Interlocked.Increment(ref _proximoId);
        var espera = new TaskCompletionSource<ResultadoComando>(TaskCreationOptions.RunContinuationsAsynchronously);
        _pendentes[id] = espera;
        try
        {
            await _postarNaPagina(EnvelopeComando.Montar(id, comando)).ConfigureAwait(false);
        }
        catch (Exception erro)
        {
            _pendentes.TryRemove(id, out _);
            _log.Error("Falha ao postar comando na página", new Dictionary<string, object?> { ["t"] = comando.T }, erro);
            return Registrar(new ResultadoComando(id, comando.T, false, MotivoRecusa.Erro));
        }
        try
        {
            return Registrar(await espera.Task.WaitAsync(EsperaResposta, _relogio, ct).ConfigureAwait(false));
        }
        catch (TimeoutException)
        {
            _pendentes.TryRemove(id, out _);
            return Registrar(new ResultadoComando(id, comando.T, false, MotivoRecusa.Timeout));
        }
        catch (OperationCanceledException)
        {
            _pendentes.TryRemove(id, out _);
            throw;
        }
    }

    public void ReiniciarPagina()
    {
        Interlocked.Exchange(ref _ultimaMensagemTicks, -1);
        _estadoRecebeuWelcome = false;
        _base = _base with { Nick = null, HuntSlug = null, HuntNome = null, Level = null, Gold = null };
        var geracao = Interlocked.Increment(ref _geracao);
        _acoes.Writer.TryWrite(() =>
        {
            _geracaoAplicada = geracao;
            _aplicacao.ReiniciarPagina();
            _estadoRecebeuWelcome = false;
            _base = _base with { Nick = null, HuntSlug = null, HuntNome = null, Level = null, Gold = null };
        });
        _log.Info("Página da conta reiniciada");
        Emitir();
    }

    internal void PausarLaco() => _portao = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

    internal void SoltarLaco() => _portao.TrySetResult();

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _descartado, 1) == 1)
            return;
        _acoes.Writer.TryWrite(Encerrar);
        _acoes.Writer.TryComplete();
        _fila.Writer.TryComplete();
        _portao.TrySetResult();
        try
        {
            await _laco.ConfigureAwait(false);
        }
        catch (Exception erro) when (erro is not OperationCanceledException)
        {
            _log.Error("Laço da conta terminou com falha", null, erro);
        }
        finally
        {
            if (!_encerrado)
                Encerrar();
            _cancelamento.Cancel();
            try
            {
                await Task.WhenAll(_relogioTique, _relogioMercado).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
            }
            foreach (var id in _pendentes.Keys)
                if (_pendentes.TryRemove(id, out var espera))
                    espera.TrySetResult(new ResultadoComando(id, "", false, MotivoRecusa.Erro));
            TrocarBanco(null);
            _cancelamento.Dispose();
        }
    }

    private long AgoraMs() => _relogio.GetUtcNow().ToUnixTimeMilliseconds();

    private void Encerrar()
    {
        _encerrado = true;
        try
        {
            _aplicacao.Checkpoint();
        }
        catch (Exception erro)
        {
            _log.Error("Falha no checkpoint ao fechar a conta", null, erro);
        }
    }

    private async Task TiquesAsync(CancellationToken ct)
    {
        using var timer = new PeriodicTimer(IntervaloTique, _relogio);
        try
        {
            while (await timer.WaitForNextTickAsync(ct).ConfigureAwait(false))
                _acoes.Writer.TryWrite(Tique);
        }
        catch (OperationCanceledException)
        {
        }
    }

    private async Task TiquesMercadoAsync(CancellationToken ct)
    {
        using var timer = new PeriodicTimer(IntervaloTiqueMercado, _relogio);
        try
        {
            while (await timer.WaitForNextTickAsync(ct).ConfigureAwait(false))
                _acoes.Writer.TryWrite(_aplicacao.TiqueMercado);
        }
        catch (OperationCanceledException)
        {
        }
    }

    private void Tique()
    {
        var agora = _relogio.GetUtcNow();
        if (agora - _ultimoCheckpoint >= IntervaloCheckpoint)
        {
            _ultimoCheckpoint = agora;
            _aplicacao.Checkpoint();
        }
        _aplicacao.TiqueAutomacao();
        if (agora - _ultimoBackup >= IntervaloBackup)
        {
            _ultimoBackup = agora;
            if (_aplicacao.Rastreador.SessaoAtual is not null)
            {
                _aplicacao.Checkpoint();
                BackupAutomatico();
            }
        }
        PublicarModelo();
    }

    private void BackupAutomatico()
    {
        if (_aplicacao.BackupAutomaticoPronto)
            FazerBackupAgora();
    }

    private void FazerBackupAgora()
    {
        if (RaizBackup is null)
            return;
        _aplicacao.FazerBackup(new GravadorBackup(RaizBackup, RotuloBackup), Versao);
    }

    private void AvisarBancoAberto()
    {
        try
        {
            BancoAberto?.Invoke();
        }
        catch (Exception erro)
        {
            _log.Error("Falha ao avisar a abertura do banco", null, erro);
        }
    }

    private void PublicarModelo()
    {
        _base = _base with { Modelo = _aplicacao.Modelo() };
        Emitir();
    }

    private static TaskCompletionSource Liberado()
    {
        var t = new TaskCompletionSource();
        t.SetResult();
        return t;
    }

    private ResultadoComando Registrar(ResultadoComando r)
    {
        _log.Info(r.Enviado ? "Comando enviado" : "Comando recusado", new Dictionary<string, object?>
        {
            ["t"] = r.T,
            ["motivo"] = r.Motivo?.ToString(),
        });
        return r;
    }

    private void ResolverResultado(string bruto)
    {
        var msg = MensagemPagina.Ler(bruto);
        if (msg is null || ResultadoComando.Ler(msg.Dados) is not { } r)
        {
            _log.Warn("Resultado de comando fora do formato esperado");
            return;
        }
        if (_pendentes.TryRemove(r.Id, out var espera))
            espera.TrySetResult(r);
    }

    private async Task ProcessarAsync(CancellationToken ct)
    {
        var mensagens = _fila.Reader;
        var acoes = _acoes.Reader;
        Task<bool>? temAcao = null;
        Task<bool>? temMensagem = null;
        while (true)
        {
            await _portao.Task.ConfigureAwait(false);
            if (!DrenarAcoes())
                return;
            var lidas = 0;
            while (lidas < 256 && mensagens.TryRead(out var item))
            {
                lidas++;
                if (item.Geracao < _geracaoAplicada)
                    continue;
                try
                {
                    Processar(item.Bruto, item.Conexao);
                }
                catch (Exception erro)
                {
                    _log.Error("Falha ao processar mensagem da página", null, erro);
                }
                if (!DrenarAcoes())
                    return;
            }
            AvisarDescartes();
            if (lidas > 0)
                continue;
            temAcao = temAcao is { IsCompleted: false } ? temAcao : acoes.WaitToReadAsync(ct).AsTask();
            temMensagem = temMensagem is { IsCompleted: false } ? temMensagem : mensagens.WaitToReadAsync(ct).AsTask();
            await Task.WhenAny(temAcao, temMensagem).ConfigureAwait(false);
            if (temAcao.IsCompletedSuccessfully && !temAcao.Result && temMensagem.IsCompletedSuccessfully && !temMensagem.Result)
                return;
        }
    }

    private bool DrenarAcoes()
    {
        while (_acoes.Reader.TryRead(out var acao))
        {
            try
            {
                acao();
            }
            catch (Exception erro)
            {
                _log.Error("Falha ao executar ação da conta", null, erro);
            }
            if (_encerrado)
                return false;
        }
        return !_encerrado;
    }

    private void Processar(string bruto, int conexao)
    {
        var msg = MensagemPagina.Ler(bruto);
        if (msg is null)
        {
            _log.Warn("Mensagem do painel fora do formato esperado");
            return;
        }
        if (msg.Tipo == TipoMensagemPagina.Diagnostico)
        {
            _log.Debug("Diagnóstico da página", new Dictionary<string, object?> { ["dados"] = msg.Dados.ValueKind == JsonValueKind.Undefined ? null : msg.Dados.GetRawText() });
            return;
        }
        if (msg.Tipo != TipoMensagemPagina.Mensagem || msg.Dados.ValueKind != JsonValueKind.Object)
            return;
        var dados = JsonNode.Parse(msg.Dados.GetRawText());
        EncerrarSeTrocouDeConta(dados);
        var resultado = _aplicacao.Receber(dados, AgoraMs());
        Interlocked.Increment(ref _processadas);
        if (AplicacaoConta.TrazEstadoCheio(dados))
            _conexaoDoLogin = conexao;
        if (resultado is ResultadoAplicacao.Welcome or ResultadoAplicacao.Estado)
            Atualizar();
    }

    private void EncerrarSeTrocouDeConta(JsonNode? dados)
    {
        if (Json.Texto(dados?["estado"]?["nick"]) is not { Length: > 0 } nick)
            return;
        if (_nickAtual is not null && !string.Equals(_nickAtual, nick, StringComparison.OrdinalIgnoreCase))
        {
            _log.Info("Conta trocada na página; encerrando a sessão da conta anterior");
            _aplicacao.Encerrar("troca de conta");
        }
        _nickAtual = nick;
    }

    private void Atualizar()
    {
        var estado = _aplicacao.Estado;
        var j = estado.Jogador();
        var hunt = estado.HuntPorSlug(j?.HuntSlug);
        _base = _base with
        {
            Nick = j?.Nick,
            HuntSlug = j?.HuntSlug,
            HuntNome = hunt?.Nome,
            Level = j?.Level is double l ? (int)l : null,
            Gold = j?.Gold is double g ? (long)g : null,
        };
        _estadoRecebeuWelcome = estado.RecebeuWelcome;
        SincronizarBanco(j?.Nick);
        PublicarModelo();
    }

    private void SincronizarBanco(string? nick)
    {
        if (string.IsNullOrEmpty(nick))
            return;
        if (_banco is { } atual && string.Equals(atual.Nick, nick, StringComparison.OrdinalIgnoreCase))
            return;
        if (string.Equals(_nickComFalha, nick, StringComparison.Ordinal))
            return;
        _aplicacao.UsarRepositorio(null);
        TrocarBanco(null);
        try
        {
            var banco = BancoConta.Abrir(_pastaBancos, nick);
            banco.GravarMeta("abertoEm", JsonSerializer.Serialize(_relogio.GetUtcNow().ToUnixTimeMilliseconds()));
            _banco = banco;
            _nickComFalha = null;
            _aplicacao.UsarRepositorio(new RepositorioSessoes(banco, _log.ComModulo("sessoes")));
            _log.Info("Banco da conta aberto", new Dictionary<string, object?> { ["versao"] = banco.VersaoEsquema });
            AvisarBancoAberto();
        }
        catch (Exception erro)
        {
            _nickComFalha = nick;
            _log.Error("Falha ao abrir o banco da conta; seguindo sem persistência", null, erro);
        }
    }

    private void TrocarBanco(BancoConta? novo)
    {
        var antigo = _banco;
        _banco = novo;
        if (antigo is null)
            return;
        try
        {
            antigo.Dispose();
            _log.Info("Banco da conta fechado");
        }
        catch (Exception erro)
        {
            _log.Error("Falha ao fechar o banco da conta", null, erro);
        }
    }

    private void AvisarDescartes()
    {
        var total = Interlocked.Read(ref _descartadas);
        var agora = _relogio.GetUtcNow();
        if (total == _descartadasAvisadas || agora - _ultimoAvisoDescarte < IntervaloAvisoDescarte)
            return;
        _log.Warn("Mensagens descartadas por fila cheia", new Dictionary<string, object?> { ["novas"] = total - _descartadasAvisadas, ["total"] = total });
        _descartadasAvisadas = total;
        _ultimoAvisoDescarte = agora;
    }

    private void Emitir()
    {
        TimeSpan espera;
        lock (_travaEvento)
        {
            var agora = _relogio.GetUtcNow();
            var decorrido = agora - _ultimaEmissao;
            if (decorrido >= IntervaloEvento)
            {
                _ultimaEmissao = agora;
                espera = TimeSpan.Zero;
            }
            else
            {
                if (_emissaoAgendada)
                    return;
                _emissaoAgendada = true;
                espera = IntervaloEvento - decorrido;
            }
        }
        if (espera == TimeSpan.Zero)
        {
            Disparar();
            return;
        }
        _ = EmitirDepoisAsync(espera);
    }

    private async Task EmitirDepoisAsync(TimeSpan espera)
    {
        try
        {
            await Task.Delay(espera, _relogio, _cancelamento.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            return;
        }
        lock (_travaEvento)
        {
            _emissaoAgendada = false;
            _ultimaEmissao = _relogio.GetUtcNow();
        }
        Disparar();
    }

    private void Disparar()
    {
        try
        {
            Mudou?.Invoke(Atual);
        }
        catch (Exception erro)
        {
            _log.Error("Falha em ouvinte do painel", null, erro);
        }
    }
}
