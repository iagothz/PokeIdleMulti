using System.Text.Json.Nodes;
using PokeIdleDeck.Painel.Analise;
using PokeIdleDeck.Painel.Dominio;
using PokeIdleDeck.Painel.Protocolo;
using PokeIdleDeck.Painel.Registro;

namespace PokeIdleDeck.Painel.Automacao;

public sealed record DependenciasAutomacao(
    Func<PreferenciasAutomacao> Preferencias,
    Func<Jogador?> Jogador,
    Postar Postar,
    Func<KindCompra, long, double?> Preco,
    Func<string, string?> MelhorDaHunt,
    Func<IReadOnlyList<CandidataRotacao>> CandidatasRotacao,
    Func<string, int?> EspeciePorNome,
    Func<string, DestinoFarm?>? DestinoFarm,
    Func<string?>? SemanaTopCatch,
    Func<IReadOnlySet<string>, IReadOnlyList<AlvoTopCatch>?>? AlvosTopCatch,
    Func<long> Agora,
    ILogPainel Log,
    int PrimeiroIdComando = 1,
    Func<bool>? Conectado = null,
    Func<long?>? PausaAte = null,
    Action<ModoAutomacao, string>? MudarModo = null,
    Func<long, InfoItem?>? InfoItem = null,
    Func<EstadoPasse?>? Passe = null,
    Func<PreyDoDia?>? Prey = null,
    Func<Hunt?>? HuntAtual = null,
    Func<IReadOnlyList<Hunt>>? MelhoresHunts = null,
    Func<int, string?>? NomeEspecie = null);

public sealed record InfoItem(string? Categoria, double? Preco);

public sealed record ModeloAutomacao(
    bool Ligada,
    bool Vip,
    StatusViagem? Viagem,
    ResultadoViagem? UltimaViagem,
    IReadOnlyList<RegistroComando> Comandos,
    DestinoFarm? Farm,
    StatusCaca? TopCatch,
    bool NaTorre = false,
    ModoAutomacao Modo = ModoAutomacao.Manual,
    long? PausaAte = null,
    string? Aviso = null,
    EstadoPasse? Passe = null,
    StatusPrey? Prey = null,
    double? NivelTreinador = null);

public sealed class ServicoAutomacao
{
    private readonly DependenciasAutomacao _d;
    private readonly Viagem _viagem;
    private readonly AutoBallDex _autoBall;
    private readonly CapturaCaidos _caidos;
    private readonly Reposicao _reposicao;
    private readonly MelhorAtivo _melhorAtivo;
    private readonly Rotacao _rotacao;
    private readonly FarmItem _farm;
    private readonly CacaTopCatch _caca;
    private readonly Cura _cura;
    private readonly ColetaPasse _passe;
    private readonly PreyAutomatico _prey;
    private bool _avisouTorre;

