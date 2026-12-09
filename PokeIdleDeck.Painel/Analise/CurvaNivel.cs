using PokeIdleDeck.Painel.Dominio.Sessao;

namespace PokeIdleDeck.Painel.Analise;

public sealed record Reta(double A, double B, double R2);

public sealed record AmostraCurva(int Niveis, int Abates, double NivelMin, double NivelMax);

public sealed record Curva(Reta Golpes, Reta Ciclo, double XpPorAbate, double OuroPorAbate, AmostraCurva Amostra);

public sealed record RitmoNivel(double Level, double GolpesPorAbate, double AbatesH, double XpH, double GoldH);

public sealed record LinhaProjecao(double Level, double GolpesPorAbate, double AbatesH, double XpH, double GoldH, double? MsAte);

public sealed record TetoCurva(double AbatesH, double XpH, double GoldH);

public sealed record ProjecaoCurva(RitmoNivel Atual, IReadOnlyList<LinhaProjecao> Linhas, TetoCurva Teto, double FracaoTeto, double? LimiteNivel);

public sealed record BonusNoTempo(double XpBasePorAbate, IReadOnlyList<FaixaBonus> Faixas);

public sealed record NivelXp(double Nivel, double? Xp);

public enum QuemSobe
{
    Treinador,
    Pokemon,
}

public sealed record EstadoEta(QuemSobe Quem, double Alvo, NivelXp Treinador, NivelXp Pokemon, double XpBasePorAbate, IReadOnlyList<FaixaBonus> Faixas);

public sealed record ResumoCurva(int Niveis, double NivelMin, double NivelMax, double GolpesA, double GolpesB, double GolpesR2, double CicloA, double CicloB, double CicloR2, double TetoAbatesH);

public static class CurvaNivel
{
    public const int AmostraMinimaNiveis = 5;
    public const int AbatesMinimosPorNivel = 20;
    public static readonly IReadOnlyList<double> SaltosProjecao = [1, 5, 10, 20, 50, 100];
    private const double ExcessoMinimoGolpes = 0.01;
    private const double MsHora = 3_600_000;
    private const int MaxPassosEta = 200_000;

    private sealed record PontoNivel(double Level, int Abates, int Golpes, long Ms);

    private readonly record struct Par(double X, double Y, double W);

    private static List<PontoNivel> AgruparPorNivel(IEnumerable<Trecho> trechos) =>
        trechos
            .Where(t => t.Level is not null && t.Abates > 0 && t.MsAtivo > 0)
            .GroupBy(t => t.Level!.Value)
            .Select(g => new PontoNivel(g.Key, g.Sum(t => t.Abates), g.Sum(t => t.GolpesDados), g.Sum(t => t.MsAtivo)))
            .Where(p => p.Abates >= AbatesMinimosPorNivel)
            .OrderBy(p => p.Level)
            .ToList();

    private static double Somar(IReadOnlyList<Par> ps, Func<Par, double> f) => ps.Sum(p => p.W * f(p));

    private static Reta RetaPonderada(IReadOnlyList<Par> ps, bool negativa)
    {
        var w = Somar(ps, _ => 1);
        var mx = Somar(ps, p => p.X) / w;
        var my = Somar(ps, p => p.Y) / w;
        var sxx = Somar(ps, p => (p.X - mx) * (p.X - mx));
        var sxy = Somar(ps, p => (p.X - mx) * (p.Y - my));
        var b = sxx > 0 ? sxy / sxx : 0;
        if (negativa ? b >= 0 : b <= 0)
            return new Reta(my, 0, 0);
        var a = my - b * mx;
        var syy = Somar(ps, p => (p.Y - my) * (p.Y - my));
        var res = Somar(ps, p => (p.Y - a - b * p.X) * (p.Y - a - b * p.X));
        return new Reta(a, b, syy > 0 ? 1 - res / syy : 1);
    }

    private static Trecho? MaisRecente(IEnumerable<Trecho> trechos)
    {
        Trecho? m = null;
        foreach (var t in trechos.Where(t => t.Abates > 0))
        {
            if (m is null || t.Fim >= m.Fim)
                m = t;
        }

        return m;
    }

