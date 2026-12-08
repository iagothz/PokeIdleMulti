using System.Text.Json;

namespace PokeIdleDeck.Painel.Protocolo;

public enum TipoMensagemPagina
{
    Mensagem,
    Diagnostico,
    ResultadoComando,
}

public sealed record MensagemPagina(TipoMensagemPagina Tipo, long RecebidoEm, JsonElement Dados)
{
    public const string Prefixo = "painel:";

    public static MensagemPagina? Ler(string? bruto)
    {
        if (bruto is null || !bruto.StartsWith(Prefixo, StringComparison.Ordinal))
            return null;
        try
        {
            using var doc = JsonDocument.Parse(bruto.AsMemory(Prefixo.Length));
            var raiz = doc.RootElement;
            if (raiz.ValueKind != JsonValueKind.Object
                || !raiz.TryGetProperty("tipo", out var tipo) || tipo.ValueKind != JsonValueKind.String
                || !raiz.TryGetProperty("recebidoEm", out var em) || em.ValueKind != JsonValueKind.Number)
                return null;
            TipoMensagemPagina? t = tipo.GetString() switch
            {
                "mensagem" => TipoMensagemPagina.Mensagem,
                "diagnostico" => TipoMensagemPagina.Diagnostico,
                "resultadoComando" => TipoMensagemPagina.ResultadoComando,
                _ => null,
            };
            if (t is null)
                return null;
            var dados = raiz.TryGetProperty("dados", out var d) ? d.Clone() : default;
            return new MensagemPagina(t.Value, (long)em.GetDouble(), dados);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
