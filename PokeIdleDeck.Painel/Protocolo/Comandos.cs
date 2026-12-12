using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace PokeIdleDeck.Painel.Protocolo;

public static partial class Comandos
{
    private const long IdMaximo = 1_000_000_000;

    public static IReadOnlyList<string> Tipos { get; } = new[]
    {
        "hunt.select", "auto.set", "shop.buy", "ball.throw", "team.active", "outland.tier",
        "topcatch.pedir", "ranking.pedir", "market.listar", "market.historicoGlobal",
        "passe.resgatar", "prey.roletar", "prey.escolher",
    };

    public static IReadOnlySet<string> DeLeitura { get; } =
        new HashSet<string> { "topcatch.pedir", "ranking.pedir", "market.listar", "market.historicoGlobal" };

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

    [GeneratedRegex(@"^\d{1,12}$")]
    private static partial Regex IdTexto();

    [GeneratedRegex(@"^\d{1,15}(\.\d{1,4})?$")]
    private static partial Regex NumeroTexto();

    [GeneratedRegex(@"^\d{4}-\d{2}-\d{2}\z")]
    private static partial Regex DiaTexto();

    public static Comando? Ler(JsonNode? no)
    {
        if (no is not JsonObject o || Texto(o["t"]) is not string t)
            return null;
        var valido = t switch
        {
            "hunt.select" => So(o, "slug") && Texto(o["slug"]) is string s && Slug().IsMatch(s),
            "auto.set" => LerAutoSet(o),
            "shop.buy" => So(o, "kind", "id", "qty") && Texto(o["kind"]) is "ball" or "item" && IdPositivo(o["id"]) && Inteiro(o["qty"], 1, 10_000),
            "ball.throw" => So(o, "ballId", "slot") && IdPositivo(o["ballId"]) && Inteiro(o["slot"], 0, IdMaximo),
            "team.active" => So(o, "pokemonId") && (IdPositivo(o["pokemonId"]) || (Texto(o["pokemonId"]) is string p && IdTexto().IsMatch(p))),
            "outland.tier" => So(o, "tier") && Inteiro(o["tier"], 101, 200),
            "topcatch.pedir" => So(o),
            "ranking.pedir" => So(o, "aba") && Texto(o["aba"]) == "capturas",
            "market.listar" => LerMarketListar(o),
            "market.historicoGlobal" => LerHistoricoGlobal(o),
            "passe.resgatar" => So(o),
            "prey.roletar" => So(o, "cartela", "categoria", "dia", "n") && CartelaDoDia(o) && Texto(o["categoria"]) == "tudo" && Inteiro(o["n"], 0, 0),
            "prey.escolher" => So(o, "cartela", "dia", "pk") && CartelaDoDia(o) && IdPositivo(o["pk"]),
            _ => false,
        };
        return valido ? new Comando(t, o.DeepClone().AsObject()) : null;
    }

    public static Comando? Ler(JsonElement elemento) => Ler(JsonNode.Parse(elemento.GetRawText()));

    private static bool CartelaDoDia(JsonObject o) =>
        Inteiro(o["cartela"], 0, 1) && Texto(o["dia"]) is string dia && DiaTexto().IsMatch(dia);

    private static bool LerAutoSet(JsonObject o)
    {
        if (!So(o, "autoBallAteCapturar", "autoBallSemParar", "autoBall", "ballIds", "autoRevive", "reviveIds", "autoPotion", "potionIds", "hpLimiar", "autoVoltarHunt", "pvpAutoFila"))
            return false;
        foreach (var c in new[] { "autoBallAteCapturar", "autoBallSemParar", "autoBall", "autoRevive", "autoPotion", "autoVoltarHunt", "pvpAutoFila" })
            if (o.ContainsKey(c) && !Booleano(o[c]))
                return false;
        foreach (var c in new[] { "ballIds", "reviveIds", "potionIds" })
            if (o.ContainsKey(c) && !ListaIds(o[c]))
                return false;
        return !o.ContainsKey("hpLimiar") || (Numero(o["hpLimiar"]) is double h && h >= 0 && h <= 1);
    }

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

    private static bool ListaIds(JsonNode? no) =>
        no is JsonArray a && a.Count <= 64 && a.All(IdPositivo);
}
