using System.Text.Json;
using System.Text.Json.Nodes;

namespace PokeIdleDeck.Painel.Protocolo;

public static class EnvelopeComando
{
    public const string Origem = "deck-painel.comando";

    public static string Montar(int id, Comando comando) =>
        new JsonObject { ["origem"] = Origem, ["id"] = id, ["comando"] = comando.Corpo() }.ToJsonString();
}

public enum MotivoRecusa
{
    Invalido,
    Limite,
    SemConexao,
    Erro,
    Timeout,
}

public sealed record ResultadoComando(int Id, string T, bool Enviado, MotivoRecusa? Motivo)
{
    public static ResultadoComando? Ler(JsonElement dados)
    {
        if (dados.ValueKind != JsonValueKind.Object
            || !dados.TryGetProperty("id", out var id) || id.ValueKind != JsonValueKind.Number || !id.TryGetInt32(out var numero)
            || !dados.TryGetProperty("t", out var t) || t.ValueKind != JsonValueKind.String
            || !dados.TryGetProperty("enviado", out var enviado) || enviado.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
            return null;
        MotivoRecusa? motivo = null;
        if (dados.TryGetProperty("motivo", out var m) && m.ValueKind == JsonValueKind.String)
            motivo = m.GetString() switch
            {
                "invalido" => MotivoRecusa.Invalido,
                "limite" => MotivoRecusa.Limite,
                "sem-conexao" => MotivoRecusa.SemConexao,
                "erro" => MotivoRecusa.Erro,
                _ => MotivoRecusa.Erro,
            };
        return new ResultadoComando(numero, t.GetString()!, enviado.GetBoolean(), motivo);
    }
}
