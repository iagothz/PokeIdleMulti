namespace PokeIdleDeck.Painel.Analise;

public static class Tipos
{
    private static readonly Dictionary<string, double> Diagonal = new()
    {
        ["FIRE"] = 0.5,
        ["WATER"] = 0.5,
        ["ELECTRIC"] = 0.5,
        ["GRASS"] = 0.5,
        ["ICE"] = 0.5,
        ["POISON"] = 0.5,
        ["PSYCHIC"] = 0.5,
        ["DARK"] = 0.5,
        ["STEEL"] = 0.5,
        ["GHOST"] = 2,
        ["DRAGON"] = 2,
    };

    private static double Contra(string atq, string def, IReadOnlyDictionary<string, double>? linha)
    {
        var a = atq.ToUpperInvariant();
        var d = def.ToUpperInvariant();
        if (a == d)
            return Diagonal.GetValueOrDefault(a, 1);
        return linha is not null && linha.TryGetValue(d, out var v) ? v : 1;
    }

    public static double Efetividade(string atq, IReadOnlyList<string> defesa, IReadOnlyDictionary<string, IReadOnlyDictionary<string, double>> tabela)
    {
        tabela.TryGetValue(atq.ToUpperInvariant(), out var linha);
        if (defesa.Count == 0 || string.IsNullOrEmpty(defesa[0]))
            return 1;
        var v = Contra(atq, defesa[0], linha);
        if (defesa.Count > 1 && !string.IsNullOrEmpty(defesa[1]) && !string.Equals(defesa[1], defesa[0], StringComparison.OrdinalIgnoreCase))
            v *= Contra(atq, defesa[1], linha);
        return v;
    }

    public static double MelhorEfetividade(IReadOnlyList<string> tiposAtaque, IReadOnlyList<string> defesa, IReadOnlyDictionary<string, IReadOnlyDictionary<string, double>> tabela) =>
        tiposAtaque.Count == 0 ? 1 : tiposAtaque.Max(t => Efetividade(t, defesa, tabela));
}
