using System.Globalization;

namespace PokeIdleDeck.Painel.Apresentacao;

public static class Formatar
{
    public const char Espaco = ' ';
    public const string Vazio = "—";

    private const double LimiteNumero = 100_000;
    private const double LimiteCurto = 10_000;
    private static readonly CultureInfo Pt = CultureInfo.GetCultureInfo("pt-BR");
    private static readonly (decimal Escala, string Sufixo)[] Escalas =
    [
        (1_000m, "mil"),
        (1_000_000m, "mi"),
        (1_000_000_000m, "bi"),
        (1_000_000_000_000m, "tri"),
    ];

    public static string Numero(double? v) =>
        Finito(v) is double d ? (Math.Abs(d) >= LimiteNumero ? Compacto(d) : Fixo(d, 0)) : Vazio;

    public static string Fracao(double? v) => Finito(v) is double d ? Fixo(d, 2) : Vazio;

    public static string AteUmaCasa(double v) => Finito(v) is double d ? Fixo(d, 1) : Vazio;

    public static string Curto(double? v) =>
        Finito(v) is double d ? (Math.Abs(d) >= LimiteCurto ? Compacto(d) : Fixo(d, 0)) : Vazio;

    public static string ComSinal(double v)
    {
        var texto = Curto(v);
        return v > 0 && Math.Floor(v + 0.5) != 0 ? "+" + texto : texto;
    }

    public static string Chance(double? p) => Finito(p) is double d ? Significativo(d * 100) + "%" : Vazio;

    public static string Quantidade(double? v) =>
        Finito(v) is double d ? (Math.Abs(d) < 10 ? Significativo(d) : Curto(d)) : Vazio;

    public static string Duracao(double ms)
    {
        var s = (long)Math.Max(0, Math.Floor(ms / 1000));
        var d = s / 86_400;
        var h = s / 3600;
        var m = s % 3600 / 60;
        if (d > 0) return $"{d}d {h % 24:00}h";
        if (h > 0) return $"{h}h {m:00}min";
        if (m >= 10) return $"{m}min";
        if (m > 0) return $"{m}min {s % 60:00}s";
        return $"{s}s";
    }

    private static double? Finito(double? v) => v is double d && double.IsFinite(d) ? d : null;

    private static string Sinal(double v) => v < 0 ? "-" : "";

    private static decimal Absoluto(double v) => (decimal)Math.Min(Math.Abs(v), 7.9e27);

    private static string Mostrar(decimal arredondado, int casas) =>
        arredondado.ToString(casas > 0 ? "#,##0." + new string('#', casas) : "#,##0", Pt);

    private static string Fixo(double v, int casas) =>
        Sinal(v) + Mostrar(Math.Round(Absoluto(v), casas, MidpointRounding.AwayFromZero), casas);

    private static string Compacto(double v)
    {
        var abs = Absoluto(v);
        var indice = -1;
        for (var i = Escalas.Length - 1; i >= 0; i--)
        {
            if (abs >= Escalas[i].Escala)
            {
                indice = i;
                break;
            }
        }

        var q = Math.Round(indice < 0 ? abs : abs / Escalas[indice].Escala, 1, MidpointRounding.AwayFromZero);
        if (q >= 1000 && indice < Escalas.Length - 1)
        {
            indice++;
            q = Math.Round(abs / Escalas[indice].Escala, 1, MidpointRounding.AwayFromZero);
        }

        var texto = Sinal(v) + (q < 10_000 ? q.ToString("0.#", Pt) : Mostrar(q, 1));
        return indice < 0 ? texto : texto + Espaco + Escalas[indice].Sufixo;
    }

    private static string Significativo(double v)
    {
        const int Algarismos = 3;
        var abs = Absoluto(v);
        if (abs == 0) return Sinal(v) + "0";
        var expoente = (int)Math.Floor(Math.Log10((double)abs));
        var casas = Algarismos - 1 - expoente;
        if (casas >= 0)
        {
            casas = Math.Min(casas, 27);
            return Sinal(v) + Mostrar(Math.Round(abs, casas, MidpointRounding.AwayFromZero), casas);
        }

        var fator = (decimal)Math.Pow(10, -casas);
        return Sinal(v) + Mostrar(Math.Round(abs / fator, 0, MidpointRounding.AwayFromZero) * fator, 0);
    }
}
