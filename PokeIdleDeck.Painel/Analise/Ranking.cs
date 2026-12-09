using PokeIdleDeck.Painel.Dominio;
using PokeIdleDeck.Painel.Dominio.Sessao;

namespace PokeIdleDeck.Painel.Analise;

public enum Fonte
{
    Real,
    RealPoucaAmostra,
    Simulado,
    Estimado,
    Teorico,
}

public enum Criterio
{
    Lucro,
    Xp,
}

public enum BaseRanking
{
    Simulacao,
    Medido,
    Projecao,
}

public sealed record ValoresRanking(double XpH, double XpTimeH, double GoldH, double? LucroH);

public sealed record ResumoSimulacao(double TAbateS, double AcoesPorAbate, double? SegundosParaDesmaiar);

public sealed record Medido(Fonte Fonte, int Sessoes, long MsAtivo, double AbatesH, ValoresRanking ComBonus, ValoresRanking Cru, IReadOnlyList<string>? DiaSazonalDiferente = null);

public sealed record ProjecaoLinha(int Sessoes, long MsAtivo, double MsEfetivo, int Reconstruidas, double AbatesH, ValoresRanking ComBonus, ValoresRanking Cru);

public sealed record LinhaRanking(
    string Slug,
    string Nome,
    double Nivel,
    string? Regiao,
    Fonte Fonte,
    int Sessoes,
    long MsAtivo,
    double XpH,
    double XpTimeH,
    ValoresRanking Cru,
    double GoldH,
    double? CustoH,
    double? LucroH,
    double AbatesH,
    AvaliacaoTipo Tipo,
    PokemonJogador? MelhorPokemon = null,
    ResumoSimulacao? Simulacao = null,
    IReadOnlyList<string>? DiaSazonalDiferente = null,
    Medido? Medido = null,
    ProjecaoLinha? Projecao = null)
{
    public ValoresRanking ComBonus => new(XpH, XpTimeH, GoldH, LucroH);
}

public sealed record EntradaRanking(
    IReadOnlyList<Hunt> Hunts,
    IReadOnlyList<Sessao> Sessoes,
    CatalogoEspecies Catalogo,
    IReadOnlyDictionary<string, IReadOnlyDictionary<string, double>> Tabela,
    PokemonJogador? Ativo,
    IReadOnlyList<PokemonJogador> Time,
    Precos Precos,
    double AmostraMinimaMs)
{
    public Multiplicadores? Multiplicadores { get; init; }
    public Func<Hunt, ResultadoSimulacao?>? Simular { get; init; }
    public Func<Hunt, ResultadoSimulacao?>? SimularCru { get; init; }
    public Calibracao? Calibracao { get; init; }
    public Talvez<string?> TipoSazonal { get; init; }
    public double? FatorBikeAtual { get; init; }
    public double? FatorXpTime { get; init; }
    public bool PreferirSimulacao { get; init; }
    public IReadOnlyDictionary<string, ProjecaoHunt>? Projecoes { get; init; }
}

public sealed record ResultadoRanking(IReadOnlyList<LinhaRanking> Linhas, double? FatorEficiencia, double? CustoPorAbate, Multiplicadores Multiplicadores, Calibracao? Calibracao);

public static class Ranking
{
    private const double MsHora = 3_600_000;

    private sealed record Real(Taxas Taxas, long MsAtivo, int Sessoes, double XpCruH, double GoldCruH, IReadOnlyList<string>? DiaSazonalDiferente);

    private static (IReadOnlyList<Sessao> Sessoes, IReadOnlyList<string>? Diferente) SessoesDoDia(IReadOnlyList<Sessao> sessoes, Talvez<string?> tipoSazonal, double amostraMinimaMs)
    {
        if (!tipoSazonal.Definido)
            return (sessoes, null);
        var tipo = tipoSazonal.Valor;
        var doDia = sessoes.Where(s => s.Sazonal is { } z && z.Tipo == tipo).ToList();
        var msDoDia = doDia.Sum(s => s.MsAtivo);
        if (doDia.Count > 0 && (msDoDia >= amostraMinimaMs || doDia.Count == sessoes.Count))
            return (doDia, null);
        var outros = sessoes
            .Select(s => s.Sazonal?.Tipo)
            .OfType<string>()
            .Where(t => t != tipo)
            .Distinct()
            .Order(StringComparer.Ordinal)
            .ToList();
        return (sessoes, outros.Count > 0 ? outros : null);
    }

