using System.Text.Json.Nodes;

namespace PokeIdleDeck.Painel.Dominio;

public enum Raridade
{
    Comum,
    Incomum,
    Rara,
    Mitica,
    Lendaria,
}

public sealed record CasaJogo(string Id, Raridade Raridade, IReadOnlyList<string?> Postos);

public static class CasasBikes
{
    public const int MaxCasasEmUso = 5;
    public const long ExpShareItemId = 70050;
    public const double ExpShareItemPct = 0.05;

    public static IReadOnlyDictionary<Raridade, string> Rotulo { get; } = new Dictionary<Raridade, string>
    {
        [Raridade.Comum] = "comum",
        [Raridade.Incomum] = "incomum",
        [Raridade.Rara] = "rara",
        [Raridade.Mitica] = "mítica",
        [Raridade.Lendaria] = "lendária",
    };

    public static IReadOnlyDictionary<Raridade, double> XpShareCasa { get; } = new Dictionary<Raridade, double>
    {
        [Raridade.Comum] = 0.25,
        [Raridade.Incomum] = 0.4,
        [Raridade.Rara] = 0.75,
        [Raridade.Mitica] = 1,
        [Raridade.Lendaria] = 1,
    };

    public static IReadOnlyDictionary<Raridade, double> FatorPassoBike { get; } = new Dictionary<Raridade, double>
    {
        [Raridade.Comum] = 2,
        [Raridade.Incomum] = 2.2,
        [Raridade.Rara] = 2.6,
        [Raridade.Mitica] = 3,
        [Raridade.Lendaria] = 3.5,
    };

    public static Raridade? RaridadeValida(JsonNode? no) => Json.Texto(no) switch
    {
        "comum" => Raridade.Comum,
        "incomum" => Raridade.Incomum,
        "rara" => Raridade.Rara,
        "mitica" => Raridade.Mitica,
        "lendaria" => Raridade.Lendaria,
        _ => null,
    };

    public static IReadOnlyList<CasaJogo> LerCasas(JsonNode? bruto)
    {
        var casas = new List<CasaJogo>();
        foreach (var c in Json.Lista(Json.Campo(bruto, "lista")))
        {
            if (c is not JsonObject o || Json.Booleano(o["anunciada"]) == true || Json.Booleano(o["emUso"]) == false)
                continue;
            var raridade = RaridadeValida(o["rar"]);
            var id = Json.IdOuNulo(o["id"]);
            if (raridade is null || id is null)
                continue;
            var postos = Json.Lista(o["postos"]).Select(Json.IdOuNulo).ToList();
            casas.Add(new CasaJogo(id, raridade.Value, postos));
        }
        return casas;
    }

    public static Raridade? LerBicicleta(JsonNode? bruto) => bruto is JsonObject o ? RaridadeValida(o["equipadaRar"]) : null;
}
