using PokeIdleDeck.Painel.Dominio;
using PokeIdleDeck.Painel.Dominio.Sessao;

namespace PokeIdleDeck.Painel.Analise;

public sealed record AmostraCalibracao(double AbatesReais, double MsAtivo, double AbatesHSimulado);

public sealed record AmostraComponentes(double AbatesReais, double MsAtivo, double GolpesReais, double GolpesSimulados, double DeslocamentoMs, double EsperaMs, double Ondas);

public sealed record Componentes(double? FatorDano, double? DeslocamentoPorAbateS, double? EsperaPorOndaS, int Sessoes);

public sealed record AjustesCombate(
    double? MultDanoExtra = null,
    double? DeslocamentoPorAbateS = null,
    double? EsperaPorOndaS = null,
    Talvez<string?> TipoSazonal = default,
    bool? EscudoSazonal = null)
{
    public static AjustesCombate Nenhum { get; } = new();

    public ParametrosCombate Aplicar(ParametrosCombate p) => p with
    {
        MultDanoExtra = MultDanoExtra ?? p.MultDanoExtra,
        DeslocamentoPorAbateS = DeslocamentoPorAbateS ?? p.DeslocamentoPorAbateS,
        EsperaPorOndaS = EsperaPorOndaS ?? p.EsperaPorOndaS,
        TipoSazonal = TipoSazonal.Definido ? TipoSazonal.Valor : p.TipoSazonal,
        EscudoSazonal = EscudoSazonal ?? p.EscudoSazonal,
    };

    public AjustesCombate Com(AjustesCombate? outro) => outro is null
        ? this
        : new(
            outro.MultDanoExtra ?? MultDanoExtra,
            outro.DeslocamentoPorAbateS ?? DeslocamentoPorAbateS,
            outro.EsperaPorOndaS ?? EsperaPorOndaS,
            outro.TipoSazonal.Definido ? outro.TipoSazonal : TipoSazonal,
            outro.EscudoSazonal ?? EscudoSazonal);
}

public sealed record Calibracao(double Fator, int Sessoes, Componentes? Componentes = null, AjustesCombate? Ajustes = null);

public static class Calibracoes
{
    public const double AmostraCalibracaoMs = 5 * 60_000;
    private const double FatorMinimo = 0.05;
    private const double FatorMaximo = 20;

    public static Calibracao? Calibrar(IReadOnlyList<AmostraCalibracao> amostras)
    {
        var razoes = amostras
            .Where(a => a.MsAtivo >= AmostraCalibracaoMs && a.AbatesHSimulado > 0)
            .Select(a => a.AbatesReais / (a.MsAtivo / 3_600_000) / a.AbatesHSimulado)
            .ToList();
        return Taxas.Mediana(razoes) is double m ? new Calibracao(Math.Min(FatorMaximo, Math.Max(FatorMinimo, m)), razoes.Count) : null;
    }

    public static Componentes? CalibrarComponentes(IReadOnlyList<AmostraComponentes> amostras)
    {
        var validas = amostras.Where(a => a.MsAtivo >= AmostraCalibracaoMs && a.AbatesReais > 0).ToList();
        if (validas.Count == 0)
            return null;
        var danos = validas
            .Where(a => a.GolpesReais > 0 && a.GolpesSimulados > 0)
            .Select(a => a.GolpesSimulados / a.AbatesReais / (a.GolpesReais / a.AbatesReais))
            .ToList();
        var comFases = validas.Where(a => a.DeslocamentoMs + a.EsperaMs > 0).ToList();
        var abates = comFases.Sum(a => a.AbatesReais);
        var deslocamento = comFases.Sum(a => a.DeslocamentoMs);
        var comOndas = validas.Where(a => a.Ondas > 0).ToList();
        var ondas = comOndas.Sum(a => a.Ondas);
        var espera = comOndas.Sum(a => a.EsperaMs);
        return new Componentes(
            Taxas.Mediana(danos),
            deslocamento > 0 ? deslocamento / abates / 1000 : null,
            ondas > 0 ? espera / ondas / 1000 : null,
            validas.Count);
    }
}
