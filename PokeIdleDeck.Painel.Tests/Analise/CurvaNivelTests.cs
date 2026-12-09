using PokeIdleDeck.Painel.Analise;
using PokeIdleDeck.Painel.Dominio.Sessao;

namespace PokeIdleDeck.Painel.Tests.Analise;

public class CurvaNivelTests
{
    private const double Hora = 3_600_000;
    private static readonly double Inf = double.PositiveInfinity;
    private static readonly FaixaBonus[] Neutra = [FaixaBonus.Neutra];

    private static double GolpesReais(double lv) => 1 + Math.Exp(3.6 - 0.015 * lv);

    private static double CicloReal(double g) => 2.9 + 0.65 * g;

    internal static Trecho NovoTrecho(double? lv, int abates = 100, int? golpes = null, long? ms = null, double xpPorAbate = 43_520, string? pokemonId = "9", string? tipo = "FIRE")
    {
        var nivel = lv ?? 0;
        var g = GolpesReais(nivel);
        return new Trecho(
            (long)(nivel * 1_000_000),
            (long)(nivel * 1_000_000) + 1,
            pokemonId,
            lv,
            Talvez<string?>.De(tipo),
            ms ?? (long)Js.Round(CicloReal(g) * abates * 1000),
            abates,
            golpes ?? (int)Js.Round(g * abates),
            0,
            xpPorAbate * abates,
            1_024 * abates,
            0,
            Fases.Zeradas);
    }

    private static List<Trecho> Faixa(int de, int ate) =>
        Enumerable.Range(de, ate - de + 1).Select(l => NovoTrecho(l)).ToList();

    private static Curva Real => CurvaNivel.Ajustar(Faixa(215, 310))!;

    private static Curva Plana => CurvaNivel.Ajustar(Faixa(215, 225).Select(t => t with { GolpesDados = 200, MsAtivo = 400_000 }).ToList())!;

    private const double XpHPlana = 3600.0 / 4 * 43_520;

    private static void Perto(double esperado, double atual, int casas) =>
        Assert.True(Math.Abs(esperado - atual) < Math.Pow(10, -casas) / 2, $"esperado {esperado}, obtido {atual}");

    private static double XpT(double n) => Progressao.XpTotalDoNivel(n);

    [Fact]
    public void Recupera_a_queda_exponencial_de_golpes_e_o_ciclo()
    {
        var c = Real;
        Perto(-0.015, c.Golpes.B, 3);
        Perto(3.6, c.Golpes.A, 1);
        Perto(2.9, c.Ciclo.A, 1);
        Perto(0.65, c.Ciclo.B, 1);
        Assert.True(c.Golpes.R2 > 0.95);
        Assert.Equal(new AmostraCurva(96, 9_600, 215, 310), c.Amostra);
        Assert.Equal(43_520, c.XpPorAbate);
        Assert.Equal(1_024, c.OuroPorAbate);
    }

    [Fact]
    public void Usa_xp_e_ouro_por_abate_do_trecho_mais_recente()
    {
        var trechos = Enumerable.Range(215, 8).Select(l => NovoTrecho(l, xpPorAbate: 29_013)).Concat(Faixa(223, 230)).ToList();
        Assert.Equal(43_520, CurvaNivel.Ajustar(trechos)?.XpPorAbate);
    }

    [Fact]
    public void Ignora_trechos_sem_nivel_ou_com_poucos_abates_e_exige_amostra_minima()
    {
        var poucos = Faixa(215, 215 + CurvaNivel.AmostraMinimaNiveis - 2);
        Assert.Null(CurvaNivel.Ajustar(poucos));
        var ruido = new[] { NovoTrecho(400, abates: 3), NovoTrecho(null) };
        Assert.Null(CurvaNivel.Ajustar(poucos.Concat(ruido).ToList()));
    }

    [Fact]
    public void Agrupa_trechos_do_mesmo_nivel_antes_de_ajustar()
    {
        Trecho Metade(int lv) => NovoTrecho(lv, abates: 50, golpes: (int)Js.Round(GolpesReais(lv) * 50));
        var c = CurvaNivel.Ajustar(Enumerable.Range(215, 11).SelectMany(l => new[] { Metade(l), Metade(l) }).ToList());
        Assert.Equal(11, c?.Amostra.Niveis);
    }

    [Fact]
    public void Sem_melhora_com_o_nivel_mantem_golpes_e_ciclo_constantes()
    {
        var c = Plana;
        Assert.Equal(0, c.Golpes.B);
        Assert.Equal(0, c.Ciclo.B);
        Perto(4, c.Ciclo.A, 5);
    }

