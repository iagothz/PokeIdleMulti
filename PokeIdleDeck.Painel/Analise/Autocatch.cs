using System.Globalization;
using PokeIdleDeck.Painel.Dominio.Sessao;

namespace PokeIdleDeck.Painel.Analise;

public enum PendenciaAutocatch
{
    SemBolas,
    PoucasCapturas,
    SemVenda,
    SemTempo,
}

public enum FonteBolasPorCaptura
{
    Medido,
    Estimado,
}

public sealed record EntradaAutocatch(
    IReadOnlyList<Sessao> Sessoes,
    Func<long, double> PrecoBola,
    double XpPorAbate,
    double OuroPorAbate,
    double AbatesHSem,
    double? ChanceCalibrada,
    string? PokemonId = null);

public sealed record AmostraAutocatch(int Bolas, int Capturas, int CapturasVendidas, int AbatesComBola);

public sealed record GoldAutocatch(double VendasH, double BolasH, double AbatesPerdidosH, double LiquidoH);

public sealed record AnaliseAutocatch(
    AmostraAutocatch Amostra,
    double? BolasPorCaptura,
    FonteBolasPorCaptura? FonteBolasPorCaptura,
    double? BolasPorAbate,
    double CustoPorBola,
    double? ValorPorCaptura,
    double? SegundosExtrasPorAbate,
    double AbatesHSem,
    double AbatesHCom,
    GoldAutocatch? Gold,
    double DeltaXpH,
    IReadOnlyList<PendenciaAutocatch> Pendencias);

public static class Autocatch
{
    public const int CapturasMinimas = 3;
    public const int AbatesMinimosComBola = 50;

    private sealed record TrechoClassificado(Trecho Trecho, bool ComBola);

    private sealed record SomaBolas(int Bolas, double Custo, int Abates);

    private static List<TrechoClassificado> ClassificarTrechos(IReadOnlyList<Sessao> sessoes, string? pokemonId) =>
        sessoes.SelectMany(s =>
        {
            var bolas = (s.Consumo ?? []).Where(c => c.K == "bola").Select(c => c.T).ToList();
            return (s.Trechos ?? [])
                .Where(t => pokemonId is null || t.PokemonId == pokemonId)
                .Select(t => new TrechoClassificado(t, bolas.Any(b => b >= t.Inicio && b <= t.Fim)));
        }).ToList();

    private static double? SegundosExtras(IReadOnlyList<TrechoClassificado> classificados)
    {
        var com = classificados.Where(c => c.ComBola && c.Trecho.Abates > 0).Select(c => c.Trecho).ToList();
        var abatesCom = com.Sum(t => t.Abates);
        if (abatesCom < AbatesMinimosComBola)
            return null;
        if (CurvaNivel.Ajustar(classificados.Where(c => !c.ComBola).Select(c => c.Trecho).ToList()) is not { } curva)
            return null;
        var residuo = com.Sum(t =>
        {
            var previsto = curva.Ciclo.A + curva.Ciclo.B * ((double)t.GolpesDados / t.Abates);
            return t.MsAtivo / 1000.0 - previsto * t.Abates;
        });
        return Math.Max(0, residuo / abatesCom);
    }

    private static SomaBolas SomarBolas(IReadOnlyList<Sessao> sessoes, Func<long, double> precoBola)
    {
        var bolas = 0;
        double custo = 0;
        var abates = 0;
        foreach (var s in sessoes)
        {
            var daSessao = s.Bolas.Values.Sum();
            if (daSessao > 0)
                abates += s.Abates;
            bolas += daSessao;
            foreach (var (id, q) in s.Bolas)
            {
                if (long.TryParse(id, NumberStyles.Integer, CultureInfo.InvariantCulture, out var bolaId))
                    custo += q * precoBola(bolaId);
            }
        }

        return new SomaBolas(bolas, custo, abates);
    }

    private static List<PendenciaAutocatch> Pendencias(int bolas, bool medido, int vendas, double? extra)
    {
        var pendencias = new List<PendenciaAutocatch>();
        if (bolas == 0)
            pendencias.Add(PendenciaAutocatch.SemBolas);
        else if (!medido)
            pendencias.Add(PendenciaAutocatch.PoucasCapturas);
        if (vendas == 0)
            pendencias.Add(PendenciaAutocatch.SemVenda);
        if (extra is null)
            pendencias.Add(PendenciaAutocatch.SemTempo);
        return pendencias;
    }

    public static AnaliseAutocatch Analisar(EntradaAutocatch e)
    {
        var (bolas, custo, abates) = SomarBolas(e.Sessoes, e.PrecoBola);
        var capturas = e.Sessoes.Sum(s => s.Capturas);
        var vendas = e.Sessoes
            .SelectMany(s => s.Consumo ?? [])
            .Where(c => c.K == "captura" && (c.V ?? 0) > 0)
            .Select(c => c.V ?? 0)
            .ToList();
        var classificados = ClassificarTrechos(e.Sessoes, e.PokemonId);
        var extra = SegundosExtras(classificados);
        var medido = capturas >= CapturasMinimas && bolas > 0;
        double? calibrada = e.ChanceCalibrada is double cc && cc > 0 ? cc : null;
        double? bolasPorCaptura = calibrada is double cal ? 1 / cal : medido ? (double)bolas / capturas : null;
        var estimado = !medido && calibrada is not null;
        double? bolasPorAbate = bolas > 0 && abates > 0 ? (double)bolas / abates : null;
        double? valorPorCaptura = vendas.Count > 0 ? vendas.Sum() / vendas.Count : null;
        var custoPorBola = bolas > 0 ? custo / bolas : 0;
        var ciclo = e.AbatesHSem > 0 ? 3600 / e.AbatesHSem : 0;
        var abatesHCom = ciclo > 0 ? 3600 / (ciclo + (extra ?? 0)) : 0;
        var bolasH = bolasPorAbate is double bpa ? abatesHCom * bpa : 0;
        GoldAutocatch? gold = null;
        if (bolasPorCaptura is double bpc && valorPorCaptura is double vpc && bolasPorAbate is not null)
        {
            var vendasH = bolasH / bpc * vpc;
            var custoH = bolasH * custoPorBola;
            var abatesPerdidosH = (e.AbatesHSem - abatesHCom) * e.OuroPorAbate;
            gold = new GoldAutocatch(vendasH, custoH, abatesPerdidosH, vendasH - custoH - abatesPerdidosH);
        }

        return new AnaliseAutocatch(
            new AmostraAutocatch(bolas, capturas, vendas.Count, classificados.Where(c => c.ComBola).Sum(c => c.Trecho.Abates)),
            bolasPorCaptura,
            medido ? FonteBolasPorCaptura.Medido : estimado ? FonteBolasPorCaptura.Estimado : null,
            bolasPorAbate,
            custoPorBola,
            valorPorCaptura,
            extra,
            e.AbatesHSem,
            abatesHCom,
            gold,
            (abatesHCom - e.AbatesHSem) * e.XpPorAbate,
            Pendencias(bolas, medido, vendas.Count, extra));
    }
}
