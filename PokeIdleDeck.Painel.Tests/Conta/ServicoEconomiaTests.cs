using PokeIdleDeck.Painel.Conta;
using PokeIdleDeck.Painel.Dominio;
using static PokeIdleDeck.Painel.Tests.Analise.Dados;
using EconomiaAnalise = PokeIdleDeck.Painel.Analise.Economia;

namespace PokeIdleDeck.Painel.Tests.Conta;

public class ServicoEconomiaTests
{
    private static readonly Hunt HuntGeodude = new("geodude", "Geodude", 6000, null, null, [new EspecieHunt(74, 4)]);

    private static readonly Bola[] BolasTeste =
    [
        new(1, "Poke Ball", null, 50, null, 1),
        new(2, "Great Ball", null, 300, null, 2),
    ];

    private static void Perto(double esperado, double atual, int casas) =>
        Assert.True(Math.Abs(esperado - atual) < Math.Pow(10, -casas) / 2, $"esperado {esperado}, obtido {atual}");

    [Fact]
    public void Junta_captura_shiny_pedras_e_ovo_shiny_no_ritmo_dado()
    {
        var e = ServicoEconomia.MontarEconomia(new EntradaEconomia(
            HuntGeodude,
            [HuntGeodude],
            Especies,
            BolasTeste,
            new Dictionary<string, long> { ["2"] = 10 },
            ParametrosCaptura.Padrao,
            0.001,
            600,
            RitmoProgresso.Sessao,
            new SessaoEconomia(3, 9, 12, 3_600_000),
            4));
        Assert.Equal([1L, 2L], e.Capturas[0].PorBola.Select(b => b.BolaId));
        Assert.Equal(new HashSet<long> { 2 }, e.BolasNoInventario);
        Assert.Equal(0.25, e.TaxaRealCaptura);
        Assert.Equal(new ShinyEconomia(1000, 1000.0 / 12 * 3_600_000), e.Shiny);
        Perto(600 * 0.005, e.PedrasH.First(p => p.Nome == "Rock Stone").PorHora, 10);
        var chance = EconomiaAnalise.ChanceFragmentoOvoShiny(HuntGeodude);
        Assert.Equal(new OvoShiny(chance, 4, 6, 6 / (600 * chance) * 3_600_000), e.OvoShiny);
    }

    [Fact]
    public void Sem_sessao_sem_shiny_e_abaixo_do_nivel_do_ovo_os_campos_ficam_vazios()
    {
        var e = ServicoEconomia.MontarEconomia(new EntradaEconomia(
            HuntGeodude with { Nivel = 10 },
            [HuntGeodude],
            Especies,
            BolasTeste,
            new Dictionary<string, long>(),
            ParametrosCaptura.Padrao,
            null,
            0,
            RitmoProgresso.Nenhum,
            null,
            0));
        Assert.Null(e.TaxaRealCaptura);
        Assert.Null(e.Shiny);
        Assert.Null(e.OvoShiny);
        Assert.All(e.PedrasH, p => Assert.Equal(0, p.PorHora));
    }

    [Fact]
    public void O_bonus_de_loot_aumenta_as_pedras_por_hora()
    {
        EconomiaHunt Com(double bonus) => ServicoEconomia.MontarEconomia(new EntradaEconomia(
            HuntGeodude, [HuntGeodude], Especies, BolasTeste, new Dictionary<string, long>(), ParametrosCaptura.Padrao,
            null, 600, RitmoProgresso.Sessao, null, 0, BonusLootPct: bonus));
        Assert.Equal(25, Com(25).BonusLootPct);
        Assert.All(Com(0).PedrasH.Zip(Com(25).PedrasH), p => Perto(p.First.PorHora * 1.25, p.Second.PorHora, 10));
        Assert.Equal(Com(0).OvoShiny, Com(25).OvoShiny);
    }

    private static EconomiaHunt ComLimite(long hoje, long restaMs) => ServicoEconomia.MontarEconomia(new EntradaEconomia(
        HuntGeodude, [HuntGeodude], Especies, BolasTeste, new Dictionary<string, long>(), ParametrosCaptura.Padrao, null,
        600_000, RitmoProgresso.Sessao, null, 0,
        new LimitesDoDia([new LimiteDrop(Drops.FragmentoOvoShinyId, hoje, 1000, 0.25)], restaMs), 0));

    [Fact]
    public void Tempo_ate_o_ovo_conta_so_a_parte_do_dia_em_que_o_fragmento_cai()
    {
        var chance = EconomiaAnalise.ChanceFragmentoOvoShiny(HuntGeodude);
        var semLimite = 10 / (600_000 * chance) * 3_600_000;
        Perto(semLimite / 0.25, ComLimite(900, 3_600_000).OvoShiny!.MsAte!.Value, 3);
        Perto(semLimite + 20 * 3_600_000, ComLimite(1000, 20 * 3_600_000).OvoShiny!.MsAte!.Value, 3);
        Assert.Equal(20 * 3_600_000, ComLimite(1000, 20 * 3_600_000).ZeraEmMs);
    }
}
