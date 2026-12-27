namespace PokeIdleDeck.Painel.Dominio.Sessao;

public sealed record IdentidadeTrecho(string? PokemonId = null, double? Level = null, Talvez<string?> TipoSazonal = default)
{
    public static readonly IdentidadeTrecho Vazia = new();

    public IdentidadeTrecho SobrepostaPor(IdentidadeTrecho por) => new(
        por.PokemonId ?? PokemonId,
        por.Level ?? Level,
        por.TipoSazonal.Definido ? por.TipoSazonal : TipoSazonal);
}

internal sealed record Acumulados(long MsAtivo, int Abates, int GolpesDados, double DanoCausado, double XpPokemon, double Gold, int Desmaios, Fases Fases)
{
    public static Acumulados De(Sessao s) => new(s.MsAtivo, s.Abates, s.GolpesDados, s.DanoCausado, s.XpPokemon, s.Gold, s.Desmaios, s.Fases);
}

internal sealed class TrechoAberto(long inicio, Sessao atual, IdentidadeTrecho identidade)
{
    public const int MaxRegistrosDetalhe = 50_000;

    private readonly Acumulados _base = Acumulados.De(atual);

    public long Inicio { get; } = inicio;

    public IdentidadeTrecho Identidade { get; private set; } = identidade;

    public void Identificar(IdentidadeTrecho parcial) => Identidade = parcial.SobrepostaPor(Identidade);

    public bool Muda(IdentidadeTrecho outra) =>
        (Identidade.PokemonId is not null && outra.PokemonId != Identidade.PokemonId)
        || (Identidade.Level is double l && outra.Level is double o && o != l);

    public Trecho Fechar(long fim, Sessao s)
    {
        var a = Acumulados.De(s);
        return new Trecho(
            Inicio,
            Math.Max(Inicio, fim),
            Identidade.PokemonId,
            Identidade.Level,
            Identidade.TipoSazonal,
            a.MsAtivo - _base.MsAtivo,
            a.Abates - _base.Abates,
            a.GolpesDados - _base.GolpesDados,
            a.DanoCausado - _base.DanoCausado,
            a.XpPokemon - _base.XpPokemon,
            a.Gold - _base.Gold,
            a.Desmaios - _base.Desmaios,
            a.Fases.Menos(_base.Fases));
    }

    public static void AnexarLimitado<T>(List<T> lista, T item)
    {
        if (lista.Count < MaxRegistrosDetalhe)
            lista.Add(item);
    }
}

internal sealed class ContadorAbate
{
    private int _golpes;
    private double _dano;
    private long? _primeiroGolpeEm;

    public void Golpe(double dano, long em)
    {
        _golpes++;
        _dano += dano;
        _primeiroGolpeEm ??= em;
    }

    public AbateRegistrado Abate(long em, double xp, double ouro, double? level)
    {
        var r = new AbateRegistrado(em, level, _golpes, _dano, _primeiroGolpeEm is long p ? Math.Max(0, em - p) : 0, xp, ouro);
        Reiniciar();
        return r;
    }

    public void Reiniciar()
    {
        _golpes = 0;
        _dano = 0;
        _primeiroGolpeEm = null;
    }
}
