using PokeIdleDeck.Painel.Apresentacao;

namespace PokeIdleDeck.Painel.Tests.Apresentacao;

public class TonsTests
{
    private const double UmTerco = 1.0 / 3;
    private const double DoisTercos = 2.0 / 3;

    private static void Perto(double esperado, double? real, int casas) =>
        Assert.True(real.HasValue && Math.Abs(esperado - real.Value) < Math.Pow(10, -casas) / 2, $"esperado {esperado}, veio {real}");

    [Fact]
    public void Vermelho_em_0_branco_em_0_5_verde_em_1_continua_entre_eles()
    {
        Assert.Equal("rgb(255, 93, 93)", Tons.CorDaNota(0)?.ToString());
        Assert.Equal("rgb(241, 244, 248)", Tons.CorDaNota(0.5)?.ToString());
        Assert.Equal("rgb(52, 210, 123)", Tons.CorDaNota(1)?.ToString());
        Assert.Equal("rgb(248, 169, 171)", Tons.CorDaNota(0.25)?.ToString());
        Assert.Equal(Tons.CorDaNota(0), Tons.CorDaNota(-3));
        Assert.Equal(Tons.CorDaNota(1), Tons.CorDaNota(9));
        Assert.Null(Tons.CorDaNota(null));
    }

    [Fact]
    public void Categoria_da_nota_para_bordas_e_resumo()
    {
        Assert.Equal(Categoria.Bom, Tons.Categoria(0.9));
        Assert.Equal(Categoria.Neutro, Tons.Categoria(0.5));
        Assert.Equal(Categoria.Ruim, Tons.Categoria(0.1));
        Assert.Equal(Categoria.Apagado, Tons.Categoria(null));
    }

    [Fact]
    public void Sinal_negativo_0_zero_0_5_positivo_1()
    {
        Assert.Equal(0, Tons.NotaSinal(-1));
        Assert.Equal(0.5, Tons.NotaSinal(0));
        Assert.Equal(1, Tons.NotaSinal(100));
        Assert.Null(Tons.NotaSinal(null));
    }

    [Fact]
    public void Relativa_90_e_110_da_referencia_nos_tercos_continua_entre_eles()
    {
        Perto(DoisTercos, Tons.NotaRelativa(110, 100), 10);
        Perto(UmTerco, Tons.NotaRelativa(90, 100), 10);
        Perto(0.5, Tons.NotaRelativa(100, 100), 10);
        Assert.Equal(1, Tons.NotaRelativa(200, 100));
        Assert.Equal(0, Tons.NotaRelativa(10, 100));
        Assert.Equal(0.5, Tons.NotaRelativa(50, null));
    }

    [Fact]
    public void Autonomia_15_min_em_1_3_1_h_em_2_3_escala_logaritmica()
    {
        Perto(UmTerco, Tons.NotaAutonomia(15 * 60_000), 10);
        Perto(DoisTercos, Tons.NotaAutonomia(3_600_000), 10);
        Assert.Equal(1, Tons.NotaAutonomia(4 * 3_600_000));
        Assert.Equal(0, Tons.NotaAutonomia(60_000));
        Perto(0.5, Tons.NotaAutonomia(30 * 60_000), 10);
        Assert.Null(Tons.NotaAutonomia(null));
    }

    [Fact]
    public void Super_efetivos_15_em_2_3_30_em_1_3()
    {
        Assert.Equal(1, Tons.NotaSuperEfetivos(0));
        Perto(DoisTercos, Tons.NotaSuperEfetivos(0.15), 10);
        Perto(UmTerco, Tons.NotaSuperEfetivos(0.3), 10);
        Assert.Equal(0, Tons.NotaSuperEfetivos(0.6));
    }

    [Fact]
    public void Contagem_ruim_zero_verde_um_ja_vermelho_e_piora()
    {
        Assert.Equal(1, Tons.NotaContagem(0));
        Assert.True(Tons.NotaContagem(1) < UmTerco);
        Assert.True(Tons.NotaContagem(3) < Tons.NotaContagem(1));
    }

