using System.Text.Json.Nodes;

namespace PokeIdleDeck.Painel.Catalogos;

public interface IFontesCatalogo
{
    Task<JsonNode?> BaixarJsonAsync(string caminho, CancellationToken ct);

    Task<string> BaixarTextoAsync(string caminho, CancellationToken ct);
}

public sealed class FontesHttp(HttpClient http, Uri origem) : IFontesCatalogo
{
    private Uri Url(string caminho)
    {
        if (!caminho.StartsWith('/') || caminho.StartsWith("//", StringComparison.Ordinal))
            throw new ArgumentException("O caminho do asset precisa começar com uma única barra.", nameof(caminho));
        return new Uri(origem, caminho);
    }

    public async Task<JsonNode?> BaixarJsonAsync(string caminho, CancellationToken ct)
    {
        await using var fluxo = await http.GetStreamAsync(Url(caminho), ct).ConfigureAwait(false);
        return await JsonNode.ParseAsync(fluxo, cancellationToken: ct).ConfigureAwait(false);
    }

    public Task<string> BaixarTextoAsync(string caminho, CancellationToken ct) => http.GetStringAsync(Url(caminho), ct);
}
