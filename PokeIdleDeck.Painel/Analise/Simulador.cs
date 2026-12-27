using PokeIdleDeck.Painel.Dominio;

namespace PokeIdleDeck.Painel.Analise;

public sealed record GolpeAlocavel(double Dano, double RecargaMs);

public sealed record ResultadoEspecie(int PokeId, string Nome, double Peso, double HpSelvagem, double Dps, double AcoesPorAbate, double TLutaS, double TAbateS, double DanoRecebidoPorSeg);

public sealed record ResultadoSimulacao(double AbatesH, double TAbateMedioS, double AcoesPorAbateMedio, double? SegundosParaDesmaiar, IReadOnlyList<ResultadoEspecie> PorEspecie);

public static class Simulador
{
    private const double PoderInvestida = 30;
    private const double PoderZ = 2800;
    private const double RecargaZMs = 60_000;
    private const double IntervaloSelvagemMs = 1400;
    private const double MultSazonal = 2;
    private const double MaxMobs = 16;

    private sealed record GolpeEfetivo(string Tipo, Categoria Categoria, double Poder, double RecargaMs, bool StabSempre = false);

    public static (double Dps, double AcoesPorSeg) AlocarDps(IReadOnlyList<GolpeAlocavel> golpes, double intervaloMs)
    {
        var capacidade = 1000 / Math.Max(1, intervaloMs);
        var dps = 0d;
        var acoesPorSeg = 0d;
        foreach (var g in golpes.OrderByDescending(g => g.Dano))
        {
            if (capacidade <= 0 || g.Dano <= 0)
                break;
            var taxa = Math.Min(1000 / Math.Max(1, g.RecargaMs), capacidade);
            dps += taxa * g.Dano;
            acoesPorSeg += taxa;
            capacidade -= taxa;
        }
        return (dps, acoesPorSeg);
    }

    private static List<GolpeEfetivo> GolpesDoAtacante(Atacante a)
    {
        var speedBase = a.Especie.Bases?.Speed ?? 0;
        var ivSpeed = a.Ivs.Valor("speed");
        var golpes = a.Especie.Golpes
            .Where(g => g.NivelAprende <= a.Nivel)
            .Select(g => new GolpeEfetivo(g.Tipo, g.Categoria, g.Poder, Cadencia.CooldownComSpeed(g.CooldownMs, speedBase, ivSpeed)))
            .ToList();
        if (!string.IsNullOrEmpty(a.TmElemental))
            golpes.Add(new GolpeEfetivo(a.TmElemental.ToUpperInvariant(), a.TmFisico == true ? Categoria.Physical : Categoria.Special, PoderZ, RecargaZMs));
        return golpes;
    }

    private static double MultiplicadorSazonal(ParametrosCombate p, IReadOnlyList<string> atacante, IReadOnlyList<string> defensor, bool atacanteSelvagem)
    {
        var tipo = p.TipoSazonal;
        if (string.IsNullOrEmpty(tipo))
            return 1;
        var protegido = p.EscudoSazonal;
        var ataca = atacante.Contains(tipo) && !(atacanteSelvagem && protegido) ? MultSazonal : 1;
        var apanha = defensor.Contains(tipo) && !(!atacanteSelvagem && protegido) ? MultSazonal * MultSazonal : 1;
        return ataca / apanha;
    }

    private static string TipoDaInvestida(IReadOnlyList<string> tipos, IReadOnlyList<string> defensor, IReadOnlyDictionary<string, IReadOnlyDictionary<string, double>> tabela)
    {
        var t1 = tipos.Count > 0 ? tipos[0] : null;
        var t2 = tipos.Count > 1 ? tipos[1] : null;
        if (!string.IsNullOrEmpty(t1) && Tipos.Efetividade(t1, defensor, tabela) == 0 && !string.IsNullOrEmpty(t2))
            return t2;
        return t1 ?? "NORMAL";
    }

    private static List<GolpeAlocavel> DanoDosGolpes(
        IReadOnlyList<GolpeEfetivo> golpes,
        GolpeEfetivo investida,
        double nivel,
        Bases atacanteStats,
        IReadOnlyList<string> atacanteTipos,
        Bases defensorStats,
        IReadOnlyList<string> defensorTipos,
        IReadOnlyDictionary<string, IReadOnlyDictionary<string, double>> tabela,
        ParametrosCombate p,
        double multDano) =>
        golpes.Append(investida).Select(g =>
        {
            var fisico = g.Categoria == Categoria.Physical;
            var ef = Combate.EfetividadeNaHunt(Tipos.Efetividade(g.Tipo, defensorTipos, tabela), p.AmpliacaoHunt);
            var dano = Combate.DanoMedio(new EntradaDano(
                nivel,
                g.Poder,
                fisico ? atacanteStats.Atk : atacanteStats.SpAtk,
                fisico ? defensorStats.Def : defensorStats.SpDef,
                g.StabSempre || atacanteTipos.Contains(g.Tipo),
                ef)) * multDano;
            return new GolpeAlocavel(dano, g.RecargaMs);
        }).ToList();

