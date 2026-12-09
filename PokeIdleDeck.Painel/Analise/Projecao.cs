using PokeIdleDeck.Painel.Dominio;
using PokeIdleDeck.Painel.Dominio.Sessao;

namespace PokeIdleDeck.Painel.Analise;

public sealed record ProjecaoSessao(double AbatesHMedido, double AbatesHAgora, double Razao, double? NivelEpoca, double? NivelAgora, string? TipoSazonal, bool Reconstruida);

public sealed record ProjecaoHunt(double AbatesH, int Sessoes, long MsAtivo, double MsEfetivo, int Reconstruidas);

public sealed record AmostraProjecao(long MsAtivo, double Fim, ProjecaoSessao Projecao);

public sealed record PokemonDaEpoca(PokemonJogador Pokemon, bool Reconstruida);

public static class Projecao
{
    private const double MsHora = 3_600_000;
    public const double MeiaVidaSessaoMs = 6 * MsHora;

    public static Dictionary<string, double>? DeStats(Stats? s)
    {
        if (s is null)
            return null;
        var d = new Dictionary<string, double>();
        foreach (var k in Combate.Chaves)
            if (Combate.Stat(s, k) is double v)
                d[k] = v;
        return d;
    }

    private static Stats? ParaStats(Dictionary<string, double>? d) => d is null
        ? null
        : new Stats(Valor(d, "hp"), Valor(d, "atk"), Valor(d, "def"), Valor(d, "spAtk"), Valor(d, "spDef"), Valor(d, "speed"));

    private static double? Valor(Dictionary<string, double> d, string k) => d.TryGetValue(k, out var v) ? v : null;

    public static FichaCombate FichaDe(PokemonJogador pk) => new()
    {
        Id = pk.Id.Texto,
        SpeciesId = pk.SpeciesId,
        Level = pk.Level,
        Ivs = DeStats(pk.Ivs),
        Quality = pk.Quality,
        Potencia = pk.Potencia,
        Shiny = pk.Shiny,
        Refino = DeStats(pk.Refino),
        Stats = DeStats(pk.Stats),
        MaxHp = pk.MaxHp,
        TmElemental = pk.TmElemental,
        TmFisico = pk.TmFisico,
        TmAoe = pk.TmAoe,
    };

    public static PokemonJogador SoId(string id) =>
        new(new IdJogo(id, false), null, null, null, null, null, null, null, null, null, null, null, null, null, null, null, null, null, null, null, null);

    private static PokemonJogador DaFicha(FichaCombate f) => new(
        new IdJogo(f.Id, false),
        f.SpeciesId is double e ? (int)e : null,
        f.Level, null, null, null, f.Shiny, null, null, null,
        ParaStats(f.Ivs), f.Quality, f.Potencia, ParaStats(f.Refino), ParaStats(f.Stats), f.MaxHp,
        f.TmElemental, f.TmFisico, null, null, f.TmAoe);

    private static double? NivelMedio(double? inicial, double? final)
    {
        if (inicial is not double i)
            return final;
        return final is double f ? Js.Round((i + f) / 2) : i;
    }

    private static PokemonJogador NoNivel(PokemonJogador pk, double? nivel) =>
        nivel is not double n || pk.Level == n ? pk : pk with { Level = n, Stats = null, MaxHp = null };

    public static PokemonDaEpoca? PokemonNaEpoca(Sessao s, PokemonJogador? atual)
    {
        if (s.Pokemon is not { } registro)
            return null;
        var nivel = NivelMedio(registro.Level, registro.LevelFinal);
        if (s.Ficha is { } ficha && ficha.Id == registro.Id)
            return new PokemonDaEpoca(NoNivel(DaFicha(ficha), nivel), false);
        if (atual is null)
            return null;
        var b = registro.SpeciesId is double e ? atual with { SpeciesId = (int)e } : atual;
        return new PokemonDaEpoca(NoNivel(b, nivel), true);
    }

    public static ProjecaoSessao? ProjetarSessao(Sessao s, double abatesHSimEpoca, double abatesHSimAgora, double? nivelEpoca, double? nivelAgora, bool reconstruida)
    {
        if (s.MsAtivo <= 0 || s.Abates <= 0 || !(abatesHSimEpoca > 0) || !(abatesHSimAgora > 0))
            return null;
        var medido = (double)s.Abates / s.MsAtivo * MsHora;
        var razao = abatesHSimAgora / abatesHSimEpoca;
        return new ProjecaoSessao(medido, medido * razao, razao, nivelEpoca, nivelAgora, s.Sazonal?.Tipo, reconstruida);
    }

    public static double PesoPorIdade(double fim, double agora) => Math.Pow(0.5, Math.Max(0, agora - fim) / MeiaVidaSessaoMs);

    public static ProjecaoHunt? AgregarProjecoes(IReadOnlyList<AmostraProjecao> amostras, double agora)
    {
        var validas = amostras.Where(a => a.MsAtivo > 0).ToList();
        var ms = validas.Sum(a => a.MsAtivo);
        if (ms <= 0)
            return null;
        var pesos = validas.Select(a => a.MsAtivo * PesoPorIdade(a.Fim, agora)).ToList();
        var msEfetivo = pesos.Sum();
        var usados = msEfetivo > 0 ? pesos : validas.Select(a => (double)a.MsAtivo).ToList();
        var total = msEfetivo > 0 ? msEfetivo : ms;
        var soma = validas.Select((a, i) => a.Projecao.AbatesHAgora * usados[i]).Sum();
        return new ProjecaoHunt(soma / total, validas.Count, ms, msEfetivo, validas.Count(a => a.Projecao.Reconstruida));
    }
}