    private static Dictionary<string, Real> Reais(EntradaRanking e, List<double> eficiencias, List<double> custosPorAbate)
    {
        var porHunt = e.Sessoes.GroupBy(s => s.HuntSlug).ToDictionary(g => g.Key, g => g.ToList());
        var reais = new Dictionary<string, Real>();
        foreach (var hunt in e.Hunts)
        {
            if (!porHunt.TryGetValue(hunt.Slug, out var todas) || todas.Count == 0)
                continue;
            var (sessoes, diferente) = SessoesDoDia(todas, e.TipoSazonal, e.AmostraMinimaMs);
            var ajustadas = e.FatorBikeAtual is double fb ? sessoes.Select(s => Bicicleta.AjustarSessaoABike(s, fb)).ToList() : sessoes;
            var total = Taxas.Agregar(ajustadas);
            var taxas = Taxas.De(total, e.Precos);
            var msMedido = sessoes.Sum(s => s.MsAtivo);
            double PorHora(double v) => total.MsAtivo > 0 ? v / total.MsAtivo * MsHora : 0;
            var ouroSemBonus = FormulasJogo.OuroPorAbate(hunt.Nivel, 0);
            var xpCru = ajustadas.Sum(s => s.Bonus is { XpPokemon: > 0 } b ? s.XpPokemon / b.XpPokemon : s.Abates * FormulasJogo.XpDoNivel(hunt.Nivel));
            var goldCru = ajustadas.Sum(s => s.Bonus is { } b ? s.Gold * ouroSemBonus / FormulasJogo.OuroPorAbate(hunt.Nivel, b.LootPct) : s.Gold);
            reais[hunt.Slug] = new Real(taxas, msMedido, total.Sessoes, PorHora(xpCru), PorHora(goldCru), diferente);
            if (msMedido >= e.AmostraMinimaMs)
            {
                eficiencias.Add(taxas.AbatesH / FormulasJogo.AbatesPorHoraTeorico(hunt));
                if (total.Abates > 0)
                    custosPorAbate.Add(taxas.CustoPorAbate);
            }
        }
        return reais;
    }

    public static ResultadoRanking Montar(EntradaRanking e)
    {
        var eficiencias = new List<double>();
        var custosPorAbate = new List<double>();
        var reais = Reais(e, eficiencias, custosPorAbate);
        var fator = Taxas.Mediana(eficiencias);
        var custoPorAbate = Taxas.Mediana(custosPorAbate);
        var tiposAtivo = DicasTipo.TiposDoPokemon(e.Ativo, e.Catalogo);
        var mult = e.Multiplicadores ?? Multiplicadores.Neutros;
        var fatorTime = e.FatorXpTime ?? 1;
        var linhas = e.Hunts.Select(h => Linha(e, h, reais.GetValueOrDefault(h.Slug), fator, custoPorAbate, tiposAtivo, mult, fatorTime)).ToList();
        return new ResultadoRanking(linhas, fator, custoPorAbate, mult, e.Calibracao);
    }

