using System.Text.Json;
using System.Text.Json.Serialization;

namespace PokeIdleDeck.Painel.Dominio.Sessao;

public static class JsonSessao
{
    public static readonly JsonSerializerOptions Opcoes = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, false), new ConversorTalvez() },
    };

    public static string Serializar(Sessao s) => JsonSerializer.Serialize(s, Opcoes);

    public static Sessao? Desserializar(string json)
    {
        try
        {
            var s = JsonSerializer.Deserialize<Sessao>(json, Opcoes);
            return s is { Id.Length: > 0, HuntSlug.Length: > 0 } ? s : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    public static FichaCombate? LerFicha(string json) => JsonSerializer.Deserialize<FichaCombate>(json, Opcoes);

    public static Sessao Clonar(Sessao s) => JsonSerializer.Deserialize<Sessao>(Serializar(s), Opcoes)!;

    public static FichaCombate Clonar(FichaCombate f) => JsonSerializer.Deserialize<FichaCombate>(JsonSerializer.Serialize(f, Opcoes), Opcoes)!;
}
