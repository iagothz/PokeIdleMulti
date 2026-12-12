using PokeIdleDeck.Painel.Protocolo;
using PokeIdleDeck.Painel.Registro;

namespace PokeIdleDeck.Painel.Automacao;

public enum FimViagem
{
    Chegou,
    TempoEsgotado,
    Cancelada,
    TrocaManual,
    Simulada,
}

public sealed record StatusViagem(string Alvo, long Desde, int Tentativas, string Dono = OrigensAutomacao.Viagem);

public sealed record ResultadoViagem(string Alvo, FimViagem Fim, long Em, int Tentativas);

public sealed class Viagem
{
    public const long IntervaloViagemMs = 1_000;
    public const long LimiteViagemMs = 60_000;

    private readonly IContextoAutomacao _ctx;
    private readonly long _intervaloMs;
    private readonly long _limiteMs;
    private Andamento? _andamento;

    public Viagem(IContextoAutomacao ctx, long intervaloMs = IntervaloViagemMs, long limiteMs = LimiteViagemMs)
    {
        _ctx = ctx;
        _intervaloMs = intervaloMs;
        _limiteMs = limiteMs;
    }

    public StatusViagem? Status => _andamento is { } a ? new StatusViagem(a.Alvo, a.Desde, a.Tentativas, a.Dono) : null;

    public ResultadoViagem? Ultimo { get; private set; }

    public void Iniciar(string alvo, string dono = OrigensAutomacao.Viagem)
    {
        var j = _ctx.Jogador();
        if (_andamento is { } atual)
            Terminar(atual, FimViagem.Cancelada);
        _andamento = new Andamento(alvo, _ctx.Agora(), j?.HuntSlug, dono);
        _ctx.Log.Info("Viagem iniciada", Ctx.De(("alvo", alvo), ("dono", dono)));
        Tique();
    }

    public void Cancelar()
    {
        if (_andamento is { } a)
            Terminar(a, FimViagem.Cancelada);
    }

    public void Tique()
    {
        if (_andamento is not { } a)
            return;
        var agora = _ctx.Agora();
        var j = _ctx.Jogador();
        var slug = j?.HuntSlug;
        if (j is not null && slug == a.Alvo && !j.NoCentro)
        {
            Terminar(a, FimViagem.Chegou);
            return;
        }
        if (slug != a.SlugVisto && slug is not null && slug != a.Alvo)
        {
            Terminar(a, FimViagem.TrocaManual);
            return;
        }
        a.SlugVisto = slug;
        if (agora - a.Desde >= _limiteMs)
        {
            Terminar(a, a.Simulada ? FimViagem.Simulada : FimViagem.TempoEsgotado);
            return;
        }
        if (a.Simulada || (a.UltimaTentativa is long u && agora - u < _intervaloMs))
            return;
        a.UltimaTentativa = agora;
        if (_ctx.Enviar(Comando.HuntSelect(a.Alvo), a.Dono))
        {
            a.Tentativas++;
            a.Simulada = _ctx.UltimoEnvioSimulado;
        }
    }

    private void Terminar(Andamento a, FimViagem fim)
    {
        _andamento = null;
        Ultimo = new ResultadoViagem(a.Alvo, fim, _ctx.Agora(), a.Tentativas);
        var contexto = Ctx.De(("alvo", a.Alvo), ("fim", fim.ToString()), ("tentativas", a.Tentativas));
        if (fim is FimViagem.Chegou or FimViagem.Cancelada or FimViagem.Simulada)
            _ctx.Log.Info("Viagem encerrada", contexto);
        else
            _ctx.Log.Warn("Viagem interrompida", contexto);
    }

    private sealed class Andamento(string alvo, long desde, string? slugVisto, string dono)
    {
        public string Dono { get; } = dono;

        public string Alvo { get; } = alvo;

        public long Desde { get; } = desde;

        public int Tentativas { get; set; }

        public long? UltimaTentativa { get; set; }

        public bool Simulada { get; set; }

        public string? SlugVisto { get; set; } = slugVisto;
    }
}
