using System.Text.Json.Nodes;

namespace PokeIdleDeck.Painel.Dominio;

public enum NivelTeto
{
    Ok,
    Perto,
    Cheio,
}

public sealed record LadoTeto(long N, long Max)
{
    private const int PertoPct = 95;

    public NivelTeto Nivel => N >= Max ? NivelTeto.Cheio : N * 100 >= Max * PertoPct ? NivelTeto.Perto : NivelTeto.Ok;
}

public sealed record TetoPokemon(LadoTeto Depot, LadoTeto Colecao)
{
    public static TetoPokemon? Ler(JsonObject estado)
    {
        if (estado["teto"] is not JsonObject teto
            || Quantidade(teto, "maxDepot") is not (> 0 and var maxDepot)
            || Quantidade(teto, "maxColecao") is not (> 0 and var maxColecao))
            return null;
        var naColecao = Json.Lista(Json.Campo(estado["automation"] as JsonObject, "pokemonTravado")).Select(id => Json.Coagir(id)).Where(double.IsFinite).ToHashSet();
        long depot = 0;
        long colecao = 0;
        foreach (var pokemon in Json.Lista(estado["pokemons"]).OfType<JsonObject>().Where(p => p["slot"] is null))
        {
            if (naColecao.Contains(Json.Coagir(pokemon["id"])))
                colecao++;
            else
                depot++;
        }
        return new TetoPokemon(
            new LadoTeto(depot + Quantidade(teto, "anunciadosDepot"), maxDepot),
            new LadoTeto(colecao + Quantidade(teto, "anunciadosColecao") + Quantidade(teto, "leilaoColecao"), maxColecao));
    }

    private static long Quantidade(JsonObject teto, string campo) =>
        Json.CoagirCampo(teto, campo) is var d && double.IsFinite(d) && d is > 0 and < int.MaxValue ? (long)d : 0;
}
