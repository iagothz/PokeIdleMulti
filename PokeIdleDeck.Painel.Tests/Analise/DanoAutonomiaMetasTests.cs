using PokeIdleDeck.Painel.Analise;
using PokeIdleDeck.Painel.Dominio;

namespace PokeIdleDeck.Painel.Tests.Analise;

public class DanoAutonomiaMetasTests
{
    private const double Hora = 3_600_000;

    [Fact]
    public void Sem_amostra_suficiente_nao_conclui_nada()
    {
        var r = DanoRecebido.Avaliar(new ContadoresDano(DanoRecebido.AmostraMinimaGolpes - 1, DanoRecebido.AmostraMinimaGolpes - 1, 1000));
        Assert.False(r.Suficiente);
        Assert.False(r.Perigo);
    }

    [Fact]
    public void Com_amostra_calcula_fracao_super_efetiva_e_dano_medio()
    {
        Assert.Equal(new AvaliacaoDano(40, 0.25, 50, true, 0.25 >= DanoRecebido.FracaoPerigo), DanoRecebido.Avaliar(new ContadoresDano(40, 10, 2000)));
    }

    [Fact]
    public void Marca_perigo_quando_a_fracao_super_efetiva_passa_do_limite()
    {
        Assert.True(DanoRecebido.Avaliar(new ContadoresDano(20, 8, 0)).Perigo);
        var zero = DanoRecebido.Avaliar(new ContadoresDano(0, 0, 0));
        Assert.Equal((0d, 0d), (zero.FracaoSuperEfetivos, zero.DanoMedio));
    }

    private static string Nome(CategoriaConsumivel c, string id) => $"{c.ToString().ToLowerInvariant()}-{id}";

    private static Dictionary<string, int> C(params (string, int)[] i) => i.ToDictionary(x => x.Item1, x => x.Item2);

    private static Dictionary<string, long> E(params (string, long)[] i) => i.ToDictionary(x => x.Item1, x => x.Item2);

    [Fact]
    public void Estima_o_tempo_ate_acabar_cada_consumivel_e_aponta_o_primeiro_a_acabar()
    {
        var r = Autonomia.Calcular(new EntradaAutonomia(Hora, C(("11", 60)), C(("12", 4)), C(("1", 10)), E(("11", 30), ("12", 10)), E(("1", 5)), null, Nome));
        Assert.Equal(3, r.Linhas.Count);
        Assert.Equal((CategoriaConsumivel.Pocao, "11", 60d, 30L, (double?)(Hora / 2)), (r.Linhas[0].Categoria, r.Linhas[0].Id, r.Linhas[0].PorHora, r.Linhas[0].Estoque, r.Linhas[0].MsRestante));
        Assert.Equal((CategoriaConsumivel.Revive, "12", 4d, 10L, (double?)(2.5 * Hora)), (r.Linhas[1].Categoria, r.Linhas[1].Id, r.Linhas[1].PorHora, r.Linhas[1].Estoque, r.Linhas[1].MsRestante));
        Assert.Equal((CategoriaConsumivel.Bola, "1", 10d, 5L, (double?)(Hora / 2)), (r.Linhas[2].Categoria, r.Linhas[2].Id, r.Linhas[2].PorHora, r.Linhas[2].Estoque, r.Linhas[2].MsRestante));
        Assert.Equal((CategoriaConsumivel.Pocao, Autonomia.IdTotal, (double?)(Hora / 2)), (r.Limitante!.Categoria, r.Limitante.Id, r.Limitante.MsRestante));
    }

    [Fact]
    public void Bolas_nao_limitam_a_permanencia_na_hunt()
    {
        var r = Autonomia.Calcular(new EntradaAutonomia(Hora, C(("11", 10)), C(), C(("1", 100)), E(("11", 100)), E(("1", 1)), null, Nome));
        Assert.Equal(CategoriaConsumivel.Pocao, r.Limitante?.Categoria);
    }

    [Fact]
    public void Marca_como_medindo_enquanto_a_amostra_e_pequena()
    {
        var r = Autonomia.Calcular(new EntradaAutonomia(Autonomia.AmostraMinimaMs - 1, C(("11", 50)), C(("12", Autonomia.UsosMinimos - 1)), C(), E(("11", 10), ("12", 1)), E(), null, Nome));
        Assert.All(r.Linhas, l => Assert.True(!l.Suficiente && l.MsRestante is null));
        Assert.Null(r.Limitante);
    }

    [Fact]
    public void Exige_usos_minimos_por_item_mesmo_com_tempo_suficiente()
    {
        var r = Autonomia.Calcular(new EntradaAutonomia(Hora, C(("11", Autonomia.UsosMinimos - 1)), C(), C(), E(), E(), null, Nome));
        Assert.Equal((false, 0L, (double?)null), (r.Linhas[0].Suficiente, r.Linhas[0].Estoque, r.Linhas[0].MsRestante));
    }

    [Fact]
    public void Estoque_zerado_com_amostra_suficiente_da_zero_de_autonomia()
    {
        var r = Autonomia.Calcular(new EntradaAutonomia(Hora, C(("11", 10)), C(), C(), E(("11", 0)), E(), null, Nome));
        Assert.Equal(0, r.Limitante?.MsRestante);
    }

