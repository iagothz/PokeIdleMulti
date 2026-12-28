using System.Globalization;
using System.Text.RegularExpressions;

namespace PokeIdleDeck.Painel.Dominio;

public static partial class TabelasDoJogo
{
    private const double ProbabilidadePorChance = 1d / 100_000;

    [GeneratedRegex(@"export const (?:CADEIAS_TRUNCADAS|EVOLUCOES_ENTRE_GERACOES) = \{([\s\S]*?)\n\};")]
    private static partial Regex BlocoElos();

    [GeneratedRegex(@"(\d+)\s*:\s*\{\s*para:\s*(\d+)")]
    private static partial Regex Elo();

    [GeneratedRegex(@"export const EVOLUCOES_RAMIFICADAS = \{([\s\S]*?)\n\};")]
    private static partial Regex BlocoRamos();

    [GeneratedRegex(@"(\d+)\s*:\s*\[([^\]]*)\]")]
    private static partial Regex Familia();

    [GeneratedRegex(@"para:\s*(\d+)")]
    private static partial Regex Destino();

    [GeneratedRegex(@"export const ECONOMIA_HOENN = new Map\(\[([\s\S]*?)\n\]\);")]
    private static partial Regex BlocoHoenn();

    [GeneratedRegex(@"\[\s*(\d+)\s*,\s*\[\s*[\d_]+\s*,\s*([\d_]+)\s*\]\s*\]")]
    private static partial Regex LinhaHoenn();

    private static int Numero(Group g) => int.Parse(g.Value.Replace("_", "", StringComparison.Ordinal), CultureInfo.InvariantCulture);

    public static IReadOnlyDictionary<int, int> LerElos(string texto)
    {
        var elos = new Dictionary<int, int>();
        foreach (Match bloco in BlocoElos().Matches(texto))
            foreach (Match m in Elo().Matches(bloco.Groups[1].Value))
                elos.TryAdd(Numero(m.Groups[1]), Numero(m.Groups[2]));
        return elos;
    }

    public static IReadOnlyDictionary<int, IReadOnlyList<int>> LerRamos(string texto)
    {
        var ramos = new Dictionary<int, IReadOnlyList<int>>();
        foreach (Match m in Familia().Matches(BlocoRamos().Match(texto).Groups[1].Value))
            ramos[Numero(m.Groups[1])] = Destino().Matches(m.Groups[2].Value).Select(d => Numero(d.Groups[1])).ToList();
        return ramos;
    }

    public static IReadOnlyDictionary<int, double> LerPedrasHoenn(string texto)
    {
        var chances = new Dictionary<int, double>();
        foreach (Match m in LinhaHoenn().Matches(BlocoHoenn().Match(texto).Groups[1].Value))
            chances[Numero(m.Groups[1])] = Math.Min(1, Numero(m.Groups[2]) * ProbabilidadePorChance);
        return chances;
    }
}
