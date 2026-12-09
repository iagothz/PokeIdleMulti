using System.Globalization;
using PokeIdleDeck.Painel.Dominio;

namespace PokeIdleDeck.Painel.Analise;

public enum FonteDrop
{
    Especie,
    Outland,
    Ovo,
}

public sealed record ContextoDrops(CatalogoEspecies Especies, Func<string, Item?> ItemPorNome, ParametrosDrops Parametros, TierOutland? Tier);

public sealed record DropNaHunt(string Chave, long? ItemId, string Nome, FonteDrop Fonte, double Chance, double QtdPorAbate);

public sealed record DropPorHora(string Chave, long? ItemId, string Nome, FonteDrop Fonte, double Chance, double QtdPorAbate, double? PorHora);

public sealed record LinhaMapaHunt(string Slug, string Nome, double Nivel, bool Outland, bool Liberada, double? AbatesH, IReadOnlyList<DropPorHora> Drops);

public static class MapaDrops
{
    public static bool EhOutland(Hunt h) => h.Area == "outland";

    public static string ChaveDoItem(long? itemId, string nome) =>
        itemId is long id ? id.ToString(CultureInfo.InvariantCulture) : "nome:" + nome;

    public static double ChanceOvoShiny(Hunt h)
    {
        if (EhOutland(h))
            return 0;
        var degrau = Drops.DegrausOvoShiny.Count(n => n <= h.Nivel);
        return degrau > 0 ? Drops.ChanceOvoShinyBase + (degrau - 1) * Drops.ChanceOvoShinyBase * Drops.PassoRelativoOvoShiny : 0;
    }

    public static TierOutland? TierEfetivo(IReadOnlyList<TierOutland> tiers, int? escolha, double? nivelTreinador)
    {
        if (tiers.Count == 0)
            return null;
        if (escolha is int e)
            return tiers.FirstOrDefault(t => t.Tier == e);
        var nivel = nivelTreinador ?? 0;
        return tiers.LastOrDefault(t => t.Nivel <= nivel) ?? tiers[0];
    }

    public static IReadOnlyList<DropNaHunt> DropsDaHunt(Hunt hunt, ContextoDrops c)
    {
        var ordem = new List<string>();
        var porChave = new Dictionary<string, DropNaHunt>();
        void Somar(DropNaHunt d)
        {
            if (porChave.TryGetValue(d.Chave, out var atual))
                porChave[d.Chave] = atual with { Chance = atual.Chance + d.Chance, QtdPorAbate = atual.QtdPorAbate + d.QtdPorAbate };
            else
            {
                porChave[d.Chave] = d;
                ordem.Add(d.Chave);
            }
        }
        var total = hunt.Especies.Sum(e => Math.Max(0, e.Pontos));
        if (total > 0)
            foreach (var e in hunt.Especies)
            {
                var peso = Math.Max(0, e.Pontos) / total;
                foreach (var l in c.Especies.Obter(e.PokeId)?.Loot ?? Array.Empty<LootEspecie>())
                {
                    var item = c.ItemPorNome(l.Nome);
                    var itemId = item?.Id;
                    Somar(new DropNaHunt(ChaveDoItem(itemId, l.Nome), itemId, string.IsNullOrEmpty(item?.Name) ? l.Nome : item.Name,
                        FonteDrop.Especie, peso * l.Chance, peso * l.Chance * ((l.Min + l.Max) / 2)));
                }
            }
        if (EhOutland(hunt))
        {
            var mult = c.Tier?.Mult ?? 1;
            foreach (var f in c.Parametros.Outland)
            {
                var p = Math.Min(1, f.Chance * mult);
                var item = c.ItemPorNome(f.Nome);
                Somar(new DropNaHunt(f.ItemId.ToString(CultureInfo.InvariantCulture), f.ItemId,
                    item?.Id == f.ItemId ? item.Name : f.Nome, FonteDrop.Outland, p, p));
            }
        }
        var ovo = ChanceOvoShiny(hunt);
        if (ovo > 0)
            Somar(new DropNaHunt(Drops.FragmentoOvoShinyId.ToString(CultureInfo.InvariantCulture), Drops.FragmentoOvoShinyId,
                "Shiny Egg Fragment", FonteDrop.Ovo, ovo, ovo));
        return ordem.Select(k => porChave[k]).OrderByDescending(d => d.Chance).ToList();
    }

    public static IReadOnlyList<LinhaMapaHunt> MapaPorHunt(
        IReadOnlyList<Hunt> hunts,
        IReadOnlyDictionary<string, double> abatesPorSlug,
        double? nivelTreinador,
        ContextoDrops c) =>
        hunts.Select(h =>
        {
            double? abatesH = abatesPorSlug.TryGetValue(h.Slug, out var a) ? a : null;
            var outland = EhOutland(h);
            var nivelAcesso = outland ? c.Tier?.Nivel ?? h.Nivel : h.Nivel;
            return new LinhaMapaHunt(
                h.Slug,
                string.IsNullOrEmpty(h.Nome) ? h.Slug : h.Nome,
                h.Nivel,
                outland,
                nivelTreinador is double n && nivelAcesso <= n && h.Nivel <= n,
                abatesH,
                DropsDaHunt(h, c).Select(d => new DropPorHora(d.Chave, d.ItemId, d.Nome, d.Fonte, d.Chance, d.QtdPorAbate,
                    abatesH is double ah ? d.QtdPorAbate * ah : null)).ToList());
        }).ToList();

    public static (LinhaMapaHunt Linha, double PorHora)? MelhorHuntParaItem(string chave, IReadOnlyList<LinhaMapaHunt> linhas)
    {
        (LinhaMapaHunt Linha, double PorHora)? melhor = null;
        foreach (var l in linhas)
        {
            if (!l.Liberada)
                continue;
            var porHora = l.Drops.FirstOrDefault(d => d.Chave == chave)?.PorHora;
            if (porHora is not double ph || ph <= 0)
                continue;
            if (melhor is null || ph > melhor.Value.PorHora)
                melhor = (l, ph);
        }
        return melhor;
    }
}
