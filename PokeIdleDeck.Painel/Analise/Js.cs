namespace PokeIdleDeck.Painel.Analise;

internal static class Js
{
    public static double Round(double v) => Math.Floor(v + 0.5);

    public static double OuUm(double v) => double.IsNaN(v) || v == 0 ? 1 : v;

    public static double OuZero(double? v) => v is double d && !double.IsNaN(d) ? d : 0;
}
