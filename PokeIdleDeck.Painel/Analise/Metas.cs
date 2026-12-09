namespace PokeIdleDeck.Painel.Analise;

public sealed record ProgressoXp(double? Level, double? Xp, double? XpNivel, double? XpProximo);

public sealed record PrevisaoNivel(double? NivelAlvo, double Faltam, double Progresso, double? MsAte);

public static class Metas
{
    private const double MsHora = 3_600_000;

    public static PrevisaoNivel? PrevisaoDeNivel(ProgressoXp? p, double ritmo) =>
        Previsao(p, faltam => ritmo > 0 ? faltam / ritmo * MsHora : null);

    public static PrevisaoNivel? PrevisaoDeNivel(ProgressoXp? p, RitmoXp ritmo) =>
        Previsao(p, faltam => Progressao.HorasParaGanhar(faltam, ritmo.XpHBase, ritmo.Faixas, ritmo.Quem) is var h && double.IsFinite(h) ? h * MsHora : null);

    private static PrevisaoNivel? Previsao(ProgressoXp? p, Func<double, double?> msParaGanhar)
    {
        if (p is not { Xp: double xp, XpProximo: double proximo })
            return null;
        var faltam = Math.Max(0, proximo - xp);
        var faixa = p.XpNivel is double n ? proximo - n : 0;
        var progresso = faixa > 0 && p.XpNivel is double nivel ? Math.Min(1, Math.Max(0, (xp - nivel) / faixa)) : 0;
        return new PrevisaoNivel(p.Level + 1, faltam, progresso, msParaGanhar(faltam));
    }
}
