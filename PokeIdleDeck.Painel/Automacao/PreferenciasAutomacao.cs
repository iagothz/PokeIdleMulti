using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using PokeIdleDeck.Painel.Dominio;

namespace PokeIdleDeck.Painel.Automacao;

public enum CriterioRotacao
{
    Lucro,
    Xp,
    Nivel,
}

public sealed record PreferenciasRotacao(bool Ligada, CriterioRotacao Criterio, int ReavaliarMin, double MargemPct);

public sealed record PreferenciasFarm(bool Ligado, string? Item, string? Nome);

public sealed record PreferenciasTopCatch(bool Ligado, int LimiteMin);

public enum ModoAutomacao
{
    Manual,
    Recomendar,
    Automatico,
}

public sealed record PreferenciasAutomacao(
    ModoAutomacao Modo,
    bool Viagem,
    bool MelhorAtivo,
    PreferenciasRotacao Rotacao,
    int? OutlandTier,
    PreferenciasFarm Farm,
    PreferenciasTopCatch TopCatch,
    bool AutomaticoConfirmado,
    bool Passe = false,
    bool Prey = false)
{
    public const string ChaveMeta = "preferenciasAutomacao";
    public const int ReavaliarMinPadrao = 15;
    public const double MargemPctPadrao = 5;
    public const int LimiteTopCatchMinPadrao = 20;
    public const int TierOutlandMin = 101;
    public const int TierOutlandMax = 200;

    public bool Ligada => Modo != ModoAutomacao.Manual;

    private static readonly Regex FormatoItem = new(@"^(\d{1,10}|nome:.{1,80})$", RegexOptions.Compiled | RegexOptions.Singleline);

    public Analise.Criterio CriterioRecomendacao => Rotacao.Criterio == CriterioRotacao.Lucro ? Analise.Criterio.Lucro : Analise.Criterio.Xp;

    public double MargemRecomendacao => Rotacao.MargemPct / 100;

    public static PreferenciasAutomacao Padrao { get; } = new(
        ModoAutomacao.Manual, true, false,
        new PreferenciasRotacao(false, CriterioRotacao.Lucro, ReavaliarMinPadrao, MargemPctPadrao),
        null,
        new PreferenciasFarm(false, null, null),
        new PreferenciasTopCatch(false, LimiteTopCatchMinPadrao),
        false);

    public static PreferenciasAutomacao Ler(JsonNode? bruto)
    {
        var o = bruto as JsonObject;
        var p = Padrao;
        return new PreferenciasAutomacao(
            LerModo(o),
            Bool(o, "viagem", p.Viagem),
            Bool(o, "melhorAtivo", p.MelhorAtivo),
            LerRotacao(Json.Campo(o, "rotacao")),
            LerTier(Json.Campo(o, "outlandTier")),
            LerFarm(Json.Campo(o, "farm")),
            LerTopCatch(Json.Campo(o, "topCatch")),
            Bool(o, "automaticoConfirmado", false),
            Bool(o, "passe", false),
            Bool(o, "prey", false));
    }

    public JsonObject ParaJson() => new()
    {
        ["modo"] = NomeModo(Modo),
        ["ligada"] = Ligada,
        ["viagem"] = Viagem,
        ["melhorAtivo"] = MelhorAtivo,
        ["rotacao"] = new JsonObject
        {
            ["ligada"] = Rotacao.Ligada,
            ["criterio"] = NomeCriterio(Rotacao.Criterio),
            ["reavaliarMin"] = Rotacao.ReavaliarMin,
            ["margemPct"] = Rotacao.MargemPct,
        },
        ["outlandTier"] = OutlandTier is int t ? JsonValue.Create(t) : JsonValue.Create("maximo"),
        ["farm"] = new JsonObject { ["ligado"] = Farm.Ligado, ["item"] = Farm.Item, ["nome"] = Farm.Nome },
        ["topCatch"] = new JsonObject { ["ligado"] = TopCatch.Ligado, ["limiteMin"] = TopCatch.LimiteMin },
        ["automaticoConfirmado"] = AutomaticoConfirmado,
        ["passe"] = Passe,
        ["prey"] = Prey,
    };

    public static string NomeModo(ModoAutomacao m) => m switch
    {
        ModoAutomacao.Recomendar => "recomendar",
        ModoAutomacao.Automatico => "automatico",
        _ => "manual",
    };

    private static ModoAutomacao LerModo(JsonObject? o) => Json.Texto(Json.Campo(o, "modo")) switch
    {
        "manual" => ModoAutomacao.Manual,
        "recomendar" => ModoAutomacao.Recomendar,
        "automatico" => ModoAutomacao.Automatico,
        _ => Bool(o, "ligada", false) ? ModoAutomacao.Recomendar : ModoAutomacao.Manual,
    };

    public static string NomeCriterio(CriterioRotacao c) => c switch
    {
        CriterioRotacao.Xp => "xp",
        CriterioRotacao.Nivel => "nivel",
        _ => "lucro",
    };

    private static bool Bool(JsonObject? o, string chave, bool padrao) => Json.Booleano(Json.Campo(o, chave)) ?? padrao;

    private static double? Num(JsonNode? no, double min, double max) =>
        Json.NumeroFinito(no) is double d && d >= min && d <= max ? d : null;

    private static long? Int(JsonNode? no, double min, double max) =>
        Num(no, min, max) is double d && Json.Inteiro(d) ? (long)d : null;

    private static int? LerTier(JsonNode? no) => Int(no, TierOutlandMin, TierOutlandMax) is long t ? (int)t : null;

    private static PreferenciasRotacao LerRotacao(JsonNode? no)
    {
        if (no is not JsonObject o)
            return Padrao.Rotacao;
        var criterio = Json.Texto(Json.Campo(o, "criterio")) switch
        {
            "xp" => CriterioRotacao.Xp,
            "nivel" => CriterioRotacao.Nivel,
            _ => CriterioRotacao.Lucro,
        };
        return new PreferenciasRotacao(
            Bool(o, "ligada", false),
            criterio,
            Int(Json.Campo(o, "reavaliarMin"), 0, 1440) is long r ? (int)r : ReavaliarMinPadrao,
            Num(Json.Campo(o, "margemPct"), 0, 50) ?? MargemPctPadrao);
    }

    private static PreferenciasFarm LerFarm(JsonNode? no)
    {
        if (no is not JsonObject o)
            return Padrao.Farm;
        var item = Json.Texto(Json.Campo(o, "item")) is string i && FormatoItem.IsMatch(i) ? i : null;
        var nome = Json.Texto(Json.Campo(o, "nome")) is string n && n.Length <= 80 ? n : null;
        return new PreferenciasFarm(Bool(o, "ligado", false), item, nome);
    }

    private static PreferenciasTopCatch LerTopCatch(JsonNode? no)
    {
        if (no is not JsonObject o)
            return Padrao.TopCatch;
        return new PreferenciasTopCatch(
            Bool(o, "ligado", false),
            Int(Json.Campo(o, "limiteMin"), 0, 240) is long l ? (int)l : LimiteTopCatchMinPadrao);
    }

    public static PreferenciasAutomacao LerTexto(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
            return Padrao;
        try
        {
            return Ler(Json.ParseUltimaChaveVence(json));
        }
        catch (JsonException)
        {
            return Padrao;
        }
    }
}
