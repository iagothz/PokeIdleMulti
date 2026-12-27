using PokeIdleDeck.Painel.Dominio;

namespace PokeIdleDeck.Painel.Analise;

public enum QuemGanhaXp
{
    XpTreinador,
    XpPokemon,
}

public sealed record RitmoXp(double XpHBase, IReadOnlyList<FaixaBonus> Faixas, QuemGanhaXp Quem);

public sealed record Eta(double Faltam, double? MsAte);

public sealed record PokemonTravado(PokemonJogador Pokemon, double NivelTreinadorNecessario, double FaltamXp, double? MsAte);

public sealed record ProgressoEvolucao(double NivelEvolucao, double FaltamXp, double Abates, double? MsAte);

public static class Progressao
{
    public const double FolgaNivelPokemon = 5;
    private const double MsHora = 3_600_000;
    private const double RefinoCustoBase = 500;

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

    public static IReadOnlyList<PokemonTravado> PokemonsTravados(IEnumerable<PokemonJogador> pokemons, double? nivelTreinador, double? xpTreinador, RitmoXp ritmo)
    {
        if (nivelTreinador is not double nivel)
            return [];
        var xpAtual = xpTreinador ?? XpTotalDoNivel(nivel);
        return pokemons
            .Where(p => p.Level is double l && l > nivel + FolgaNivelPokemon)
            .Select(p =>
            {
                var necessario = p.Level!.Value - FolgaNivelPokemon;
                var eta = EtaComBonus(xpAtual, necessario, ritmo);
                return new PokemonTravado(p, necessario, eta.Faltam, eta.MsAte);
            })
            .OrderBy(t => t.NivelTreinadorNecessario)
            .ToList();
    }

    public static ProgressoEvolucao? ProgressoEvolucao(PokemonJogador pokemon, double evolveLevel, int evolvesToId, double xpPorAbate, RitmoXp ritmo)
    {
        if (evolvesToId == 0 || !(evolveLevel > 0) || pokemon.Xp is not double xp)
            return null;
        if ((pokemon.Level ?? 0) >= evolveLevel)
            return null;
        var eta = EtaComBonus(xp, evolveLevel, ritmo);
        return new ProgressoEvolucao(evolveLevel, eta.Faltam, xpPorAbate > 0 ? Math.Ceiling(eta.Faltam / xpPorAbate) : 0, eta.MsAte);
    }

    public static (double Proximo, double Investido) CustoRefino(double pontos)
    {
        var n = double.IsFinite(pontos) ? Math.Max(0, Math.Floor(pontos)) : 0;
        return (RefinoCustoBase * (3 * n * n + 3 * n + 1), RefinoCustoBase * n * n * n);
    }
}

