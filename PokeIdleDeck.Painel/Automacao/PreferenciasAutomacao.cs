using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using PokeIdleDeck.Painel.Dominio;

namespace PokeIdleDeck.Painel.Automacao;

public enum KindCompra
{
    Ball,
    Item,
}

public enum CriterioRotacao
{
    Lucro,
    Xp,
    Nivel,
}

public sealed record RegraReposicao(KindCompra Kind, long Id, long Minimo, long Alvo);

public sealed record PreferenciasReposicao(bool Ligada, double ReservaGold, IReadOnlyList<RegraReposicao> Regras);

public sealed record PreferenciasRotacao(bool Ligada, CriterioRotacao Criterio, int ReavaliarMin, double MargemPct);

public sealed record PreferenciasFarm(bool Ligado, string? Item, string? Nome);

public sealed record PreferenciasTopCatch(bool Ligado, int LimiteMin);

public enum ModoAutomacao
{
    Manual,
    Recomendar,
    Automatico,
}

public sealed record PreferenciasCura(bool Ligada, int HpLimiarPct, bool Revive);

public sealed record PreferenciasAutomacao(
    ModoAutomacao Modo,
    bool Viagem,
    bool AutoBallDex,
    bool BolaSemParar,
    long? BolaCaidos,
    bool MelhorAtivo,
    PreferenciasReposicao Reposicao,
    PreferenciasRotacao Rotacao,
    int? OutlandTier,
    PreferenciasFarm Farm,
    PreferenciasTopCatch TopCatch,
    PreferenciasCura Cura,
    bool AutomaticoConfirmado,
    bool Passe = false,
    bool Prey = false)
{
    public const string ChaveMeta = "preferenciasAutomacao";
    public const long MinimoPadrao = 200;
    public const long AlvoPadrao = 1000;
    public const int MaximoRegras = 40;
    public const long MaximoQuantidadeRegra = 1_000_000;
    public const int ReavaliarMinPadrao = 15;
    public const double MargemPctPadrao = 5;
    public const int LimiteTopCatchMinPadrao = 20;
    public const int TierOutlandMin = 101;
    public const int TierOutlandMax = 200;
    public const int HpLimiarMinimoPct = 5;
    public const int HpLimiarMaximoPct = 95;
    public const int HpLimiarPadraoPct = 50;

    public bool Ligada => Modo != ModoAutomacao.Manual;

    private static readonly Regex FormatoItem = new(@"^(\d{1,10}|nome:.{1,80})$", RegexOptions.Compiled | RegexOptions.Singleline);

    public Analise.Criterio CriterioRecomendacao => Rotacao.Criterio == CriterioRotacao.Lucro ? Analise.Criterio.Lucro : Analise.Criterio.Xp;

    public double MargemRecomendacao => Rotacao.MargemPct / 100;

    public static PreferenciasAutomacao Padrao { get; } = new(
        ModoAutomacao.Manual, true, false, false, null, false,
        new PreferenciasReposicao(false, 0, Array.Empty<RegraReposicao>()),
        new PreferenciasRotacao(false, CriterioRotacao.Lucro, ReavaliarMinPadrao, MargemPctPadrao),
        null,
        new PreferenciasFarm(false, null, null),
        new PreferenciasTopCatch(false, LimiteTopCatchMinPadrao),
        new PreferenciasCura(false, HpLimiarPadraoPct, true),
        false);

    public static RegraReposicao RegraPadrao(KindCompra kind, long id) => new(kind, id, MinimoPadrao, AlvoPadrao);

    public static PreferenciasAutomacao Ler(JsonNode? bruto)
    {
        var o = bruto as JsonObject;
        var p = Padrao;
        return new PreferenciasAutomacao(
            LerModo(o),
            Bool(o, "viagem", p.Viagem),
            Bool(o, "autoBallDex", p.AutoBallDex),
            Bool(o, "bolaSemParar", p.BolaSemParar),
            LerBolaCaidos(Json.Campo(o, "bolaCaidos")),
            Bool(o, "melhorAtivo", p.MelhorAtivo),
            LerReposicao(Json.Campo(o, "reposicao")),
            LerRotacao(Json.Campo(o, "rotacao")),
            LerTier(Json.Campo(o, "outlandTier")),
            LerFarm(Json.Campo(o, "farm")),
            LerTopCatch(Json.Campo(o, "topCatch")),
            LerCura(Json.Campo(o, "cura")),
            Bool(o, "automaticoConfirmado", false),
            Bool(o, "passe", false),
            Bool(o, "prey", false));
    }

    public JsonObject ParaJson() => new()
    {
        ["modo"] = NomeModo(Modo),
        ["ligada"] = Ligada,
        ["viagem"] = Viagem,
        ["autoBallDex"] = AutoBallDex,
        ["bolaSemParar"] = BolaSemParar,
        ["bolaCaidos"] = BolaCaidos is long b ? JsonValue.Create(b) : null,
        ["melhorAtivo"] = MelhorAtivo,
        ["reposicao"] = new JsonObject
        {
            ["ligada"] = Reposicao.Ligada,
            ["reservaGold"] = Reposicao.ReservaGold,
            ["regras"] = new JsonArray(Reposicao.Regras.Select(r => (JsonNode?)new JsonObject
            {
                ["kind"] = r.Kind == KindCompra.Ball ? "ball" : "item",
                ["id"] = r.Id,
                ["minimo"] = r.Minimo,
                ["alvo"] = r.Alvo,
            }).ToArray()),
        },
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
        ["cura"] = new JsonObject { ["ligada"] = Cura.Ligada, ["hpLimiarPct"] = Cura.HpLimiarPct, ["revive"] = Cura.Revive },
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

    private static PreferenciasCura LerCura(JsonNode? no)
    {
        if (no is not JsonObject o)
            return Padrao.Cura;
        var limiar = Num(Json.Campo(o, "hpLimiarPct"), double.MinValue, double.MaxValue) is double d
            ? (int)Math.Clamp(Math.Round(d), HpLimiarMinimoPct, HpLimiarMaximoPct)
            : HpLimiarPadraoPct;
        return new PreferenciasCura(Bool(o, "ligada", false), limiar, Bool(o, "revive", true));
    }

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

    private static long? LerBolaCaidos(JsonNode? no) => Int(no, 1, 1_000_000_000);

    private static int? LerTier(JsonNode? no) => Int(no, TierOutlandMin, TierOutlandMax) is long t ? (int)t : null;

    private static PreferenciasReposicao LerReposicao(JsonNode? no)
    {
        if (no is not JsonObject o)
            return Padrao.Reposicao;
        var regras = Json.Campo(o, "regras") is JsonArray a
            ? a.Select(LerRegra).OfType<RegraReposicao>().Take(MaximoRegras).ToList()
            : new List<RegraReposicao>();
        return new PreferenciasReposicao(Bool(o, "ligada", false), Num(Json.Campo(o, "reservaGold"), 0, 1e15) ?? 0, regras);
    }

    private static RegraReposicao? LerRegra(JsonNode? no)
    {
        if (no is not JsonObject o)
            return null;
        KindCompra? kind = Json.Texto(Json.Campo(o, "kind")) switch
        {
            "ball" => KindCompra.Ball,
            "item" => KindCompra.Item,
            _ => null,
        };
        var id = Int(Json.Campo(o, "id"), 1, Json.InteiroSeguroMaximo);
        var minimo = Int(Json.Campo(o, "minimo"), 0, MaximoQuantidadeRegra);
        var alvo = Int(Json.Campo(o, "alvo"), 0, MaximoQuantidadeRegra);
        if (kind is null || id is null || minimo is null || alvo is null || alvo <= minimo)
            return null;
        return new RegraReposicao(kind.Value, id.Value, minimo.Value, alvo.Value);
    }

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
