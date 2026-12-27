using PokeIdleDeck.Painel.Dominio;

namespace PokeIdleDeck.Painel.Analise;

public sealed record AlvoTopCatch(string Slug, string Nome, double Nivel, IReadOnlyList<int> Faltam);

public static class AlvosTopCatch
{
    public static IReadOnlyList<AlvoTopCatch> Calcular(
        IReadOnlyList<Hunt> hunts,
        double? nivelTreinador,
        IReadOnlySet<string> capturadasNaSemana,
        IReadOnlySet<string>? ignorar = null)
    {
        if (nivelTreinador is not double nivel)
            return Array.Empty<AlvoTopCatch>();
        var liberadas = hunts
            .Where(h => h.Nivel <= nivel && ignorar?.Contains(h.Slug) != true)
            .OrderBy(h => h.Nivel)
            .ThenBy(h => h.Slug, StringComparer.Ordinal);
        var cobertas = new HashSet<int>();
        var alvos = new List<AlvoTopCatch>();
        foreach (var h in liberadas)
        {
            var faltam = h.Especies.Select(e => e.PokeId).Distinct()
                .Where(id => id > 0 && !capturadasNaSemana.Contains(id.ToString(System.Globalization.CultureInfo.InvariantCulture)) && !cobertas.Contains(id))
                .ToList();
            if (faltam.Count == 0)
                continue;
            foreach (var id in faltam)
                cobertas.Add(id);
            alvos.Add(new AlvoTopCatch(h.Slug, string.IsNullOrEmpty(h.Nome) ? h.Slug : h.Nome, h.Nivel, faltam));
        }
        return alvos;
    }

    public static int Alcancaveis(IReadOnlyList<Hunt> hunts, double? nivelTreinador) =>
        nivelTreinador is double nivel
            ? hunts.Where(h => h.Nivel <= nivel).SelectMany(h => h.Especies).Select(e => e.PokeId).Where(id => id > 0).Distinct().Count()
            : 0;
}