    [Fact]
    public void Golpes_por_abate_3_em_2_3_15_em_1_3()
    {
        Perto(DoisTercos, Tons.NotaGolpes(3), 10);
        Perto(UmTerco, Tons.NotaGolpes(15), 10);
        Assert.True(Tons.NotaGolpes(1) > DoisTercos);
        Assert.Equal(0, Tons.NotaGolpes(500));
    }

    [Fact]
    public void Resistencia_5_abates_em_2_3_1_em_1_3()
    {
        Perto(DoisTercos, Tons.NotaResistencia(50, 10), 10);
        Perto(UmTerco, Tons.NotaResistencia(10, 10), 10);
        Assert.Equal(1, Tons.NotaResistencia(1000, 10));
        Assert.Null(Tons.NotaResistencia(null, 10));
    }

    [Fact]
    public void Percentil_na_lista()
    {
        double[] todos = [10, 20, 30, 40];
        Assert.Equal(1, Tons.NotaPercentil(40, todos));
        Assert.Equal(0, Tons.NotaPercentil(10, todos));
        Perto(0.5, Tons.NotaPercentil(25, todos), 10);
        Assert.Equal(0.5, Tons.NotaPercentil(5, [5]));
    }

    [Fact]
    public void Vs_melhor_100_verde_cheio_90_em_2_3_50_em_1_3()
    {
        Assert.Equal(1, Tons.NotaVsMelhor(100, 100));
        Perto(DoisTercos, Tons.NotaVsMelhor(90, 100), 10);
        Perto(UmTerco, Tons.NotaVsMelhor(50, 100), 10);
        Assert.Equal(0, Tons.NotaVsMelhor(0, 100));
        Assert.Equal(0.5, Tons.NotaVsMelhor(10, 0));
    }

    [Fact]
    public void Estado_geral_do_botao()
    {
        Assert.Equal(1, Tons.NotaGeral(new EstadoGeral(100, null, 0, false)));
        Assert.Equal(0, Tons.NotaGeral(new EstadoGeral(-1, null, 0, false)));
        Assert.Equal(0, Tons.NotaGeral(new EstadoGeral(100, 60_000, 0, false)));
        Assert.Equal(0, Tons.NotaGeral(new EstadoGeral(100, null, 1, false)));
        Assert.Equal(0.5, Tons.NotaGeral(null));
    }

    private static readonly double[] Outras = [100, 200, 300, 400, 500, 600];

    [Fact]
    public void A_posicao_entre_as_hunts_possiveis_e_a_nota_base()
    {
        Assert.Equal(new NotaDinamica(1, 1, null), Tons.NotaDinamica(650, Outras, null));
        Assert.Equal(new NotaDinamica(0.5, 0.5, null), Tons.NotaDinamica(350, Outras, null));
        Assert.Equal(new NotaDinamica(0, 0, null), Tons.NotaDinamica(50, Outras, null));
    }

    [Fact]
    public void O_historico_desloca_a_nota_ate_um_terco_proporcional_a_diferenca()
    {
        Perto(0.5 + UmTerco, Tons.NotaDinamica(350, Outras, 350 / 1.1).Nota, 6);
        Perto(0.5 + UmTerco / 2, Tons.NotaDinamica(350, Outras, 350 / 1.05).Nota, 6);
        Perto(0.5 - UmTerco, Tons.NotaDinamica(350, Outras, 350 / 0.5).Nota, 6);
        Assert.Equal(1, Tons.NotaDinamica(650, Outras, 100).Nota);
    }

    [Fact]
    public void Sem_outras_hunts_parte_de_0_5_valor_negativo_e_0()
    {
        Perto(0.5 + UmTerco, Tons.NotaDinamica(110, [], 100).Nota, 6);
        Assert.Equal(new NotaDinamica(0.5, null, null), Tons.NotaDinamica(100, [], null));
        Assert.Equal(0, Tons.NotaDinamica(-5, [-100, -50], null).Nota);
    }
}
