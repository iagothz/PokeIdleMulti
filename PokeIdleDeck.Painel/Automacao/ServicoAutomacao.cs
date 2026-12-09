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
    int PrimeiroIdComando = 1);

public sealed record ModeloAutomacao(
    bool Ligada,
    bool Vip,
    StatusViagem? Viagem,
    ResultadoViagem? UltimaViagem,
    IReadOnlyList<RegistroComando> Comandos,
    DestinoFarm? Farm,
    StatusCaca? TopCatch,
    bool NaTorre = false);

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
    private bool _avisouTorre;

    public ServicoAutomacao(DependenciasAutomacao d)
    {
        _d = d;
        PreferenciasAutomacao P() => d.Preferencias();
        Emissor = new Emissor(d.Postar, () => P().Ligada, d.Agora, d.Log, d.PrimeiroIdComando);
        var ctx = new Contexto(this);
        _viagem = new Viagem(ctx);
        _autoBall = new AutoBallDex(ctx);
        _caidos = new CapturaCaidos(ctx, d.EspeciePorNome, () =>
            d.Jogador() is { } j ? CapturaCaidos.EscolherBola(j, P().BolaCaidos, id => d.Preco(KindCompra.Ball, id)) : null);
        _reposicao = new Reposicao(ctx, () => P().Reposicao.Regras, () => P().Reposicao.ReservaGold, d.Preco);
        _melhorAtivo = new MelhorAtivo(ctx, d.MelhorDaHunt);
        _rotacao = new Rotacao(ctx, new OpcoesRotacao(
            () => P().Rotacao.Criterio,
            d.CandidatasRotacao,
            slug => _viagem.Iniciar(slug),
            () => _viagem.Status is not null,
            () => P().Rotacao.ReavaliarMin * 60_000L,
            () => P().Rotacao.MargemPct / 100));
        _farm = new FarmItem(ctx, new OpcoesFarmItem(
            () => P().Farm.Item,
            item => d.DestinoFarm?.Invoke(item),
            () => P().Rotacao.ReavaliarMin * 60_000L,
            slug => _viagem.Iniciar(slug),
            () => _viagem.Status is not null));
        _caca = new CacaTopCatch(ctx, new OpcoesCaca(
            () => d.SemanaTopCatch?.Invoke(),
            pulados => d.AlvosTopCatch?.Invoke(pulados),
            () => P().TopCatch.LimiteMin * 60_000L,
            slug => _viagem.Iniciar(slug),
            () => _viagem.Status is not null,
            () => _viagem.Ultimo));
    }

    public Emissor Emissor { get; }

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
        if (!p.Ligada || !p.Viagem || NaTorre() || _d.Jogador() is null)
            return false;
        _viagem.Iniciar(slug);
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
    }

    public void Tique()
    {
        var p = _d.Preferencias();
        if (!p.Ligada || _d.Jogador() is null)
        {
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
            return;
        }
        _avisouTorre = false;
        Proteger("viagem", _viagem.Tique);
        Proteger("caidos", () => CapturarCaidos(p));
        if (p.Reposicao.Ligada)
            Proteger("reposicao", () => _reposicao.Tique());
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

    public void AoResultado(int id, bool enviado, string? motivo) => Emissor.AoResultado(id, enviado, motivo);

    public ModeloAutomacao Modelo() => new(
        _d.Preferencias().Ligada,
        _d.Jogador()?.Vip ?? false,
        _viagem.Status,
        _viagem.Ultimo,
        Emissor.Historico(),
        _farm.Destino,
        _caca.Status,
        NaTorre());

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