    [Fact]
    public void Projeta_golpes_ritmo_e_tempo_acumulado_ate_os_proximos_niveis()
    {
        var p = CurvaNivel.Projetar(Real, new NivelXp(310, XpT(310)), null);
        Assert.Equal(310, p.Atual.Level);
        Perto(GolpesReais(310), p.Atual.GolpesPorAbate, 2);
        var abatesH = 3600 / CicloReal(GolpesReais(310));
        Perto(abatesH, p.Atual.AbatesH, 0);
        Perto(1, p.Atual.XpH / (abatesH * 43_520), 3);
        var prox = p.Linhas[0];
        Assert.Equal(311, prox.Level);
        Perto(1, prox.MsAte!.Value / (Progressao.XpDoNivelSeguinte(310) / p.Atual.XpH * Hora), 6);
        Assert.Equal(new double[] { 311, 315, 320, 330, 360, 410 }, p.Linhas.Select(l => l.Level));
        for (var i = 1; i < p.Linhas.Count; i++)
            Assert.True(p.Linhas[i].MsAte > p.Linhas[i - 1].MsAte);
    }

    [Fact]
    public void Calcula_o_teto_com_um_golpe_por_abate_e_a_fracao_ja_atingida()
    {
        var p = CurvaNivel.Projetar(Real, new NivelXp(310, XpT(310)), null);
        var teto = 3600 / CicloReal(1);
        Perto(teto, p.Teto.AbatesH, 0);
        Perto(1, p.Teto.GoldH / (teto * 1_024), 3);
        Perto(p.Atual.AbatesH / p.Teto.AbatesH, p.FracaoTeto, 5);
    }

    [Fact]
    public void Desconta_o_xp_ja_ganho_no_nivel_atual()
    {
        var meio = XpT(310) + Progressao.XpDoNivelSeguinte(310) / 2;
        var cheio = CurvaNivel.Projetar(Real, new NivelXp(310, XpT(310)), null);
        var metade = CurvaNivel.Projetar(Real, new NivelXp(310, meio), null);
        Perto(0.5, metade.Linhas[0].MsAte!.Value / cheio.Linhas[0].MsAte!.Value, 6);
    }

    [Fact]
    public void Para_no_limite_de_nivel_do_treinador_mais_5()
    {
        var p = CurvaNivel.Projetar(Real, new NivelXp(310, null), 318);
        Assert.Equal(318, p.LimiteNivel);
        Assert.Equal(new double[] { 311, 315, 318 }, p.Linhas.Select(l => l.Level));
    }

    [Fact]
    public void Com_bonus_que_vence_o_tempo_de_cada_nivel_conta_o_fim_do_bonus()
    {
        var sem = CurvaNivel.Projetar(Real, new NivelXp(310, XpT(310)), null);
        var comBoost = CurvaNivel.Projetar(Real, new NivelXp(310, XpT(310)), null, new BonusNoTempo(43_520, [new(1, 2, 2), new(Inf, 1, 1)]));
        Perto(1, (sem.Linhas[^1].MsAte!.Value - comBoost.Linhas[^1].MsAte!.Value) / Hora, 6);
        Perto(sem.Linhas[0].MsAte!.Value / 2, comBoost.Linhas[0].MsAte!.Value, 0);
    }

    [Fact]
    public void No_limite_nao_projeta_niveis()
    {
        Assert.Empty(CurvaNivel.Projetar(Real, new NivelXp(318, null), 318).Linhas);
    }

    [Fact]
    public void Eta_com_curva_plana_e_sem_trava_equivale_ao_ritmo_constante()
    {
        var r = CurvaNivel.EtaPelaCurva(Plana, new EstadoEta(QuemSobe.Pokemon, 312, new(400, XpT(400)), new(310, XpT(310)), 43_520, Neutra));
        var faltam = XpT(312) - XpT(310);
        Perto(1, r.MsAte!.Value / (faltam / XpHPlana * Hora), 6);
        Assert.Equal(faltam, r.Faltam);
    }

    [Fact]
    public void Eta_com_a_curva_subindo_chega_antes_do_ritmo_de_agora()
    {
        var r = CurvaNivel.EtaPelaCurva(Real, new EstadoEta(QuemSobe.Pokemon, 335, new(330, XpT(330)), new(310, XpT(310)), 43_520, Neutra));
        var agora = CurvaNivel.Projetar(Real, new NivelXp(310, null), null).Atual.XpH;
        var constante = (XpT(335) - XpT(310)) / agora * Hora;
        Assert.True(r.MsAte < constante);
    }

    [Fact]
    public void Eta_do_pokemon_travado_espera_o_treinador_subir()
    {
        var r = CurvaNivel.EtaPelaCurva(Plana, new EstadoEta(QuemSobe.Pokemon, 317, new(310, XpT(310)), new(315, XpT(315)), 43_520, Neutra));
        var treinadorAte312 = (XpT(312) - XpT(310)) / XpHPlana * Hora;
        Assert.True(r.MsAte >= treinadorAte312 - 1);
    }

