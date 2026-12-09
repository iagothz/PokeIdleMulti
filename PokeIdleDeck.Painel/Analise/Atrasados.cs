namespace PokeIdleDeck.Painel.Analise;

public static class Atrasados
{
    public const double Mult = 500;
    public const double NivelTeto = 3000;
    public const double MultDepoisDoTeto = 10;

    private static double Inteiro(double? v) => v is double d && double.IsFinite(Math.Floor(d)) ? Math.Floor(d) : 0;

    public static double MultAtrasados(double? alvo, double nivel)
    {
        var n = Inteiro(nivel);
        if (!(Inteiro(alvo) > n))
            return 1;
        return n < NivelTeto ? Mult : MultDepoisDoTeto;
    }

    public static IReadOnlyList<double> ViradasAtrasados(double alvo, double nivel)
    {
        var n = Inteiro(nivel);
        var a = Inteiro(alvo);
        return new[] { NivelTeto, a }.Where(v => v > n && v <= a).Distinct().ToList();
    }
}