    public static Curva? Ajustar(IReadOnlyList<Trecho> trechos)
    {
        var pontos = AgruparPorNivel(trechos);
        var recente = MaisRecente(trechos);
        if (pontos.Count < AmostraMinimaNiveis || recente is null)
            return null;
        double GolpesDe(PontoNivel p) => (double)p.Golpes / p.Abates;
        var golpes = pontos.Select(p => new Par(p.Level, Math.Log(Math.Max(ExcessoMinimoGolpes, GolpesDe(p) - 1)), p.Abates)).ToList();
        var ciclos = pontos.Select(p => new Par(GolpesDe(p), p.Ms / 1000.0 / p.Abates, p.Abates)).ToList();
        return new Curva(
            RetaPonderada(golpes, true),
            RetaPonderada(ciclos, false),
            recente.XpPokemon / recente.Abates,
            recente.Gold / recente.Abates,
            new AmostraCurva(pontos.Count, pontos.Sum(p => p.Abates), pontos[0].Level, pontos[^1].Level));
    }

    private static double GolpesNoNivel(Curva c, double level) => 1 + Math.Exp(c.Golpes.A + c.Golpes.B * level);

    private static TetoCurva RitmoComGolpes(Curva c, double golpes)
    {
        var abatesH = 3600 / (c.Ciclo.A + c.Ciclo.B * golpes);
        return new TetoCurva(abatesH, abatesH * c.XpPorAbate, abatesH * c.OuroPorAbate);
    }

    public static RitmoNivel RitmoNoNivel(Curva c, double level)
    {
        var golpes = GolpesNoNivel(c, level);
        var r = RitmoComGolpes(c, golpes);
        return new RitmoNivel(level, golpes, r.AbatesH, r.XpH, r.GoldH);
    }

    private static List<double> NiveisAlvo(double nivel, double? limite)
    {
        var alvos = SaltosProjecao.Select(s => nivel + s).Where(l => limite is null || l <= limite).ToList();
        if (limite is double lim && lim > nivel && !alvos.Contains(lim))
            alvos.Add(lim);
        return alvos;
    }

    private static double HorasNoNivel(Curva c, double lv, double falta, BonusNoTempo? bonus, double desde)
    {
        var r = RitmoNoNivel(c, lv);
        if (bonus is null)
            return r.XpH > 0 ? falta / r.XpH : double.PositiveInfinity;
        return Progressao.HorasParaGanhar(falta, r.AbatesH * bonus.XpBasePorAbate, bonus.Faixas, QuemGanhaXp.XpPokemon, desde);
    }

    public static ProjecaoCurva Projetar(Curva c, NivelXp pokemon, double? limiteNivel, BonusNoTempo? bonus = null)
    {
        var atual = RitmoNoNivel(c, pokemon.Nivel);
        var jaGanho = Math.Max(0, (pokemon.Xp ?? Progressao.XpTotalDoNivel(pokemon.Nivel)) - Progressao.XpTotalDoNivel(pokemon.Nivel));
        var alvos = NiveisAlvo(pokemon.Nivel, limiteNivel);
        var linhas = new List<LinhaProjecao>();
        double horas = 0;
        for (double lv = pokemon.Nivel, i = 0; i < alvos.Count; lv++)
        {
            var custo = Progressao.XpDoNivelSeguinte(lv);
            var falta = custo - (lv == pokemon.Nivel ? Math.Min(jaGanho, custo) : 0);
            horas += HorasNoNivel(c, lv, falta, bonus, horas);
            if (lv + 1 == alvos[(int)i])
            {
                var r = RitmoNoNivel(c, lv + 1);
                linhas.Add(new LinhaProjecao(r.Level, r.GolpesPorAbate, r.AbatesH, r.XpH, r.GoldH, double.IsFinite(horas) ? horas * MsHora : null));
                i++;
            }
        }

        var teto = RitmoComGolpes(c, 1);
        return new ProjecaoCurva(atual, linhas, teto, teto.AbatesH > 0 ? atual.AbatesH / teto.AbatesH : 0, limiteNivel);
    }

