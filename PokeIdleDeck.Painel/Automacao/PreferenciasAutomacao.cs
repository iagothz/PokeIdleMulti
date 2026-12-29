using System.Text.Json;
using System.Text.Json.Nodes;
using PokeIdleDeck.Painel.Analise;
using PokeIdleDeck.Painel.Dominio;

namespace PokeIdleDeck.Painel.Automacao;

public sealed record PreferenciasAutomacao(Criterio Criterio, double MargemPct, int? OutlandTier)
{
    public const string ChaveMeta = "preferenciasAutomacao";
    public const double MargemPctPadrao = 5;
    public const double MargemPctMaxima = 50;
    public const int TierOutlandMin = 101;
    public const int TierOutlandMax = 200;

    public double MargemRecomendacao => MargemPct / 100;

    public static PreferenciasAutomacao Padrao { get; } = new(Criterio.Lucro, MargemPctPadrao, null);

    public static PreferenciasAutomacao Ler(JsonNode? bruto)
    {
        var o = bruto as JsonObject;
        var recomendacao = Json.Campo(o, "rotacao") as JsonObject;
        return new PreferenciasAutomacao(
            Json.Texto(Json.Campo(recomendacao, "criterio")) is "xp" or "nivel" ? Criterio.Xp : Criterio.Lucro,
            Numero(Json.Campo(recomendacao, "margemPct"), 0, MargemPctMaxima) ?? MargemPctPadrao,
            Numero(Json.Campo(o, "outlandTier"), TierOutlandMin, TierOutlandMax) is double t && Json.Inteiro(t) ? (int)t : null);
    }

    public JsonObject ParaJson() => new()
    {
        ["rotacao"] = new JsonObject
        {
            ["criterio"] = Criterio == Criterio.Xp ? "xp" : "lucro",
            ["margemPct"] = MargemPct,
        },
        ["outlandTier"] = OutlandTier is int t ? JsonValue.Create(t) : JsonValue.Create("maximo"),
    };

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

    private static double? Numero(JsonNode? no, double min, double max) =>
        Json.NumeroFinito(no) is double d && d >= min && d <= max ? d : null;
}
