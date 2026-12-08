using System.Globalization;
using System.Text.RegularExpressions;

namespace PokeIdleDeck.Painel.Dominio;

public sealed record GolpesDasPlanilhas(IReadOnlyDictionary<int, IReadOnlyList<Golpe>> Golpes, IReadOnlySet<int> Fechadas);

public static partial class GolpesPlanilhas
{
    [GeneratedRegex(@"export const (GOLPES_[A-Z0-9_]+) = \{(?!\};)([\s\S]*?)\n\};")]
    private static partial Regex Bloco();

    [GeneratedRegex(@"const TABELAS = \[([\s\S]*?)\];")]
    private static partial Regex ListaTabelas();

    [GeneratedRegex(@"const TABELAS_FECHADAS = new Set\(\[([\s\S]*?)\]\)")]
    private static partial Regex ListaFechadas();

    [GeneratedRegex(@"(\d+):\s*\[")]
    private static partial Regex EspecieCabecalho();

    [GeneratedRegex(@"\[\s*(?:'([^']*)'|""([^""]*)"")\s*,\s*'([A-Z]+)'\s*,\s*'([A-Z]+)'\s*,\s*(\d+)\s*(,\s*MEGA\s*)?\]")]
    private static partial Regex Linha();

    [GeneratedRegex("GOLPES_[A-Z0-9_]+")]
    private static partial Regex NomeTabela();

    private static List<Golpe> GolpesDoTrecho(string trecho)
    {
        var golpes = new List<Golpe>();
        foreach (Match m in Linha().Matches(trecho))
        {
            var poder = double.Parse(m.Groups[5].Value, CultureInfo.InvariantCulture);
            var mega = m.Groups[6].Success;
            var nome = m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Success ? m.Groups[2].Value : "";
            golpes.Add(new Golpe(nome, m.Groups[3].Value, m.Groups[4].Value == "PHYSICAL" ? Categoria.Physical : Categoria.Special,
                poder, mega ? Cadencia.CooldownMegaMs : Cadencia.CooldownDoPoder(poder), 1));
        }
        return golpes;
    }

    private static List<(int Id, List<Golpe> Golpes)> TabelaDoCorpo(string corpo)
    {
        var tabela = new List<(int, List<Golpe>)>();
        var cabecalhos = EspecieCabecalho().Matches(corpo);
        for (var i = 0; i < cabecalhos.Count; i++)
        {
            var m = cabecalhos[i];
            var inicio = m.Index + m.Length;
            var fim = i + 1 < cabecalhos.Count ? cabecalhos[i + 1].Index : corpo.Length;
            var golpes = GolpesDoTrecho(corpo[inicio..fim]);
            if (golpes.Count > 0)
                tabela.Add((int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture), golpes));
        }
        return tabela;
    }

    private static List<string> NomesDeTabela(Match m) =>
        m.Success ? NomeTabela().Matches(m.Groups[1].Value).Select(x => x.Value).ToList() : new List<string>();

    public static GolpesDasPlanilhas Ler(string texto)
    {
        var golpes = new Dictionary<int, IReadOnlyList<Golpe>>();
        var fechadas = new List<int>();
        var ordem = NomesDeTabela(ListaTabelas().Match(texto));
        if (ordem.Count == 0)
            return new GolpesDasPlanilhas(golpes, new HashSet<int>());
        var tabelasFechadas = NomesDeTabela(ListaFechadas().Match(texto)).ToHashSet();
        var blocos = new Dictionary<string, string>();
        foreach (Match m in Bloco().Matches(texto))
            if (m.Groups[1].Value.Length > 0 && m.Groups[2].Value.Length > 0)
                blocos[m.Groups[1].Value] = m.Groups[2].Value;
        foreach (var nome in ordem)
        {
            if (!blocos.TryGetValue(nome, out var corpo))
                continue;
            foreach (var (id, lista) in TabelaDoCorpo(corpo))
            {
                golpes[id] = lista;
                fechadas.Remove(id);
                if (tabelasFechadas.Contains(nome))
                    fechadas.Add(id);
            }
        }
        return new GolpesDasPlanilhas(golpes, new HashSet<int>(fechadas));
    }
}
