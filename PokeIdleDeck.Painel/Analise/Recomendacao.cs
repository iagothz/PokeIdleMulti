using PokeIdleDeck.Painel.Apresentacao;

namespace PokeIdleDeck.Painel.Analise;

public enum Confianca
{
    Alta,
    Media,
    Baixa,
}

public sealed record Estimativa(ValoresRanking Valores, Confianca Confianca, double PesoProjecao, double? Divergencia, double MsMedido);

public sealed record RecomendacaoHunt(
    LinhaRanking Melhor,
    Estimativa Estimativa,
    LinhaRanking? Atual,
    Estimativa? EstimativaAtual,
    double? Ganho,
    bool Vale,
    bool JaEsta,
    IReadOnlyList<string> Motivos);

public static class Recomendacoes
{
    private const double MsHora = 3_600_000;
    public const double MeiaVidaProjecaoMs = 2 * MsHora;
    public const double AmostraConfiancaAltaMs = 2 * MsHora;
    public const double DivergenciaAlta = 0.15;
    public const double DivergenciaMedia = 0.3;

    private static double Misturar(double a, double b, double peso) => a * peso + b * (1 - peso);

    private static ValoresRanking MisturarValores(ValoresRanking proj, ValoresRanking sim, double peso) => new(
        Misturar(proj.XpH, sim.XpH, peso),
        Misturar(proj.XpTimeH, sim.XpTimeH, peso),
        Misturar(proj.GoldH, sim.GoldH, peso),
        proj.LucroH is double a && sim.LucroH is double b ? Misturar(a, b, peso) : sim.LucroH ?? proj.LucroH);

    public static Estimativa Estimar(LinhaRanking l, bool comBonus = true, Criterio criterio = Criterio.Xp)
    {
        var sim = Ranking.ValoresDaLinha(l, comBonus, BaseRanking.Simulacao);
        double msMedido = l.Medido?.MsAtivo ?? 0;
        if (l.Projecao is not { } p)
            return new Estimativa(sim, l.Fonte == Fonte.Real ? Confianca.Media : Confianca.Baixa, 0, null, msMedido);
        var proj = comBonus ? p.ComBonus : p.Cru;
        double ms = p.MsAtivo;
        var peso = ms / (ms + MeiaVidaProjecaoMs);
        var a = Ranking.Valor(proj, criterio);
        var b = Ranking.Valor(sim, criterio);
        var baseDiv = Math.Max(Math.Abs(a), Math.Abs(b));
        var divergencia = baseDiv > 0 ? Math.Abs(a - b) / baseDiv : 0;
        var confianca = ms >= AmostraConfiancaAltaMs && divergencia <= DivergenciaAlta
            ? Confianca.Alta
            : divergencia <= DivergenciaMedia ? Confianca.Media : Confianca.Baixa;
        return new Estimativa(MisturarValores(proj, sim, peso), confianca, peso, divergencia, Math.Max(msMedido, ms));
    }

    public static double ValorEstimado(LinhaRanking l, Criterio criterio, bool comBonus = true) =>
        Ranking.Valor(Estimar(l, comBonus, criterio).Valores, criterio);

    private static List<string> MotivosDe(LinhaRanking l, Estimativa e, Criterio criterio)
    {
        var motivos = new List<string>();
        if (l.Simulacao?.AcoesPorAbate is double golpes)
            motivos.Add(golpes <= 1.5 ? "mata em 1 golpe" : $"{Formatar.AteUmaCasa(golpes)} golpes por abate");
        if (l.Tipo.Classificacao == Classificacao.Vantagem)
            motivos.Add("vantagem de tipo");
        if (e.MsMedido > 0)
        {
            var horas = e.MsMedido / MsHora;
            motivos.Add(horas >= 1 ? $"{Formatar.AteUmaCasa(horas)}h medidas nela" : $"{Js.Round(e.MsMedido / 60_000)} min medidos nela");
        }
        else
            motivos.Add("ainda sem histórico, só simulação");
        if (e.Divergencia is double d)
            motivos.Add(d <= DivergenciaAlta ? "histórico e simulação concordam" : $"histórico e simulação diferem {Js.Round(d * 100)}%");
        if (criterio == Criterio.Xp && l.LucroH < 0)
            motivos.Add("dá prejuízo em gold");
        return motivos;
    }

    public static RecomendacaoHunt? Recomendar(IReadOnlyList<LinhaRanking> linhas, string? huntAtual, Criterio criterio, double? nivelTreinador, double margem, bool comBonus = true)
    {
        (LinhaRanking Linha, Estimativa Est, double V)? melhor = null;
        foreach (var linha in linhas.Where(l => nivelTreinador is not double n || l.Nivel <= n))
        {
            var est = Estimar(linha, comBonus, criterio);
            var v = Ranking.Valor(est.Valores, criterio);
            if (melhor is null || v > melhor.Value.V)
                melhor = (linha, est, v);
        }
        if (melhor is not { } m)
            return null;
        var atual = linhas.FirstOrDefault(l => l.Slug == huntAtual);
        var estAtual = atual is null ? null : Estimar(atual, comBonus, criterio);
        double? vAtual = estAtual is null ? null : Ranking.Valor(estAtual.Valores, criterio);
        var jaEsta = atual?.Slug == m.Linha.Slug;
        double? ganho = vAtual > 0 ? m.V / vAtual - 1 : null;
        return new RecomendacaoHunt(m.Linha, m.Est, atual, estAtual, ganho, !jaEsta && (ganho is null || ganho > margem), jaEsta, MotivosDe(m.Linha, m.Est, criterio));
    }
}