    public ServicoAutomacao(DependenciasAutomacao d)
    {
        _d = d;
        PreferenciasAutomacao P() => d.Preferencias();
        Guardiao = new Guardiao(P, d.Conectado ?? (() => true), NaTorre, d.PausaAte ?? (() => null), d.Agora);
        Emissor = new Emissor(d.Postar, Guardiao, d.Agora, d.Log, d.PrimeiroIdComando);
        Emissor.Recuou += Recuar;
        Emissor.Recusou += AoRecusar;
        var ctx = new Contexto(this);
        _viagem = new Viagem(ctx);
        _autoBall = new AutoBallDex(ctx);
        _caidos = new CapturaCaidos(ctx, d.EspeciePorNome, () =>
            d.Jogador() is { } j ? CapturaCaidos.EscolherBola(j, P().BolaCaidos, id => d.Preco(KindCompra.Ball, id)) : null);
        _cura = new Cura(ctx, P, d.InfoItem ?? (_ => null), MudarModo, () => (d.Conectado?.Invoke() ?? true) && !(d.PausaAte?.Invoke() is long ate && ate > d.Agora()));
        _passe = new ColetaPasse(ctx, () => d.Passe?.Invoke(), () => P().Modo);
        _prey = new PreyAutomatico(ctx, new OpcoesPrey(
            () => d.Prey?.Invoke(),
            () => _caca!.Ativa() ? null : d.HuntAtual?.Invoke(),
            () => d.MelhoresHunts?.Invoke() ?? [],
            () => _viagem.Status is not null,
            () => P().Modo));
        _reposicao = new Reposicao(ctx, () => P().Reposicao.Regras, () => P().Reposicao.ReservaGold, d.Preco);
        _melhorAtivo = new MelhorAtivo(ctx, d.MelhorDaHunt);
        _rotacao = new Rotacao(ctx, new OpcoesRotacao(
            () => P().Rotacao.Criterio,
            d.CandidatasRotacao,
            slug => _viagem.Iniciar(slug, OrigensAutomacao.Rotacao),
            () => _viagem.Status is not null,
            () => P().Rotacao.ReavaliarMin * 60_000L,
            () => P().Rotacao.MargemPct / 100));
        _farm = new FarmItem(ctx, new OpcoesFarmItem(
            () => P().Farm.Item,
            item => d.DestinoFarm?.Invoke(item),
            () => P().Rotacao.ReavaliarMin * 60_000L,
            slug => _viagem.Iniciar(slug, OrigensAutomacao.Farm),
            () => _viagem.Status is not null));
        _caca = new CacaTopCatch(ctx, new OpcoesCaca(
            () => d.SemanaTopCatch?.Invoke(),
            pulados => d.AlvosTopCatch?.Invoke(pulados),
            () => P().TopCatch.LimiteMin * 60_000L,
            slug => _viagem.Iniciar(slug, OrigensAutomacao.TopCatch),
            () => _viagem.Status is not null,
            () => _viagem.Ultimo));
    }

    public Emissor Emissor { get; }

    public Guardiao Guardiao { get; }

    public static string AvisoRecuo(MotivoRecusa motivo) =>
        $"Voltei para Recomendar depois de {Guardiao.FalhasParaRecuar} comandos recusados seguidos; o último motivo foi {TextoRecusa(motivo)}.";

    private static string TextoRecusa(MotivoRecusa m) => m switch
    {
        MotivoRecusa.Invalido => "comando inválido",
        MotivoRecusa.Timeout => "sem resposta da página",
        _ => "erro ao enviar",
    };

    private void Recuar(MotivoRecusa motivo) => MudarModo(AvisoRecuo(motivo));

    private void MudarModo(string aviso)
    {
        _d.Log.Warn("Automação voltou para Recomendar", Ctx.De(("aviso", aviso)));
        _d.MudarModo?.Invoke(ModoAutomacao.Recomendar, aviso);
    }

    public void PedirTopCatch(bool ranking = false)
    {
        Emissor.Enviar(Comando.TopCatchPedir(), "top-catch");
        if (ranking)
            Emissor.Enviar(Comando.RankingPedir(), "top-catch");
    }

    public void PularHuntTopCatch(string slug) => _caca.Pular(slug);

    public bool Viajar(string slug)
    {
        var p = _d.Preferencias();
        if (!p.Viagem || NaTorre() || _d.Jogador() is null)
            return false;
        _viagem.Iniciar(slug, OrigensAutomacao.Usuario);
        return true;
    }

    public void CancelarViagem() => _viagem.Cancelar();

    private bool NaTorre() => _d.Jogador()?.NaTorre == true;

    private bool FarmAtivo(PreferenciasAutomacao p) => p.Farm.Ligado && p.Farm.Item is not null && _d.DestinoFarm is not null;

    private void Pausar()
    {
        _viagem.Cancelar();
        _rotacao.Reiniciar();
        _farm.Reiniciar();
        _caca.Reiniciar();
        _prey.Reiniciar();
    }

