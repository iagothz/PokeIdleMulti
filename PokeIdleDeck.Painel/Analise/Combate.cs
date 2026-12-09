using PokeIdleDeck.Painel.Dominio;

namespace PokeIdleDeck.Painel.Analise;

public sealed record Ivs(Stats? PorStat, double Unico)
{
    public static Ivs De(double valor) => new(null, valor);

    public static Ivs De(Stats porStat) => new(porStat, 0);

    public double? Valor(string chave) => PorStat is null ? Unico : Combate.Stat(PorStat, chave);
}

public sealed record EntradaDano(double Nivel, double Poder, double Atk, double Def, bool Stab, double Ef);

public static class Combate
{
    public const double IvMedio = 16.5;
    private const double MultShiny = 3;
    private const double Stab = 1.5;
    private const double AleatorioMedio = (0.85 + 1) / 2;
    private const double MultHpCombate = 12;
    private const double HpCombateMinimo = 24;
    private static readonly double[] BonusPotencia = [0, 0.05, 0.1, 0.25, 1];

    private static readonly (double Min, double Max, double Chance)[] BandasQualidade =
    [
        (0.8, 0.9, 5),
        (0.9, 1.0, 5),
        (1.0, 1.1, 34.03846),
        (1.1, 1.2, 20),
        (1.2, 1.3, 10),
        (1.3, 1.4, 10),
        (1.4, 1.5, 10),
        (1.5, 1.6, 5),
        (1.7, 1.8, 0.67308),
        (1.8, 1.8, 0.28846),
    ];

    public static readonly double QualidadeMediaSelvagem =
        BandasQualidade.Sum(b => (b.Min + b.Max) / 2 * b.Chance) / BandasQualidade.Sum(b => b.Chance);

    public static readonly IReadOnlyList<string> Chaves = ["hp", "atk", "def", "spAtk", "spDef", "speed"];

    public static double? Stat(Stats s, string chave) => chave switch
    {
        "hp" => s.Hp,
        "atk" => s.Atk,
        "def" => s.Def,
        "spAtk" => s.SpAtk,
        "spDef" => s.SpDef,
        _ => s.Speed,
    };

    public static double Stat(Bases b, string chave) => chave switch
    {
        "hp" => b.Hp,
        "atk" => b.Atk,
        "def" => b.Def,
        "spAtk" => b.SpAtk,
        "spDef" => b.SpDef,
        _ => b.Speed,
    };

    private static double ExpoQualidade(string chave) => chave is "hp" or "speed" ? 0.95 : 0.8;

    public static double MultDeNascenca(double? potencia, bool? shiny)
    {
        var bruta = potencia is double d && !double.IsNaN(d) && d != 0 ? d : 1;
        var p = (int)Math.Min(5, Math.Max(1, Math.Floor(bruta)));
        return (1 + BonusPotencia[p - 1]) * (shiny == true ? MultShiny : 1);
    }

    public static Bases StatsNoNivel(Bases bases, Ivs ivs, double nivel, double qualidade, double mult)
    {
        var n = Math.Max(1, Math.Floor(double.IsNaN(nivel) || nivel == 0 ? 1 : nivel));
        var q = double.IsNaN(qualidade) || qualidade == 0 ? 1 : qualidade;
        double Um(string k) => Js.Round((Stat(bases, k) + 2 * (ivs.Valor(k) ?? 1)) * (n / 100) * Math.Pow(q, ExpoQualidade(k)) * mult);
        return new Bases(Um("hp"), Um("atk"), Um("def"), Um("spAtk"), Um("spDef"), Um("speed"));
    }

    public static double HpDeCombate(double hp) => Math.Max(HpCombateMinimo, Js.Round(hp * MultHpCombate));

    public static double EfetividadeNaHunt(double v, double ampliacao)
    {
        if (v == 0 || v == 1)
            return v;
        return v > 1 ? 1 + (v - 1) * ampliacao : v / ampliacao;
    }

    public static double DanoMedio(EntradaDano e)
    {
        var def = Math.Max(1, e.Def);
        var basico = ((2 * e.Nivel / 5 + 2) * e.Poder * (e.Atk / def)) / 50 + 2;
        return basico * (e.Stab ? Stab : 1) * e.Ef * AleatorioMedio;
    }
}
