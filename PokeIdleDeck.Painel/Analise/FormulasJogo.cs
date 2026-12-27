using PokeIdleDeck.Painel.Dominio;

namespace PokeIdleDeck.Painel.Analise;

public static class FormulasJogo
{
    private const double NivelAncora = 150;
    private const double XpAncora = 0.6 * NivelAncora * NivelAncora;
    private const double OuroKillNivel1 = 36;
    private const double OuroKillAncoraNivel = 5_000;
    private const double OuroKillAncora = 6_000;
    private const double NivelTetoOuro = 25_000;
    private const double FracaoBonusLoot = 0.15;
    private const double ExpoenteRenda = 0.3;
    private const double MsOnda = 2600;
    private const double MaxMobs = 16;
    private const double CdGolpeMs = 900;
    private const double MsDeslocMs = 600;
    private const double CdMovimentoMedioMs = 2000;

    private static readonly double ExpoenteOuroKill = Math.Log(OuroKillAncora / OuroKillNivel1) / Math.Log(OuroKillAncoraNivel);
    private static readonly double TetoOuroKill = Js.Round(OuroKillNivel1 * Math.Pow(NivelTetoOuro, ExpoenteOuroKill));

    public static double XpDoNivel(double n) =>
        n <= NivelAncora ? Math.Floor(6 * n * n / 10) + 8 : Js.Round(XpAncora * Math.Pow(n / NivelAncora, 1.25));

    public static double OuroPorKillDoNivel(double n) =>
        Math.Min(TetoOuroKill, Math.Max(1, Js.Round(OuroKillNivel1 * Math.Pow(Math.Max(1, Js.OuUm(n)), ExpoenteOuroKill))));

    public static double AlvoRendaPorKill(double nivel)
    {
        var n = Math.Max(1, Js.OuUm(nivel));
        var b = n <= NivelTetoOuro ? OuroPorKillDoNivel(n) : TetoOuroKill * Math.Pow(n / NivelTetoOuro, ExpoenteRenda);
        return Js.Round(b * (1 + FracaoBonusLoot));
    }

    public static double OuroPorAbate(double nivel, double bonusLootPct = 0)
    {
        var b = OuroPorKillDoNivel(nivel);
        var loot = Js.Round(Math.Max(0, AlvoRendaPorKill(nivel) - b) * (1 + Math.Max(0, bonusLootPct) / 100));
        return b + loot;
    }

    public static (double Xp, double Gold) MediaPorAbate(Hunt hunt, double bonusLootPct = 0) =>
        (XpDoNivel(hunt.Nivel), OuroPorAbate(hunt.Nivel, bonusLootPct));

    public static double AbatesPorHoraTeorico(Hunt hunt)
    {
        var pontos = Js.OuUm(hunt.Especies.Sum(e => e.Pontos));
        var porOnda = Math.Min(MaxMobs, pontos);
        var segPorOnda = (porOnda * (CdGolpeMs + MsDeslocMs + CdMovimentoMedioMs) + MsOnda) / 1000;
        return porOnda / segPorOnda * 3600;
    }
}
