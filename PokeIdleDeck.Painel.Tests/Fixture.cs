using System.Text.Json.Nodes;

namespace PokeIdleDeck.Painel.Tests;

public static class Fixture
{
    public static string Texto(string nome) => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", nome));

    public static JsonNode Json(string nome) => JsonNode.Parse(Texto(nome))!;

    public static JsonNode J(string json) => JsonNode.Parse(json)!;
}
