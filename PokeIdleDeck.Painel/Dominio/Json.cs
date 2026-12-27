using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace PokeIdleDeck.Painel.Dominio;

internal static class Json
{
    public const double InteiroSeguroMaximo = 9007199254740991;

    public static JsonObject? Objeto(JsonNode? no) => no as JsonObject;

    public static JsonNode? ParseUltimaChaveVence(string json)
    {
        using var doc = JsonDocument.Parse(json);
        return DeElemento(doc.RootElement);
    }

    private static JsonNode? DeElemento(JsonElement e)
    {
        switch (e.ValueKind)
        {
            case JsonValueKind.Object:
                var o = new JsonObject();
                foreach (var p in e.EnumerateObject())
                    o[p.Name] = DeElemento(p.Value);
                return o;
            case JsonValueKind.Array:
                return new JsonArray(e.EnumerateArray().Select(DeElemento).ToArray());
            case JsonValueKind.Null:
                return null;
            default:
                return JsonValue.Create(e.Clone());
        }
    }

    public static JsonNode? Campo(JsonNode? no, string chave) => no is JsonObject o && o.TryGetPropertyValue(chave, out var v) ? v : null;

    public static bool Tem(JsonNode? no, string chave) => no is JsonObject o && o.ContainsKey(chave);

    public static IEnumerable<JsonNode?> Lista(JsonNode? no) => no is JsonArray a ? a : Enumerable.Empty<JsonNode?>();

    public static JsonValueKind Tipo(JsonNode? no) => no switch
    {
        null => JsonValueKind.Null,
        JsonObject => JsonValueKind.Object,
        JsonArray => JsonValueKind.Array,
        JsonValue v => v.GetValueKind(),
        _ => JsonValueKind.Undefined,
    };

    public static string? Texto(JsonNode? no) => Tipo(no) == JsonValueKind.String ? no!.GetValue<string>() : null;

    public static bool? Booleano(JsonNode? no) => Tipo(no) switch
    {
        JsonValueKind.True => true,
        JsonValueKind.False => false,
        _ => null,
    };

    public static double? Numero(JsonNode? no) =>
        Tipo(no) == JsonValueKind.Number ? double.Parse(no!.ToJsonString(), CultureInfo.InvariantCulture) : null;

    public static double? NumeroFinito(JsonNode? no) => Numero(no) is double d && double.IsFinite(d) ? d : null;

    public static double Coagir(JsonNode? no, bool presente = true)
    {
        if (!presente)
            return double.NaN;
        return Tipo(no) switch
        {
            JsonValueKind.Null => 0,
            JsonValueKind.True => 1,
            JsonValueKind.False => 0,
            JsonValueKind.Number => Numero(no)!.Value,
            JsonValueKind.String => DeTexto(no!.GetValue<string>()),
            JsonValueKind.Array => no is JsonArray { Count: 0 } ? 0 : no is JsonArray { Count: 1 } a ? DeTexto(Textual(a[0])) : double.NaN,
            _ => double.NaN,
        };
    }

    public static double CoagirCampo(JsonNode? objeto, string chave) => Coagir(Campo(objeto, chave), Tem(objeto, chave));

    private static string Textual(JsonNode? no) => Tipo(no) switch
    {
        JsonValueKind.String => no!.GetValue<string>(),
        JsonValueKind.Number => no!.ToJsonString(),
        JsonValueKind.True => "true",
        JsonValueKind.False => "false",
        JsonValueKind.Null => "",
        _ => "x",
    };

    private static double DeTexto(string s)
    {
        var t = s.Trim();
        if (t.Length == 0)
            return 0;
        if (t is "Infinity" or "+Infinity")
            return double.PositiveInfinity;
        if (t == "-Infinity")
            return double.NegativeInfinity;
        if (t.StartsWith("0x", StringComparison.OrdinalIgnoreCase) && long.TryParse(t.AsSpan(2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var hex))
            return hex;
        return double.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) && !t.Contains(',') ? d : double.NaN;
    }

    public static bool Inteiro(double d) => double.IsFinite(d) && Math.Floor(d) == d;

    public static string? IdOuNulo(JsonNode? no)
    {
        if (Numero(no) is double d && double.IsFinite(d))
            return no!.ToJsonString();
        return Texto(no) is { Length: > 0 } s ? s : null;
    }
}
