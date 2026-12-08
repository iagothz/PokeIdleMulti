namespace PokeIdleDeck.Painel.Dominio;

public static class Cadencia
{
    public const double PoderMinimo = 15;
    public const double Cooldown600Ms = 60_000;
    public const double CooldownMegaMs = 30_000;
    private const double PoderJoelho = 100;
    private const double SpeedJoelho = 120;
    private const double SpeedTetoPct = 7;
    private const double IntervaloGlobalMs = 900;
    private const double InvestidaMs = 2000;
    private const double IntervaloMinimoMs = 400;
    private const double ReducaoPorIvSpeedMs = 10;

    public static double ArredondarJs(double x) => Math.Floor(x + 0.5);

    public static double CooldownDoPoder(double poder)
    {
        var p = double.IsFinite(poder) && poder > PoderMinimo ? poder : PoderMinimo;
        var seg = p <= PoderJoelho
            ? 10 + (p - PoderMinimo) * 20 / (PoderJoelho - PoderMinimo)
            : 30 + (p - PoderJoelho) * 30 / (600 - PoderJoelho);
        return ArredondarJs(seg * 10) * 100;
    }

    private static double IvSpeed(double? iv)
    {
        var v = iv is double d && double.IsFinite(d) && d != 0 ? d : 1;
        return Math.Min(32, Math.Max(1, ArredondarJs(v)));
    }

    public static double DescontoDoSpeedPct(double speedBase, double? iv)
    {
        var s = Math.Max(0, double.IsFinite(speedBase) ? speedBase : 0);
        var potencial = Math.Min(SpeedTetoPct, s <= SpeedJoelho ? s / 20 : 6 + (s - SpeedJoelho) / 40);
        return potencial * (IvSpeed(iv) / 32);
    }

    public static double CooldownComSpeed(double cooldownMs, double speedBase, double? iv)
    {
        var b = Math.Max(0, double.IsFinite(cooldownMs) ? cooldownMs : 0);
        if (b <= 0)
            return b;
        return ArredondarJs(b * (1 - DescontoDoSpeedPct(speedBase, iv) / 100));
    }

    public static double IntervaloGlobal(double? iv) => Math.Max(IntervaloMinimoMs, IntervaloGlobalMs - ReducaoPorIvSpeedMs * IvSpeed(iv));

    public static double RecargaInvestida(double? iv) => Math.Max(IntervaloMinimoMs, InvestidaMs - ReducaoPorIvSpeedMs * IvSpeed(iv));
}
