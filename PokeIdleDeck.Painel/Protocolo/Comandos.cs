using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace PokeIdleDeck.Painel.Protocolo;

public static partial class Comandos
{
    private const long IdMaximo = 1_000_000_000;
    private const long PrecoMaximo = 999_999_999_999_999;

    public static IReadOnlyList<string> Tipos { get; } = new[]
    {
        "hunt.select",
        "topcatch.pedir", "ranking.pedir", "market.listar", "market.historicoGlobal",
        "market.anuncio", "market.historicoCompras", "market.comprar",
        "shop.autoVendaDepot", "wiki.economia",
    };

    public static IReadOnlySet<string> DeLeitura { get; } =
        new HashSet<string>
        {
            "topcatch.pedir", "ranking.pedir", "market.listar", "market.historicoGlobal",
            "market.anuncio", "market.historicoCompras", "wiki.economia",
        };

    private static readonly string[] CamposFaixaMercado =
    {
        "nivelMin", "nivelMax", "potenciaMin", "potenciaMax", "qualidadeMin", "qualidadeMax", "notaMin", "notaMax",
        "bstMin", "bstMax", "precoMin", "precoMax", "ivHpMin", "ivHpMax", "ivAtkMin", "ivAtkMax", "ivDefMin", "ivDefMax",
        "ivSpAtkMin", "ivSpAtkMax", "ivSpDefMin", "ivSpDefMax", "ivSpdMin", "ivSpdMax",
    };

    private static readonly string[] BooleanosMercado =
        { "tiposUnidos", "soShiny", "soP5", "soMega", "soLendario", "soTmElemental", "soTmAoe", "semOutland" };

    [GeneratedRegex("^[a-z0-9][a-z0-9_-]{0,63}$", RegexOptions.IgnoreCase)]
    private static partial Regex Slug();

    [GeneratedRegex(@"^\d{1,15}(\.\d{1,4})?$")]
    private static partial Regex NumeroTexto();

    public static Comando? Ler(JsonNode? no)
    {
        if (no is not JsonObject o || Texto(o["t"]) is not string t)
            return null;
        var valido = t switch
        {
            "hunt.select" => So(o, "slug") && Texto(o["slug"]) is string s && Slug().IsMatch(s),
            "topcatch.pedir" or "wiki.economia" => So(o),
            "ranking.pedir" => So(o, "aba") && Texto(o["aba"]) == "capturas",
            "market.listar" => LerMarketListar(o),
            "market.historicoGlobal" => LerHistoricoGlobal(o),
            "market.anuncio" => So(o, "id") && IdPositivo(o["id"]),
            "market.historicoCompras" => So(o, "pagina", "seq") && Inteiro(o["pagina"], 0, 500) && Inteiro(o["seq"], 0, IdMaximo),
            "market.comprar" => So(o, "id", "qtd", "preco", "moeda", "sorteioUi") && IdPositivo(o["id"]) && Inteiro(o["qtd"], 1, 1)
                && Inteiro(o["preco"], 1, PrecoMaximo) && Texto(o["moeda"]) == "gold" && Inteiro(o["sorteioUi"], 1, 1),
            "shop.autoVendaDepot" => So(o, "ativo") && Booleano(o["ativo"]),
            _ => false,
        };
        return valido ? new Comando(t, o.DeepClone().AsObject()) : null;
    }

    public static Comando? Ler(JsonElement elemento) => Ler(JsonNode.Parse(elemento.GetRawText()));

    private static bool LerMarketListar(JsonObject o)
    {
        var permitidos = new List<string> { "tipo", "moeda", "busca", "ordem", "criterios", "elementos", "categoria", "pagina", "especieId" };
        permitidos.AddRange(BooleanosMercado);
        permitidos.AddRange(CamposFaixaMercado);
        if (!So(o, permitidos.ToArray()) || o.Count != permitidos.Count + 1)
            return false;
        return Texto(o["tipo"]) == "pokemon"
            && Texto(o["moeda"]) == "gold"
            && Texto(o["busca"]) is { Length: <= 40 }
            && Texto(o["ordem"]) == "baratos"
            && o["criterios"] is JsonArray { Count: 0 }
            && o["elementos"] is JsonArray { Count: 0 }
            && Texto(o["categoria"]) == ""
            && BooleanosMercado.All(c => Booleano(o[c]))
            && CamposFaixaMercado.All(c => Texto(o[c]) is string v && (v.Length == 0 || NumeroTexto().IsMatch(v)))
            && Inteiro(o["pagina"], 0, 500)
            && Inteiro(o["especieId"], 0, 0);
    }

    private static bool LerHistoricoGlobal(JsonObject o) =>
        So(o, "pagina", "seq", "tipo", "moeda", "busca")
        && o.ContainsKey("pagina") && o.ContainsKey("seq") && o.ContainsKey("tipo") && o.ContainsKey("moeda")
        && Inteiro(o["pagina"], 0, 500)
        && Inteiro(o["seq"], 0, IdMaximo)
        && Texto(o["tipo"]) == "pokemon"
        && Texto(o["moeda"]) == "gold"
        && (!o.ContainsKey("busca") || Texto(o["busca"]) is { Length: <= 40 });

    private static bool So(JsonObject o, params string[] campos) =>
        o.All(par => par.Key == "t" || campos.Contains(par.Key));

    private static string? Texto(JsonNode? no) =>
        no is JsonValue v && v.GetValueKind() == JsonValueKind.String ? v.GetValue<string>() : null;

    private static bool Booleano(JsonNode? no) =>
        no is JsonValue v && v.GetValueKind() is JsonValueKind.True or JsonValueKind.False;

    private static double? Numero(JsonNode? no) =>
        no is JsonValue v && v.GetValueKind() == JsonValueKind.Number
            ? double.Parse(v.ToJsonString(), System.Globalization.CultureInfo.InvariantCulture)
            : null;

    private static bool Inteiro(JsonNode? no, long min, long max) =>
        Numero(no) is double d && Math.Floor(d) == d && d >= min && d <= max;

    private static bool IdPositivo(JsonNode? no) => Inteiro(no, 1, IdMaximo);
}
