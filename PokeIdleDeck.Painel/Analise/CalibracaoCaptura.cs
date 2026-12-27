using System.Globalization;
using PokeIdleDeck.Painel.Dominio.Sessao;

namespace PokeIdleDeck.Painel.Analise;

public sealed record AmostraCaptura(string HuntSlug, long BolaId, int Arremessos, int Capturas);

public sealed record ContagemCaptura(int Arremessos, int Capturas);

public sealed record IntervaloConfianca(double Inferior, double Superior);

public sealed record ChanceCalibrada(double? Formula, double? Medida, IntervaloConfianca? Intervalo, double? Calibrada, int Arremessos, int Capturas);

public sealed record FatorCaptura(double Fator, int Capturas, double Esperadas);

public static class CalibracaoCaptura
{
    public const double CapturasPrior = 3;
    private const double Z95 = 1.96;

    private static long? IdBola(string chave) =>
        long.TryParse(chave, NumberStyles.Integer, CultureInfo.InvariantCulture, out var id) ? id : null;

    private static Dictionary<long, int>? CapturasPorBola(Sessao s)
    {
        var tipos = s.Bolas.Where(kv => kv.Value > 0).ToList();
        var r = new Dictionary<long, int>();
        if (tipos.Count == 1)
        {
            if (IdBola(tipos[0].Key) is long id)
                r[id] = s.Capturas;
            return r;
        }

        if (tipos.Count == 0)
            return r;
        var consumo = s.Consumo ?? [];
        if (!consumo.Any(c => c.K == "bola"))
            return null;
        long? ultima = null;
        foreach (var c in consumo.OrderBy(c => c.T))
        {
            if (c.K == "bola" && c.Id is long id)
                ultima = id;
            else if (c.K == "captura" && ultima is long u)
                r[u] = r.GetValueOrDefault(u) + 1;
        }

        return r;
    }

    public static IReadOnlyList<AmostraCaptura> AmostrasDeCaptura(IEnumerable<Sessao> sessoes)
    {
        var porChave = new Dictionary<(string, long), AmostraCaptura>();
        foreach (var s in sessoes)
        {
            if (CapturasPorBola(s) is not { } capturas)
                continue;
            foreach (var (chave, q) in s.Bolas)
            {
                if (!(q > 0) || IdBola(chave) is not long bolaId)
                    continue;
                var a = porChave.GetValueOrDefault((s.HuntSlug, bolaId)) ?? new AmostraCaptura(s.HuntSlug, bolaId, 0, 0);
                porChave[(s.HuntSlug, bolaId)] = a with
                {
                    Arremessos = a.Arremessos + q,
                    Capturas = a.Capturas + capturas.GetValueOrDefault(bolaId),
                };
            }
        }

        return porChave.Values
            .OrderBy(a => a.HuntSlug, StringComparer.Ordinal)
            .ThenBy(a => a.BolaId)
            .ToList();
    }

    public static IntervaloConfianca? IntervaloWilson(double capturas, double arremessos)
    {
        if (arremessos <= 0)
            return null;
        var p = capturas / arremessos;
        var z2 = Z95 * Z95;
        var den = 1 + z2 / arremessos;
        var centro = (p + z2 / (2 * arremessos)) / den;
        var margem = Z95 * Math.Sqrt(p * (1 - p) / arremessos + z2 / (4 * arremessos * arremessos)) / den;
        return new IntervaloConfianca(Math.Max(0, centro - margem), Math.Min(1, centro + margem));
    }

    public static FatorCaptura FatorGlobalCaptura(IReadOnlyList<AmostraCaptura> amostras, Func<string, long, double?> formulaDe)
    {
        var capturas = 0;
        double esperadas = 0;
        foreach (var a in amostras)
        {
            if (formulaDe(a.HuntSlug, a.BolaId) is not double p || !(p > 0) || p >= 1)
                continue;
            capturas += a.Capturas;
            esperadas += a.Arremessos * p;
        }

        if (esperadas <= 0)
            return new FatorCaptura(1, capturas, esperadas);
        return new FatorCaptura((capturas + CapturasPrior) / (esperadas + CapturasPrior), capturas, esperadas);
    }

    public static ChanceCalibrada CalibrarChance(double? formula, ContagemCaptura? amostra, double fatorGlobal)
    {
        var arremessos = amostra?.Arremessos ?? 0;
        var capturas = amostra?.Capturas ?? 0;
        double? medida = arremessos > 0 ? (double)capturas / arremessos : null;
        var intervalo = IntervaloWilson(capturas, arremessos);
        var semCalibracao = new ChanceCalibrada(formula, medida, intervalo, null, arremessos, capturas);
        if (formula is double garantida && garantida >= 1)
            return semCalibracao with { Calibrada = 1 };
        if (formula is not double f || !(f > 0))
            return semCalibracao with { Calibrada = medida };
        var prior = Math.Min(1, f * fatorGlobal);
        return semCalibracao with { Calibrada = (capturas + CapturasPrior) / (arremessos + CapturasPrior / prior) };
    }
}