    public static ResultadoSimulacao? SimularHunt(Atacante a, Hunt hunt, CatalogoEspecies catalogo, IReadOnlyDictionary<string, IReadOnlyDictionary<string, double>> tabela, ParametrosCombate p)
    {
        if (a.Especie.Bases is not { } bases)
            return null;
        var meus = a.StatsProntos ?? Combate.StatsNoNivel(bases, a.Ivs, a.Nivel, a.Qualidade, a.Mult);
        var meuHp = a.HpCombate ?? Combate.HpDeCombate(meus.Hp);
        var ivSpeed = a.Ivs.Valor("speed");
        var intervalo = Cadencia.IntervaloGlobal(ivSpeed);
        var golpes = GolpesDoAtacante(a);
        var soma = hunt.Especies.Sum(e => Math.Max(0, e.Pontos));
        var totalPontos = soma == 0 || double.IsNaN(soma) ? 1 : soma;
        var porOnda = Math.Min(MaxMobs, totalPontos);
        var alvosAoe = a.TmAoe == true ? Math.Max(1, porOnda / 2) : 1;

        var porEspecie = new List<ResultadoEspecie>();
        foreach (var (pokeId, pontos) in hunt.Especies)
        {
            var esp = catalogo.Obter(pokeId);
            if (esp?.Bases is not { } basesSelvagem)
                continue;
            var st = Combate.StatsNoNivel(basesSelvagem, Ivs.De(Combate.IvMedio), hunt.Nivel, Combate.QualidadeMediaSelvagem, 1);
            var hp = Combate.HpDeCombate(st.Hp) * p.MultHpSelvagem;
            var investida = new GolpeEfetivo(TipoDaInvestida(a.Especie.Tipos, esp.Tipos, tabela), Categoria.Physical, PoderInvestida, Cadencia.RecargaInvestida(ivSpeed), true);
            var meusGolpes = DanoDosGolpes(golpes, investida, a.Nivel, meus, a.Especie.Tipos, st, esp.Tipos, tabela, p,
                p.MultDanoExtra * MultiplicadorSazonal(p, a.Especie.Tipos, esp.Tipos, false));
            var (dps, acoesPorSeg) = AlocarDps(meusGolpes, intervalo);
            if (dps <= 0)
                continue;
            var danoPorAcao = dps / acoesPorSeg;
            var acoesPorAbate = Math.Max(1, Math.Ceiling(hp / danoPorAcao));
            var tLutaS = acoesPorAbate / acoesPorSeg / alvosAoe;
            var tAbateS = tLutaS + p.DeslocamentoPorAbateS + p.EsperaPorOndaS / porOnda;

            var investidaSelvagem = new GolpeEfetivo(TipoDaInvestida(esp.Tipos, a.Especie.Tipos, tabela), Categoria.Physical, PoderInvestida, 2000, true);
            var golpesSelvagem = esp.Golpes.Select(g => new GolpeEfetivo(g.Tipo, g.Categoria, g.Poder, g.CooldownMs)).ToList();
            var recebidos = DanoDosGolpes(golpesSelvagem, investidaSelvagem, hunt.Nivel, st, esp.Tipos, meus, a.Especie.Tipos, tabela, p,
                p.MultDanoSelvagem * MultiplicadorSazonal(p, esp.Tipos, a.Especie.Tipos, true));
            porEspecie.Add(new ResultadoEspecie(pokeId, esp.Nome, Math.Max(0, pontos) / totalPontos, hp, dps, acoesPorAbate, tLutaS, tAbateS,
                AlocarDps(recebidos, IntervaloSelvagemMs).Dps));
        }
        if (porEspecie.Count == 0)
            return null;
        var somaPesos = porEspecie.Sum(e => e.Peso);
        var pesoTotal = somaPesos == 0 ? 1 : somaPesos;
        double Media(Func<ResultadoEspecie, double> f) => porEspecie.Sum(e => e.Peso * f(e)) / pesoTotal;
        var tAbateMedioS = Media(e => e.TAbateS);
        var recebidoMedio = Media(e => e.DanoRecebidoPorSeg);
        return new ResultadoSimulacao(3600 / tAbateMedioS, tAbateMedioS, Media(e => e.AcoesPorAbate), recebidoMedio > 0 ? meuHp / recebidoMedio : null, porEspecie);
    }
}
