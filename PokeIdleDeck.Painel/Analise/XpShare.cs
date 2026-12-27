using PokeIdleDeck.Painel.Dominio;

namespace PokeIdleDeck.Painel.Analise;

public sealed record ReceptorXp(string PokemonId, string Fonte, Raridade? Raridade, double Pct);

public static class XpShare
{
    public static IReadOnlyList<ReceptorXp> ReceptoresXp(string? activeId, IReadOnlyList<CasaJogo> casas, IReadOnlyList<PokemonJogador> pokemons)
    {
        var vistos = new HashSet<string>();
        var receptores = new List<ReceptorXp>();
        foreach (var casa in casas.Take(CasasBikes.MaxCasasEmUso))
        {
            foreach (var id in casa.Postos)
            {
                if (id is null || id == activeId || !vistos.Add(id))
                    continue;
                receptores.Add(new ReceptorXp(id, "casa", casa.Raridade, CasasBikes.XpShareCasa[casa.Raridade]));
            }
        }

        foreach (var p in pokemons)
        {
            var id = p.Id.Texto;
            if (p.HeldItemId != CasasBikes.ExpShareItemId || id == activeId || !vistos.Add(id))
                continue;
            receptores.Add(new ReceptorXp(id, "item", null, CasasBikes.ExpShareItemPct));
        }

        return receptores;
    }

    public static double FatorXpTime(IReadOnlyList<ReceptorXp> receptores) => 1 + receptores.Sum(r => r.Pct);
}
