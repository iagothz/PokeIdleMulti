using PokeIdleDeck.Painel.Dominio;

namespace PokeIdleDeck.Painel.Automacao;

public sealed record ItemCompravel(KindCompra Kind, long Id, string Nome, double Preco, long Estoque);

public static class ItensCompraveis
{
    public static IReadOnlySet<string> CategoriasCompraveis { get; } = new HashSet<string> { "heal", "revive" };

    public static IReadOnlyList<ItemCompravel> De(EstadoJogo estado, CatalogoItens catalogo)
    {
        var j = estado.Jogador();
        var lista = new List<ItemCompravel>();
        foreach (var b in estado.Bolas.Values)
        {
            if (b.Compravel == false || b.PriceGold is not double preco || preco <= 0)
                continue;
            lista.Add(new ItemCompravel(KindCompra.Ball, b.Id, b.Nome ?? b.Name ?? $"Bola {b.Id}", preco,
                j is null ? 0 : Reposicao.EstoqueDe(j, KindCompra.Ball, b.Id)));
        }
        var vistos = new HashSet<long>();
        foreach (var i in estado.ItensJogo.Values.Concat(catalogo.Todos()))
        {
            if (!vistos.Add(i.Id))
                continue;
            if (i.Category is null || !CategoriasCompraveis.Contains(i.Category) || i.NpcPrice is not double preco || preco <= 0)
                continue;
            lista.Add(new ItemCompravel(KindCompra.Item, i.Id, string.IsNullOrEmpty(i.Name) ? $"Item {i.Id}" : i.Name, preco,
                j is null ? 0 : Reposicao.EstoqueDe(j, KindCompra.Item, i.Id)));
        }
        return lista.OrderBy(x => x.Kind == KindCompra.Ball ? 0 : 1).ThenBy(x => x.Preco).ToList();
    }
}