    [Fact]
    public void Eta_do_treinador_usa_o_xp_do_treinador_e_a_razao_de_xp()
    {
        Eta ComBonus(double xpT, double xpP) =>
            CurvaNivel.EtaPelaCurva(Plana, new EstadoEta(QuemSobe.Treinador, 322, new(320, XpT(320)), new(320, XpT(320)), 43_520, [new(Inf, xpT, xpP)]));
        Perto(0.5, ComBonus(2, 1).MsAte!.Value / ComBonus(1, 1).MsAte!.Value, 6);
        Perto(1, ComBonus(1, 3).MsAte!.Value / ComBonus(1, 1).MsAte!.Value, 6);
    }

    [Fact]
    public void Eta_com_boost_que_vence_no_meio_fica_entre_com_e_sem_boost()
    {
        double Eta(FaixaBonus[] f) =>
            CurvaNivel.EtaPelaCurva(Plana, new EstadoEta(QuemSobe.Pokemon, 345, new(400, XpT(400)), new(320, XpT(320)), 43_520, f)).MsAte!.Value;
        var sem = Eta(Neutra);
        var sempre = Eta([new(Inf, 2, 2)]);
        var umaHora = Eta([new(1, 2, 2), new(Inf, 1, 1)]);
        Assert.True(Math.Abs(sempre - sem / 2) < 5);
        Assert.True(umaHora > sempre);
        Assert.True(umaHora < sem);
        Perto(1, (sem - umaHora) / Hora, 6);
    }

    [Fact]
    public void Eta_usa_o_xp_base_e_nao_o_medido_com_bonus()
    {
        var r = CurvaNivel.EtaPelaCurva(Plana, new EstadoEta(QuemSobe.Pokemon, 312, new(400, XpT(400)), new(310, XpT(310)), 43_520 / 2.0, Neutra));
        var faltam = XpT(312) - XpT(310);
        Perto(1, r.MsAte!.Value / (faltam / (XpHPlana / 2) * Hora), 6);
    }

    [Fact]
    public void Eta_com_alvo_ja_alcancado_da_zero()
    {
        var r = CurvaNivel.EtaPelaCurva(Plana, new EstadoEta(QuemSobe.Treinador, 300, new(320, XpT(320)), new(320, null), 43_520, Neutra));
        Assert.Equal(new Eta(0, 0), r);
    }

    [Fact]
    public void Eta_do_treinador_acompanha_os_atrasados_pelo_nivel_do_treinador()
    {
        var comAtrasados = CurvaNivel.EtaPelaCurva(Plana, new EstadoEta(QuemSobe.Treinador, 3002, new(2998, XpT(2998)), new(320, XpT(320)), 43_520,
            [new(Inf, 500, 500, new AtrasadosNaFaixa(5000, 500))])).MsAte!.Value;
        double Trecho(double de, double ate, double mult) => (XpT(ate) - XpT(de)) / (XpHPlana * mult) * Hora;
        Perto(1, comAtrasados / (Trecho(2998, 3000, 500) + Trecho(3000, 3002, 10)), 6);
    }

    [Fact]
    public void Resume_o_ajuste_para_o_log()
    {
        var r = CurvaNivel.Resumir(Real)!;
        Assert.Equal(96, r.Niveis);
        Assert.Equal(215, r.NivelMin);
        Assert.Equal(310, r.NivelMax);
        Perto(-0.015, r.GolpesB, 3);
        Perto(2.9, r.CicloA, 1);
        Perto(0.65, r.CicloB, 1);
        Assert.Equal(Js.Round(3600 / CicloReal(1)), r.TetoAbatesH);
        Assert.Null(CurvaNivel.Resumir(null));
    }

    [Fact]
    public void Junta_trechos_do_pokemon_e_do_dia_sazonal_sem_repetir_a_sessao_ao_vivo()
    {
        var s1 = Sessao.NovaSessao("sunkern", "Sunkern", 0);
        s1.Id = "a";
        s1.Trechos = [NovoTrecho(215), NovoTrecho(216, pokemonId: "7")];
        var s2 = Sessao.NovaSessao("sunkern", "Sunkern", 0);
        s2.Id = "b";
        s2.Trechos = [NovoTrecho(217, tipo: "WATER")];
        var outra = Sessao.NovaSessao("geodude", "Geodude", 0);
        outra.Id = "c";
        outra.Trechos = [NovoTrecho(218)];
        var vivo = Sessao.NovaSessao("sunkern", "Sunkern", 0);
        vivo.Id = "a";
        vivo.Trechos = [NovoTrecho(215), NovoTrecho(219)];
        var r = CurvaNivel.TrechosDaHunt([s1, s2, outra], vivo, "sunkern", "9", Talvez<string?>.De("FIRE"));
        Assert.Equal(new double?[] { 215, 219 }, r.Select(t => t.Level));
    }
}
