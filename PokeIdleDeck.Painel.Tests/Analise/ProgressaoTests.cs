using PokeIdleDeck.Painel.Analise;

namespace PokeIdleDeck.Painel.Tests.Analise;

public class ProgressaoTests
{
    private const double Hora = 3_600_000;
    private static readonly double Inf = double.PositiveInfinity;
    private static readonly FaixaBonus[] BoostDeUmaHora = [new(1, 3, 2), new(Inf, 1.5, 1.5)];

    private static RitmoXp Constante(double xpHBase) => new(xpHBase, [FaixaBonus.Neutra], QuemGanhaXp.XpTreinador);

    [Fact]
    public void Xp_total_acumulado_por_nivel_e_custo_de_um_nivel()
    {
        Assert.Equal(0, Progressao.XpTotalDoNivel(1));
        Assert.Equal(100, Progressao.XpTotalDoNivel(2));
        Assert.Equal(4200, Progressao.XpTotalDoNivel(8));
        Assert.Equal(Progressao.XpTotalDoNivel(8) - Progressao.XpTotalDoNivel(7), Progressao.XpDoNivelSeguinte(7));
        Assert.Equal(50 * (49 - 21 + 4), Progressao.XpDoNivelSeguinte(7));
        Assert.Equal(7, Progressao.NivelDoXpTotal(Progressao.XpTotalDoNivel(8) - 1));
    }

    [Fact]
    public void Xp_e_tempo_ate_um_nivel_alvo_no_ritmo_dado()
    {
        Assert.Equal(new Eta(4100, Hora), Progressao.EtaParaNivel(100, 8, 4100));
        Assert.Equal(new Eta(0, 0), Progressao.EtaParaNivel(5000, 8, 100));
        Assert.Equal(new Eta(4200, null), Progressao.EtaParaNivel(0, 8, 0));
    }

    [Fact]
    public void Sem_bonus_e_xp_dividido_pelo_ritmo()
    {
        Assert.Equal(5, Progressao.HorasParaGanhar(500, 100, [FaixaBonus.Neutra], QuemGanhaXp.XpPokemon));
    }

    [Fact]
    public void Usa_o_bonus_enquanto_ele_dura_e_o_ritmo_menor_depois()
    {
        Assert.Equal(0.5, Progressao.HorasParaGanhar(150, 100, BoostDeUmaHora, QuemGanhaXp.XpTreinador), 10);
        Assert.Equal(2, Progressao.HorasParaGanhar(450, 100, BoostDeUmaHora, QuemGanhaXp.XpTreinador), 10);
        Assert.Equal(2.666666, Progressao.HorasParaGanhar(450, 100, BoostDeUmaHora, QuemGanhaXp.XpPokemon), 5);
    }

    [Fact]
    public void Comecando_depois_do_vencimento_ignora_o_bonus()
    {
        Assert.Equal(1, Progressao.HorasParaGanhar(150, 100, BoostDeUmaHora, QuemGanhaXp.XpTreinador, 2), 10);
        Assert.Equal(2.5, Progressao.HorasParaGanhar(450, 100, BoostDeUmaHora, QuemGanhaXp.XpTreinador, 0.5), 10);
    }

    [Fact]
    public void Sem_ritmo_nao_chega()
    {
        Assert.Equal(Inf, Progressao.HorasParaGanhar(1, 0, BoostDeUmaHora, QuemGanhaXp.XpTreinador));
        Assert.Equal(0, Progressao.HorasParaGanhar(0, 0, BoostDeUmaHora, QuemGanhaXp.XpTreinador));
    }

    [Fact]
    public void Desconta_o_fim_do_boost_no_tempo_ate_o_nivel()
    {
        var faltam = Progressao.XpTotalDoNivel(8) - 100;
        var xpHBase = faltam / 10;
        var r = Progressao.EtaComBonus(100, 8, new RitmoXp(xpHBase, BoostDeUmaHora, QuemGanhaXp.XpTreinador));
        Assert.Equal(faltam, r.Faltam);
        Assert.Equal(1 + (faltam - 3 * xpHBase) / (1.5 * xpHBase), r.MsAte!.Value / Hora, 10);
    }

    [Fact]
    public void Sem_ritmo_da_null_e_alvo_alcancado_da_zero()
    {
        Assert.Equal(new Eta(4200, null), Progressao.EtaComBonus(0, 8, Constante(0)));
        Assert.Equal(new Eta(0, 0), Progressao.EtaComBonus(5000, 8, Constante(10)));
    }

    [Fact]
    public void Na_meta_do_treinador_os_Atrasados_caem_para_x10_no_3000_e_somem_no_alvo()
    {
        FaixaBonus[] faixas = [new(Inf, 750, 750, new AtrasadosNaFaixa(3002, 500))];
        const double XpHBase = 1_000_000;
        var r = Progressao.EtaComBonus(Progressao.XpTotalDoNivel(2998), 3004, new RitmoXp(XpHBase, faixas, QuemGanhaXp.XpTreinador));
        double Trecho(int de, int ate, double mult) => (Progressao.XpTotalDoNivel(ate) - Progressao.XpTotalDoNivel(de)) / (XpHBase * mult);
        var esperado = Trecho(2998, 3000, 750) + Trecho(3000, 3002, 15) + Trecho(3002, 3004, 1.5);
        Assert.Equal(esperado, r.MsAte!.Value / Hora, 8);
    }
}
