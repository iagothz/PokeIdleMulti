using System.Text.Json.Nodes;
using PokeIdleDeck.Painel.Analise;
using PokeIdleDeck.Painel.Dominio;
using PokeIdleDeck.Painel.Tests.Dominio;
using static PokeIdleDeck.Painel.Tests.Fixture;

namespace PokeIdleDeck.Painel.Tests.Analise;

internal static class Dados
{
    public static readonly JsonNode Welcome = Json("welcome.json");
    public static readonly IReadOnlyDictionary<string, IReadOnlyDictionary<string, double>> Tabela = Esquemas.LerTabelaTipos(Welcome["tabelaTipos"]);
    public static readonly IReadOnlyList<Hunt> Hunts = Welcome["hunts"]!.AsArray().Select(Esquemas.LerHunt).OfType<Hunt>().ToList();
    public static readonly Hunt Bellsprout = Hunts[0];
    public static readonly Hunt Geodude = Hunts[2];
    public static readonly PokemonJogador Charmander = Esquemas.LerPokemon(Welcome["estado"]!["pokemons"]![0])!;
    public static readonly PokemonJogador Squirtle = Esquemas.LerPokemon(Welcome["estado"]!["pokemons"]![1])!;
    public static readonly CatalogoEspecies Especies = CatalogoTests.Catalogos().Especies;
    public static readonly CatalogoItens Itens = CatalogoTests.Catalogos().Itens;

    public static readonly Precos PrecosTeste = new(id => id switch { 1 => 50, 2 => 300, _ => 0 }, id => Itens.Obter(id)?.NpcPrice ?? 0);

    public static PokemonJogador Pokemon(string json) => Esquemas.LerPokemon(J(json))!;
}
