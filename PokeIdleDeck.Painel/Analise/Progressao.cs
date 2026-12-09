namespace PokeIdleDeck.Painel.Analise;

public enum QuemGanhaXp
{
    XpTreinador,
    XpPokemon,
}

public sealed record RitmoXp(double XpHBase, IReadOnlyList<FaixaBonus> Faixas, QuemGanhaXp Quem);

public sealed record Eta(double Faltam, double? MsAte);

public static class Progressao
{
    private const double MsHora = 3_600_000;

    public static double XpTotalDoNivel(double nivel)
    {
        var l = double.IsFinite(nivel) ? Math.Floor(nivel) : 0;
        return l <= 1 ? 0 : Js.Round(50.0 / 3 * (l * l * l - 6 * l * l + 17 * l - 12));
    }

    public static int NivelDoXpTotal(double xp)
    {
        var baixo = 1;
        var alto = 2;
        while (XpTotalDoNivel(alto) <= xp)
            alto *= 2;
        while (alto - baixo > 1)
        {
            var meio = (baixo + alto) / 2;
            if (XpTotalDoNivel(meio) <= xp)
                baixo = meio;
            else
                alto = meio;
        }

        return baixo;
    }

    public static double XpDoNivelSeguinte(double nivel) => XpTotalDoNivel(nivel + 1) - XpTotalDoNivel(nivel);

    public static Eta EtaParaNivel(double xpAtual, double nivelAlvo, double xpPorHora)
    {
        var faltam = Math.Max(0, XpTotalDoNivel(nivelAlvo) - Math.Max(0, xpAtual));
        if (faltam == 0)
            return new Eta(0, 0);
        return new Eta(faltam, xpPorHora > 0 ? faltam / xpPorHora * MsHora : null);
    }

    public static double HorasParaGanhar(double xp, double xpHBase, IReadOnlyList<FaixaBonus> faixas, QuemGanhaXp quem, double inicioHoras = 0)
    {
        var falta = Math.Max(0, xp);
        var horas = inicioHoras;
        while (falta > 0)
        {
            var (faixa, restante) = Multiplicadores.FaixaEm(faixas, horas);
            var xpH = xpHBase * faixa.De(quem);
            if (!(xpH > 0))
                return double.PositiveInfinity;
            var ganho = xpH * restante;
            if (ganho >= falta)
                return horas + falta / xpH - inicioHoras;
            falta -= ganho;
            horas += restante;
        }

        return horas - inicioHoras;
    }

    private static double HorasComAtrasados(double xpAtual, double nivelAlvo, RitmoXp ritmo)
    {
        var xpFim = XpTotalDoNivel(nivelAlvo);
        var atrasados = ritmo.Faixas.FirstOrDefault(f => f.Atrasados is not null)?.Atrasados;
        if (ritmo.Quem != QuemGanhaXp.XpTreinador || atrasados is null)
            return HorasParaGanhar(xpFim - xpAtual, ritmo.XpHBase, ritmo.Faixas, ritmo.Quem);
        var limites = Atrasados.ViradasAtrasados(atrasados.Alvo, NivelDoXpTotal(xpAtual))
            .Select(XpTotalDoNivel)
            .Where(x => x > xpAtual && x < xpFim)
            .Append(xpFim);
        double horas = 0;
        var xp = xpAtual;
        foreach (var limite in limites)
        {
            var nivel = NivelDoXpTotal(xp);
            var faixas = ritmo.Faixas.Select(f => Multiplicadores.FaixaNoNivel(f, nivel)).ToList();
            horas += HorasParaGanhar(limite - xp, ritmo.XpHBase, faixas, ritmo.Quem, horas);
            if (!double.IsFinite(horas))
                return double.PositiveInfinity;
            xp = limite;
        }

        return horas;
    }

    public static Eta EtaComBonus(double xpAtual, double nivelAlvo, RitmoXp ritmo)
    {
        var faltam = Math.Max(0, XpTotalDoNivel(nivelAlvo) - Math.Max(0, xpAtual));
        if (faltam == 0)
            return new Eta(0, 0);
        var horas = HorasComAtrasados(Math.Max(0, xpAtual), nivelAlvo, ritmo);
        return new Eta(faltam, double.IsFinite(horas) ? horas * MsHora : null);
    }
}