    private static LinhaRanking Linha(EntradaRanking e, Hunt hunt, Real? real, double? fator, double? custoPorAbate, TiposPokemon? tiposAtivo, Multiplicadores mult, double fatorTime)
    {
        var tipo = DicasTipo.AvaliarHunt(hunt, tiposAtivo, e.Catalogo, e.Tabela);
        var sugestao = DicasTipo.MelhorDoTime(hunt, e.Time, e.Catalogo, e.Tabela);
        var media = FormulasJogo.MediaPorAbate(hunt, mult.BonusLootPct);
        var mediaCru = FormulasJogo.MediaPorAbate(hunt, 0);
        var sim = e.Simular?.Invoke(hunt);
        var usarSimulacao = e.PreferirSimulacao && sim is not null;
        var nome = string.IsNullOrEmpty(hunt.Nome) ? hunt.Slug : hunt.Nome;
        var regiao = string.IsNullOrEmpty(hunt.Regiao) ? null : hunt.Regiao;

        Medido? medido = null;
        if (real is not null)
            medido = MedidoDe(real, media.Gold, mediaCru.Gold, mult, fatorTime, e.AmostraMinimaMs);

        var custoPorAbateHunt = real is not null && real.Taxas.AbatesH > 0 ? real.Taxas.CustoH / real.Taxas.AbatesH : custoPorAbate;
        ValoresRanking Valores(double abatesH, (double Xp, double Gold) m, double multXp)
        {
            var xpH = m.Xp * abatesH * multXp;
            var goldH = m.Gold * abatesH;
            return new ValoresRanking(xpH, xpH * fatorTime, goldH, custoPorAbateHunt is double c ? goldH - c * abatesH : null);
        }

        ProjecaoLinha? projecao = null;
        if (e.Projecoes?.GetValueOrDefault(hunt.Slug) is { } proj)
            projecao = new ProjecaoLinha(proj.Sessoes, proj.MsAtivo, proj.MsEfetivo, proj.Reconstruidas, proj.AbatesH,
                Valores(proj.AbatesH, media, mult.XpPokemon), Valores(proj.AbatesH, mediaCru, 1));

        if (real is not null && !usarSimulacao)
        {
            var m = medido!;
            return new LinhaRanking(hunt.Slug, nome, hunt.Nivel, regiao, m.Fonte, real.Sessoes, real.MsAtivo,
                m.ComBonus.XpH, m.ComBonus.XpTimeH, m.Cru, m.ComBonus.GoldH, real.Taxas.CustoH, m.ComBonus.LucroH, real.Taxas.AbatesH,
                tipo, sugestao?.Pokemon, null, real.DiaSazonalDiferente, medido, projecao);
        }

        var ajuste = e.Calibracao?.Fator ?? 1;
        var abatesH = sim is not null ? sim.AbatesH * ajuste : FormulasJogo.AbatesPorHoraTeorico(hunt) * (fator ?? 1);
        double? custoH = custoPorAbateHunt is double cpa ? cpa * abatesH : null;
        var gold = media.Gold * abatesH;
        var simCru = e.SimularCru?.Invoke(hunt);
        var abatesCru = simCru is not null ? simCru.AbatesH * ajuste : abatesH;
        var goldCru = mediaCru.Gold * abatesCru;
        var xp = media.Xp * abatesH * mult.XpPokemon;
        var cru = new ValoresRanking(mediaCru.Xp * abatesCru, mediaCru.Xp * abatesCru * fatorTime, goldCru,
            custoPorAbateHunt is double c2 ? goldCru - c2 * abatesCru : null);
        return new LinhaRanking(hunt.Slug, nome, hunt.Nivel, regiao,
            sim is not null ? Fonte.Simulado : fator is not null ? Fonte.Estimado : Fonte.Teorico,
            medido?.Sessoes ?? 0, medido?.MsAtivo ?? 0,
            xp, xp * fatorTime, cru, gold, custoH, custoH is double ch ? gold - ch : null, abatesH,
            tipo, sugestao?.Pokemon,
            sim is not null ? new ResumoSimulacao(sim.TAbateMedioS / ajuste, sim.AcoesPorAbateMedio, sim.SegundosParaDesmaiar) : null,
            null, medido, projecao);
    }

    private static Medido MedidoDe(Real real, double gold, double goldCruMedia, Multiplicadores mult, double fatorTime, double amostraMinimaMs)
    {
        var xpH = real.XpCruH * mult.XpPokemon;
        var goldH = goldCruMedia > 0 ? real.GoldCruH * gold / goldCruMedia : real.GoldCruH;
        var outros = real.Taxas.LucroLiquidoH - real.Taxas.GoldH;
        return new Medido(
            real.MsAtivo >= amostraMinimaMs ? Fonte.Real : Fonte.RealPoucaAmostra,
            real.Sessoes,
            real.MsAtivo,
            real.Taxas.AbatesH,
            new ValoresRanking(xpH, xpH * fatorTime, goldH, goldH + outros),
            new ValoresRanking(real.XpCruH, real.XpCruH * fatorTime, real.GoldCruH, real.GoldCruH + outros),
            real.DiaSazonalDiferente);
    }

    public static ValoresRanking ValoresDaLinha(LinhaRanking l, bool comBonus = true, BaseRanking @base = BaseRanking.Simulacao)
    {
        var (bonus, cru) = @base switch
        {
            BaseRanking.Medido when l.Medido is { } m => (m.ComBonus, m.Cru),
            BaseRanking.Projecao when l.Projecao is { } p => (p.ComBonus, p.Cru),
            _ => (l.ComBonus, l.Cru),
        };
        return comBonus ? bonus : cru;
    }

    public static double Valor(ValoresRanking v, Criterio criterio) => criterio == Criterio.Xp ? v.XpH : v.LucroH ?? v.GoldH;

    public static double ValorDaLinha(LinhaRanking l, Criterio criterio, bool comBonus = true, BaseRanking @base = BaseRanking.Simulacao) =>
        Valor(ValoresDaLinha(l, comBonus, @base), criterio);

    public static IReadOnlyList<LinhaRanking> Ordenar(IReadOnlyList<LinhaRanking> linhas, Criterio criterio, double? nivelMaximo = null, bool comBonus = true, BaseRanking @base = BaseRanking.Simulacao) =>
        linhas
            .Where(l => nivelMaximo is not double n || l.Nivel <= n)
            .OrderByDescending(l => ValorDaLinha(l, criterio, comBonus, @base))
            .ThenBy(l => (int)l.Fonte)
            .ThenBy(l => l.Nivel)
            .ToList();
}