    public void Tique()
    {
        var p = _d.Preferencias();
        if (!p.Ligada || _d.Jogador() is null)
        {
            if (_d.Jogador() is not null && !NaTorre() && _viagem.Status?.Dono == OrigensAutomacao.Usuario)
                Proteger("viagem", _viagem.Tique);
            else
                Proteger("pausa", Pausar);
            return;
        }
        if (NaTorre())
        {
            if (!_avisouTorre)
                _d.Log.Info("Na Torre Eterna: viagens, reposição e troca de ativo pausadas");
            _avisouTorre = true;
            Proteger("pausa", Pausar);
            Proteger("caidos", () => CapturarCaidos(p));
            if (p.Passe)
                Proteger("passe", _passe.Tique);
            return;
        }
        _avisouTorre = false;
        Proteger("viagem", _viagem.Tique);
        Proteger("caidos", () => CapturarCaidos(p));
        if (p.Reposicao.Ligada)
            Proteger("reposicao", () => _reposicao.Tique());
        Proteger("cura", _cura.Tique);
        if (p.Passe)
            Proteger("passe", _passe.Tique);
        if (p.MelhorAtivo && _viagem.Status is null)
            Proteger("melhor-ativo", () => _melhorAtivo.Tique());
        Proteger("top-catch", () =>
        {
            if (p.TopCatch.Ligado && _d.AlvosTopCatch is not null)
                _caca.Tique();
            else
                _caca.Reiniciar();
        });
        if (_caca.Ativa())
        {
            _rotacao.Reiniciar();
            _farm.Reiniciar();
        }
        else if (FarmAtivo(p))
        {
            _rotacao.Reiniciar();
            Proteger("farm", _farm.Tique);
        }
        else
        {
            _farm.Reiniciar();
            if (p.Rotacao.Ligada)
                Proteger("rotacao", () => _rotacao.Tique());
            else
                _rotacao.Reiniciar();
        }
        Proteger("prey", p.Prey ? _prey.Tique : _prey.Reiniciar);
    }

    private void AoRecusar(string origem)
    {
        if (origem == OrigensAutomacao.Passe)
            _passe.AoRecusar();
        else if (origem == OrigensAutomacao.Prey)
            _prey.AoRecusar();
    }

    private void CapturarCaidos(PreferenciasAutomacao p)
    {
        if (p.BolaSemParar)
            _caidos.Tique(todas: true);
        else if (p.AutoBallDex && _d.Jogador()?.Vip == false)
            _caidos.Tique();
    }

    public void AoEventosBatalha(IEnumerable<JsonNode?> eventos)
    {
        var lista = eventos.ToList();
        Proteger("caidos", () => _caidos.AoEventos(lista));
        var p = _d.Preferencias();
        if (!p.Ligada || !p.AutoBallDex)
            return;
        foreach (var ev in lista)
        {
            if (ev is not JsonObject o || Json.Texto(o["k"]) != "spawn")
                continue;
            var especie = Json.Coagir(o["speciesId"]);
            if (Json.Inteiro(especie) && especie > 0 && especie <= int.MaxValue)
                Proteger("auto-ball-dex", () => _autoBall.AoSpawn((int)especie));
        }
    }

    public void AoResultado(int id, bool enviado, MotivoRecusa? recusa) => Emissor.AoResultado(id, enviado, recusa);

    public ModeloAutomacao Modelo() => new(
        _d.Preferencias().Ligada,
        _d.Jogador()?.Vip ?? false,
        _viagem.Status,
        _viagem.Ultimo,
        Emissor.Historico(),
        _farm.Destino,
        _caca.Status,
        NaTorre(),
        _d.Preferencias().Modo,
        _d.PausaAte?.Invoke() is long ate && ate > _d.Agora() ? ate : null,
        null,
        _d.Passe?.Invoke(),
        StatusDoPrey(),
        _d.Jogador()?.Level);

    private StatusPrey? StatusDoPrey() => _d.Prey?.Invoke() is { } dia
        ? new StatusPrey(
            dia,
            dia.Cartelas.Select(c => c?.Pk is int pk ? _d.NomeEspecie?.Invoke(pk) ?? $"#{pk}" : null).ToList(),
            dia.Cartelas.Select((_, i) => _prey.Motivo(i)).ToList())
        : null;

    private void Proteger(string modulo, Action acao)
    {
        try
        {
            acao();
        }
        catch (Exception erro)
        {
            _d.Log.Error("Falha num módulo da automação", Ctx.De(("modulo", modulo)), erro);
        }
    }

    private sealed class Contexto(ServicoAutomacao s) : IContextoAutomacao
    {
        public ILogPainel Log => s._d.Log;

        public long Agora() => s._d.Agora();

        public Jogador? Jogador() => s._d.Jogador();

        public bool Enviar(Comando? comando, string origem) => s.Emissor.Enviar(comando, origem);

        public bool UltimoEnvioSimulado => s.Emissor.UltimaSituacao == SituacaoComando.Simulado;
    }
}