    private static double Arred(double v, int casas) => Js.Round(v * Math.Pow(10, casas)) / Math.Pow(10, casas);

    public static ResumoCurva? Resumir(Curva? c) =>
        c is null
            ? null
            : new ResumoCurva(
                c.Amostra.Niveis,
                c.Amostra.NivelMin,
                c.Amostra.NivelMax,
                Arred(c.Golpes.A, 4),
                Arred(c.Golpes.B, 5),
                Arred(c.Golpes.R2, 3),
                Arred(c.Ciclo.A, 3),
                Arred(c.Ciclo.B, 3),
                Arred(c.Ciclo.R2, 3),
                Js.Round(RitmoComGolpes(c, 1).AbatesH));

    public static List<Trecho> TrechosDaHunt(IEnumerable<Sessao> salvas, Sessao? aoVivo, string huntSlug, string pokemonId, Talvez<string?> tipoSazonal)
    {
        var sessoes = salvas.Where(s => s.Id != aoVivo?.Id).ToList();
        if (aoVivo is not null)
            sessoes.Add(aoVivo);
        return sessoes
            .Where(s => s.HuntSlug == huntSlug)
            .SelectMany(s => s.Trechos ?? [])
            .Where(t => t.PokemonId == pokemonId && (!tipoSazonal.Definido || t.TipoSazonal.Valor == tipoSazonal.Valor))
            .ToList();
    }

    private static double NivelDoXp(double nivel, double xp)
    {
        var n = nivel;
        while (xp >= Progressao.XpTotalDoNivel(n + 1))
            n++;
        return n;
    }

    public static Eta EtaPelaCurva(Curva c, EstadoEta e)
    {
        var xpT = Math.Max(e.Treinador.Xp ?? 0, Progressao.XpTotalDoNivel(e.Treinador.Nivel));
        var xpP = Math.Max(e.Pokemon.Xp ?? 0, Progressao.XpTotalDoNivel(e.Pokemon.Nivel));
        var nT = e.Treinador.Nivel;
        var nP = e.Pokemon.Nivel;
        var alvoXp = Progressao.XpTotalDoNivel(e.Alvo);
        double Atual() => e.Quem == QuemSobe.Treinador ? xpT : xpP;
        var faltam = Math.Max(0, alvoXp - Atual());
        if (faltam == 0)
            return new Eta(0, 0);
        double horas = 0;
        for (var passo = 0; passo < MaxPassosEta && Atual() < alvoXp; passo++)
        {
            var (daHora, restante) = Multiplicadores.FaixaEm(e.Faixas, horas);
            var faixa = Multiplicadores.FaixaNoNivel(daHora, nT);
            var xpHBase = RitmoNoNivel(c, nP).AbatesH * e.XpBasePorAbate;
            var xpHP = xpHBase * faixa.XpPokemon;
            var xpHT = xpHBase * faixa.XpTreinador;
            if (!(xpHP > 0) || !(xpHT > 0))
                return new Eta(faltam, null);
            var travado = nP >= nT + Progressao.FolgaNivelPokemon;
            var dtT = (Math.Min(Progressao.XpTotalDoNivel(nT + 1), e.Quem == QuemSobe.Treinador ? alvoXp : double.PositiveInfinity) - xpT) / xpHT;
            var dtP = travado
                ? double.PositiveInfinity
                : (Math.Min(Progressao.XpTotalDoNivel(nP + 1), e.Quem == QuemSobe.Pokemon ? alvoXp : double.PositiveInfinity) - xpP) / xpHP;
            var dt = Math.Max(0, Math.Min(Math.Min(dtT, dtP), restante));
            horas += dt;
            xpT += dt * xpHT;
            if (!travado)
                xpP += dt * xpHP;
            nT = NivelDoXp(nT, xpT + 1e-6);
            nP = Math.Min(NivelDoXp(nP, xpP + 1e-6), nT + Progressao.FolgaNivelPokemon);
        }

        return new Eta(faltam, Atual() >= alvoXp - 1e-6 ? horas * MsHora : null);
    }
}
