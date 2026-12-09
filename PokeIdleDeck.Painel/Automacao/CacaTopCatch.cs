using PokeIdleDeck.Painel.Analise;
using PokeIdleDeck.Painel.Registro;

namespace PokeIdleDeck.Painel.Automacao;

public enum FaseCaca
{
    AguardandoLista,
    Indo,
    Cacando,
    Concluido,
    SemVip,
}

public sealed record StatusCaca(FaseCaca Fase, AlvoTopCatch? Alvo, long? Desde, int Restantes, IReadOnlyList<string> Pulados);

public sealed record OpcoesCaca(
    Func<string?> Semana,
    Func<IReadOnlySet<string>, IReadOnlyList<AlvoTopCatch>?> Alvos,
    Func<long> LimiteMs,
    Action<string> Viajar,
    Func<bool> Ocupada,
    Func<ResultadoViagem?> UltimaViagem);

public sealed class CacaTopCatch
{
    public const long EsperaReenvioBolaMs = 5_000;
    public const int FalhasParaPular = 2;

    private readonly IContextoAutomacao _ctx;
    private readonly OpcoesCaca _o;
    private readonly HashSet<string> _pulados = new();
    private readonly List<string> _ordemPulados = new();
    private string? _semanaVista;
    private string? _alvoSlug;
    private long? _desde;
    private int _falhas;
    private ResultadoViagem? _viagemVista;
    private long _bolaEnviadaEm = long.MinValue / 2;
    private bool _bolaSimulada;

    public CacaTopCatch(IContextoAutomacao ctx, OpcoesCaca o)
    {
        _ctx = ctx;
        _o = o;
    }

    public StatusCaca? Status { get; private set; }

    public bool Ativa() => Status?.Fase is FaseCaca.AguardandoLista or FaseCaca.Indo or FaseCaca.Cacando;

    public void Reiniciar()
    {
        _pulados.Clear();
        _ordemPulados.Clear();
        _semanaVista = null;
        _alvoSlug = null;
        _desde = null;
        _falhas = 0;
        _bolaSimulada = false;
        Status = null;
    }

    public void Pular(string slug)
    {
        if (_pulados.Add(slug))
            _ordemPulados.Add(slug);
        if (_alvoSlug == slug)
            TrocarAlvo(null);
    }

    public void Tique()
    {
        var j = _ctx.Jogador();
        if (j is null)
            return;
        var semana = _o.Semana();
        if (semana != _semanaVista)
        {
            if (_semanaVista is not null)
                Reiniciar();
            _semanaVista = semana;
        }
        if (!j.Vip)
        {
            Definir(FaseCaca.SemVip, null);
            return;
        }
        if (_alvoSlug is not null)
            ContarFalhaDeViagem(_alvoSlug);
        var alvos = _o.Alvos(_pulados);
        if (alvos is null)
        {
            Definir(FaseCaca.AguardandoLista, null);
            return;
        }
        if (alvos.Count == 0)
        {
            if (Status?.Fase != FaseCaca.Concluido)
                _ctx.Log.Info("Top Catch: nenhuma espécie nova ao alcance", Ctx.De(("pulados", _pulados.Count)));
            TrocarAlvo(null);
            Definir(FaseCaca.Concluido, null);
            return;
        }
        var alvo = alvos[0];
        if (alvo.Slug != _alvoSlug)
            TrocarAlvo(alvo.Slug);
        var agora = _ctx.Agora();
        if (j.HuntSlug == alvo.Slug && !j.NoCentro)
        {
            _desde ??= agora;
            GarantirBola();
            var limite = _o.LimiteMs();
            if (limite > 0 && agora - _desde >= limite)
            {
                _ctx.Log.Warn("Top Catch: tempo esgotado sem captura, pulando a hunt", Ctx.De(("slug", alvo.Slug), ("faltam", string.Join(",", alvo.Faltam))));
                Pular(alvo.Slug);
                return;
            }
            Definir(FaseCaca.Cacando, alvo, alvos.Count);
            return;
        }
        Definir(FaseCaca.Indo, alvo, alvos.Count);
        if (_o.Ocupada())
            return;
        _ctx.Log.Info("Top Catch: indo para a próxima espécie", Ctx.De(("origem", j.HuntSlug), ("destino", alvo.Slug), ("faltam", string.Join(",", alvo.Faltam))));
        _o.Viajar(alvo.Slug);
    }

    private void TrocarAlvo(string? slug)
    {
        _alvoSlug = slug;
        _desde = null;
        _falhas = 0;
    }

    private void ContarFalhaDeViagem(string slug)
    {
        var v = _o.UltimaViagem();
        if (v is null || ReferenceEquals(v, _viagemVista))
            return;
        _viagemVista = v;
        if (v.Alvo != slug || v.Fim != FimViagem.TempoEsgotado)
            return;
        _falhas++;
        if (_falhas < FalhasParaPular)
            return;
        _ctx.Log.Warn("Top Catch: não consegui chegar na hunt, pulando", Ctx.De(("slug", slug)));
        Pular(slug);
    }

    private void GarantirBola()
    {
        var j = _ctx.Jogador();
        if (j is null)
            return;
        var a = j.Automacao;
        if (_bolaSimulada || a.AutoBallSemParar || (a.AutoBall && !a.AutoBallAteCapturar))
            return;
        var agora = _ctx.Agora();
        if (agora - _bolaEnviadaEm < EsperaReenvioBolaMs)
            return;
        var ballIds = a.BallIds.Count > 0 ? a.BallIds : AutoBallDex.BolasComEstoque(j);
        if (ballIds.Count == 0)
            return;
        if (!_ctx.Enviar(AutoBallDex.PacoteAutoSet(a with { AutoBallSemParar = true, AutoBallAteCapturar = false, BallIds = ballIds }), "top-catch"))
            return;
        _bolaEnviadaEm = agora;
        _bolaSimulada = _ctx.UltimoEnvioSimulado;
        _ctx.Log.Info("Top Catch: lançar sem parar ligado para capturar");
    }

    private void Definir(FaseCaca fase, AlvoTopCatch? alvo, int restantes = 0) =>
        Status = new StatusCaca(fase, alvo, alvo is null ? null : _desde, restantes, _ordemPulados.ToList());
}
