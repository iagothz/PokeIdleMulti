using PokeIdleDeck.Painel.Analise;
using PokeIdleDeck.Painel.Dominio;

namespace PokeIdleDeck.Painel.Tests.Analise;

public class OportunidadesMercadoTests
{
    private const long Dia = 86_400_000;
    private const long Agora = 100 * Dia;
    private static readonly FichaMercado Ficha = PrecoJustoTests.Ficha;
    private int _seq;

    private static void Perto(double esperado, double atual, int casas = 6) =>
        Assert.True(Math.Abs(esperado - atual) < Math.Pow(10, -casas) / 2, $"esperado {esperado}, veio {atual}");

    private VendaMercado Venda(double preco, int especie = 212) =>
        new(Ficha with { EspecieId = especie }) { Chave = $"v{++_seq}", PokemonId = null, Preco = preco, Moeda = Moeda.Ouro, Em = Agora - Dia };

    private AnuncioMercado Anuncio(double preco, int especie = 212) =>
        new(Ficha with { EspecieId = especie }) { Id = $"a{++_seq}", Preco = preco, Moeda = Moeda.Ouro, Qtd = 1, VistoEm = Agora };

    private VendaMercado[] Vendas(params int[] especies) =>
        (especies.Length == 0 ? [212] : especies).SelectMany(e => Enumerable.Range(0, 5).Select(_ => Venda(100e6, e))).ToArray();

    [Fact]
    public void Margem_liquida_desconta_comissao_de_15_por_cento_e_diaria()
    {
        Assert.Equal(34_900_000, OportunidadesMercado.MargemLiquida(100_000_000, 50_000_000, 1));
    }

    [Fact]
    public void Pode_reanunciar_nivel_50_e_nota_3_5_ou_shiny_p5_lendario_mitico_em_qualquer_nivel()
    {
        Assert.False(OportunidadesMercado.PodeReanunciar(Ficha with { Nivel = 49, Nota = 4 }));
        Assert.True(OportunidadesMercado.PodeReanunciar(Ficha with { Nivel = 10, Nota = 1, Shiny = true }));
        Assert.True(OportunidadesMercado.PodeReanunciar(Ficha with { Nivel = 10, Nota = null, P5 = true }));
        Assert.False(OportunidadesMercado.PodeReanunciar(Ficha with { Nivel = 300, Nota = 3.4 }));
        Assert.True(OportunidadesMercado.PodeReanunciar(Ficha with { Nivel = 50, Nota = 3.5 }));
        Assert.False(OportunidadesMercado.PodeReanunciar(Ficha with { Nivel = 300, Nota = null }));
    }

    [Fact]
    public void Lista_so_ouro_qtd_1_fora_de_retencao_nao_meu_reanunciavel_e_com_margem_minima_ordenado_por_margem()
    {
        var boa = Anuncio(50e6, 1);
        var melhor = Anuncio(40e6, 2);
        var ativos = new[]
        {
            boa,
            melhor,
            Anuncio(40e6, 3) with { Moeda = Moeda.Outra },
            Anuncio(40e6, 4) with { Qtd = 2 },
            Anuncio(40e6, 5) with { RetidoAte = Agora + 60_000 },
            Anuncio(40e6, 6) with { Meu = true },
            Anuncio(40e6, 7) with { Nota = 3.0 },
            Anuncio(80e6, 8),
            Anuncio(45e6, 9) with { RetidoAte = Agora - 1 },
        };
        var r = OportunidadesMercado.Listar(ativos, Vendas(1, 2, 3, 4, 5, 6, 7, 8, 9), PreferenciasMercado.Padrao, Agora);
        Assert.Equal([40e6, 40e6 + 5e6, 50e6], r.Select(o => o.Anuncio.Preco));
        Assert.Equal(melhor, r[0].Anuncio);
        Assert.Equal(44_900_000, r[0].Margem);
        Perto(44_900_000 / 40e6 * 100, r[0].MargemPct);
        Assert.Equal(100e6, r[0].Preco.Valor);
        Assert.Equal(FontePreco.VendasEstrito, r[0].Preco.Fonte);
        Assert.Equal(5, r[0].Preco.Amostras);
    }

    [Fact]
    public void So_o_mais_barato_do_grupo_aparece_e_o_justo_para_no_proximo_concorrente()
    {
        var barato = Anuncio(30e6);
        var r = OportunidadesMercado.Listar([barato, Anuncio(60e6)], Vendas(), PreferenciasMercado.Padrao, Agora);
        var o = Assert.Single(r);
        Assert.Equal(barato, o.Anuncio);
        Assert.Equal(60e6, o.Preco.Teto);
        Assert.Equal(20_900_000, o.Margem, 3);
    }

    [Fact]
    public void Com_menos_de_5_vendas_comparaveis_o_padrao_nao_estima_por_vendas()
    {
        var r = OportunidadesMercado.Listar([Anuncio(30e6)], Vendas()[..4], PreferenciasMercado.Padrao, Agora);
        Assert.Empty(r);
    }

    [Fact]
    public void Nao_lista_anuncio_sem_preco_justo()
    {
        Assert.Empty(OportunidadesMercado.Listar([Anuncio(1e6)], Vendas()[..2], PreferenciasMercado.Padrao, Agora));
    }
}