    [Fact]
    public void Soma_o_estoque_de_todas_as_pocoes_e_revives_que_o_auto_pode_usar()
    {
        var r = Autonomia.Calcular(new EntradaAutonomia(
            Hora, C(("21", 100)), C(("12", 4)), C(),
            E(("21", 0), ("22", 10_000), ("12", 0), ("13", 8), ("99", 50)), E(),
            new ReservasAuto(["21", "22"], ["12", "13"]), Nome));
        Assert.Equal(0, r.Linhas.First(l => l.Id == "21").MsRestante);
        Assert.Equal(2, r.Totais.Count);
        Assert.Equal((CategoriaConsumivel.Pocao, Autonomia.IdTotal, 100, 10_000L), (r.Totais[0].Categoria, r.Totais[0].Id, r.Totais[0].Usados, r.Totais[0].Estoque));
        Assert.Equal((CategoriaConsumivel.Revive, Autonomia.IdTotal, 4, 8L), (r.Totais[1].Categoria, r.Totais[1].Id, r.Totais[1].Usados, r.Totais[1].Estoque));
        Assert.Equal(100 * Hora, r.Totais[0].MsRestante);
        Assert.Equal((CategoriaConsumivel.Revive, (double?)(2 * Hora)), (r.Limitante!.Categoria, r.Limitante.MsRestante));
    }

    [Fact]
    public void Sem_consumo_medido_na_categoria_nao_ha_total_para_ela()
    {
        var r = Autonomia.Calcular(new EntradaAutonomia(Hora, C(("21", 10)), C(), C(), E(("21", 5), ("13", 8)), E(), new ReservasAuto(["21"], ["13"]), Nome));
        Assert.Equal([CategoriaConsumivel.Pocao], r.Totais.Select(t => t.Categoria));
    }

    private static string? CategoriaDe(string id) => id switch { "21" or "22" => "potion", "12" => "revive", "13" => "Revive", "5" => "berry", _ => null };

    private static AutomacaoJogo Auto(bool autoPotion, long[] potionIds, bool autoRevive, long[] reviveIds) =>
        new(false, false, false, [], autoRevive, reviveIds, autoPotion, potionIds, null, false, false);

    [Fact]
    public void Usa_as_listas_configuradas_no_auto_do_jogo()
    {
        var r = Autonomia.ReservasDoAuto(E(("21", 0), ("22", 10_000), ("12", 3)), Auto(true, [22, 21], true, [12]), CategoriaDe);
        Assert.Equal(["22", "21"], r.Pocao);
        Assert.Equal(["12"], r.Revive);
    }

    [Fact]
    public void Sem_lista_configurada_usa_todos_os_itens_da_categoria_no_estoque()
    {
        var r = Autonomia.ReservasDoAuto(E(("21", 0), ("22", 10_000), ("12", 3), ("13", 1), ("5", 9)), Auto(false, [], true, []), CategoriaDe);
        Assert.Equal(["21", "22"], r.Pocao);
        Assert.Equal(["12", "13"], r.Revive);
    }

    [Fact]
    public void Calcula_xp_restante_progresso_e_tempo_ate_o_proximo_nivel()
    {
        Assert.Equal(new PrevisaoNivel(10, 1500, 0.25, 2 * Hora), Metas.PrevisaoDeNivel(new ProgressoXp(9, 1500, 1000, 3000), 750));
    }

    [Fact]
    public void Com_ritmo_por_faixas_de_bonus_conta_o_vencimento_do_boost()
    {
        var ritmo = new RitmoXp(500, [new FaixaBonus(1, 2, 1), new FaixaBonus(double.PositiveInfinity, 1, 1)], QuemGanhaXp.XpTreinador);
        Assert.Equal(3 * Hora, Metas.PrevisaoDeNivel(new ProgressoXp(9, 1000, 1000, 3000), ritmo)?.MsAte);
    }

    [Fact]
    public void Sem_ritmo_positivo_nao_estima_o_tempo()
    {
        Assert.Null(Metas.PrevisaoDeNivel(new ProgressoXp(1, 0, 0, 10), 0)?.MsAte);
    }

    [Fact]
    public void Sem_os_campos_de_xp_nao_ha_previsao()
    {
        Assert.Null(Metas.PrevisaoDeNivel(new ProgressoXp(1, null, null, null), 100));
        Assert.Null(Metas.PrevisaoDeNivel(null, 100));
    }

    [Fact]
    public void Limita_o_progresso_entre_0_e_1_e_o_restante_a_zero()
    {
        var p = Metas.PrevisaoDeNivel(new ProgressoXp(5, 5000, 1000, 3000), 10)!;
        Assert.Equal((0d, 1d, (double?)0, (double?)6), (p.Faltam, p.Progresso, p.MsAte, p.NivelAlvo));
        var q = Metas.PrevisaoDeNivel(new ProgressoXp(null, 10, null, 20), 10)!;
        Assert.Equal(((double?)null, 0d), (q.NivelAlvo, q.Progresso));
    }
}
