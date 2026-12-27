using PokeIdleDeck.Painel.Analise;
using PokeIdleDeck.Painel.Dominio;

namespace PokeIdleDeck.Painel.Tests.Analise;

public class PrecoJustoTests
{
    private const long Dia = 86_400_000;
    private const long Agora = 100 * Dia;
    private static readonly OpcoesPreco Opcoes = new(3, 14, Agora);
    private int _seq;

    internal static readonly FichaMercado Ficha = new()
    {
        EspecieId = 212,
        Nome = "Scizor",
        Forma = "",
        Nivel = 411,
        Nota = 3.7,
        IvTotal = 120,
        Qualidade = 1.8,
        Shiny = false,
        P5 = false,
        Refino = 0,
        Lendario = false,
        Mitico = false,
    };

    private VendaMercado Venda(double preco) =>
        new(Ficha) { Chave = $"v{++_seq}", PokemonId = null, Preco = preco, Moeda = Moeda.Ouro, Em = Agora - Dia };

    private AnuncioMercado Anuncio(double preco, string? id = null) =>
        new(Ficha) { Id = id ?? $"a{++_seq}", Preco = preco, Moeda = Moeda.Ouro, Qtd = 1, VistoEm = Agora };

    private AnuncioMercado Alvo => Anuncio(37_000_000, "alvo");

    private static void Igual(EstimativaPreco? r, double valor, FontePreco fonte, int amostras, params CriterioComparavel[] sem)
    {
        Assert.NotNull(r);
        Assert.Equal(valor, r.Valor);
        Assert.Equal(fonte, r.Fonte);
        Assert.Equal(amostras, r.Amostras);
        Assert.Equal(sem, r.SemCriterios);
    }

    [Fact]
    public void Mediana_de_impares_e_pares()
    {
        Assert.Equal(2, PrecoJusto.Mediana([1, 3, 2]));
        Assert.Equal(2.5, PrecoJusto.Mediana([1, 2, 3, 4]));
    }

    [Fact]
    public void Faixas_50_100_200_300_e_500()
    {
        Assert.NotEqual(PrecoJusto.FaixaDeNivel(99), PrecoJusto.FaixaDeNivel(100));
        Assert.Equal(PrecoJusto.FaixaDeNivel(300), PrecoJusto.FaixaDeNivel(411));
        Assert.NotEqual(PrecoJusto.FaixaDeNivel(499), PrecoJusto.FaixaDeNivel(500));
        Assert.Equal(PrecoJusto.FaixaDeNivel(99), PrecoJusto.FaixaDeNivel(50));
    }

    [Fact]
    public void Degrau_1_vendas_do_grupo_base_na_mesma_faixa_de_nivel_e_nota_meio_ponto()
    {
        var vendas = new[] { Venda(80e6), Venda(100e6), Venda(90e6) with { Nota = 3.3 }, Venda(10e6) with { Nivel = 100 } };
        Igual(PrecoJusto.Calcular(Alvo, vendas, [], Opcoes), 90e6, FontePreco.VendasEstrito, 3);
    }

    [Fact]
    public void Degrau_2_quando_o_estrito_tem_menos_de_3_mesma_faixa_nota_1_e_iv_livre()
    {
        var vendas = new[] { Venda(80e6), Venda(60e6) with { Nota = 4.5 }, Venda(70e6) with { IvTotal = 150 } };
        var r = PrecoJusto.Calcular(Alvo, vendas, [], Opcoes);
        Assert.NotNull(r);
        Assert.Equal(70e6, r.Valor);
        Assert.Equal(FontePreco.VendasGrupo, r.Fonte);
        Assert.Equal(3, r.Amostras);
    }

    [Fact]
    public void Degrau_2_nunca_mistura_faixas_de_nivel()
    {
        var vendas = new[] { Venda(80e6), Venda(300e6) with { Nivel = 558 }, Venda(595e6) with { Nivel = 1441 } };
        Assert.Null(PrecoJusto.Calcular(Alvo, vendas, [], Opcoes));
    }

    [Fact]
    public void Degrau_2_descarta_nota_a_mais_de_1_ponto()
    {
        var vendas = new[] { Venda(80e6), Venda(60e6) with { Nota = 4.5 }, Venda(70e6) with { Nota = 2.6 } };
        Assert.Null(PrecoJusto.Calcular(Alvo, vendas, [], Opcoes));
    }

    [Fact]
    public void Degrau_3_com_anuncios_ativos_sem_contar_o_proprio_anuncio()
    {
        var alvo = Alvo;
        var ativos = new[] { alvo, Anuncio(60e6), Anuncio(70e6), Anuncio(65e6), Anuncio(1e6) with { Nivel = 120 } };
        var r = PrecoJusto.Calcular(alvo, [Venda(80e6)], ativos, Opcoes);
        Assert.NotNull(r);
        Assert.Equal(60e6, r.Valor);
        Assert.Equal(FontePreco.Anuncios, r.Fonte);
        Assert.Equal(3, r.Amostras);
        Assert.Equal(60e6, r.Teto);
    }

    [Fact]
    public void Anuncio_comparavel_mais_barato_que_as_vendas_vira_o_teto_do_justo()
    {
        var alvo = Alvo;
        var ativos = new[] { alvo, Anuncio(50e6), Anuncio(35e6) with { Nota = 4.6, IvTotal = 150 }, Anuncio(45e6) };
        var r = PrecoJusto.Calcular(alvo, [Venda(100e6), Venda(100e6), Venda(100e6)], ativos, Opcoes);
        Assert.NotNull(r);
        Assert.Equal(35e6, r.Valor);
        Assert.Equal(35e6, r.Teto);
        Assert.Equal(FontePreco.VendasEstrito, r.Fonte);
        Assert.Equal(3, r.Amostras);
    }

    [Fact]
    public void Anuncio_de_outra_faixa_nota_longe_outro_refino_ou_o_proprio_nao_limitam()
    {
        var alvo = Alvo;
        var ativos = new[] { alvo, Anuncio(1e6) with { Nivel = 120 }, Anuncio(2e6) with { Nota = 2.5 }, Anuncio(3e6) with { Refino = 2 } };
        var r = PrecoJusto.Calcular(alvo, [Venda(100e6), Venda(100e6), Venda(100e6)], ativos, Opcoes);
        Assert.NotNull(r);
        Assert.Equal(100e6, r.Valor);
        Assert.Null(r.Teto);
    }

    [Fact]
    public void Anuncio_em_outra_moeda_ou_em_lote_nao_limita()
    {
        var ativos = new[] { Anuncio(1e6) with { Moeda = Moeda.Outra }, Anuncio(2e6) with { Qtd = 5 } };
        var r = PrecoJusto.Calcular(Alvo, [Venda(100e6), Venda(100e6), Venda(100e6)], ativos, Opcoes);
        Assert.NotNull(r);
        Assert.Equal(100e6, r.Valor);
        Assert.Null(r.Teto);
    }

    [Fact]
    public void Anuncio_mais_caro_que_a_mediana_nao_mexe_no_justo()
    {
        var r = PrecoJusto.Calcular(Alvo, [Venda(100e6), Venda(100e6), Venda(100e6)], [Anuncio(150e6)], Opcoes);
        Assert.NotNull(r);
        Assert.Equal(100e6, r.Valor);
        Assert.Null(r.Teto);
    }

    [Fact]
    public void Refino_diferente_ou_iv_a_mais_de_15_pontos_nao_e_comparavel()
    {
        var vendas = new[]
        {
            Venda(80e6) with { Refino = 5 },
            Venda(80e6) with { IvTotal = 136 },
            Venda(80e6) with { IvTotal = 104 },
            Venda(90e6) with { IvTotal = 135 },
            Venda(90e6) with { IvTotal = 105 },
        };
        var r = PrecoJusto.Calcular(Alvo, vendas, [], Opcoes);
        Assert.Equal(FontePreco.VendasGrupo, r?.Fonte);
        Assert.Equal(4, r?.Amostras);
        var s = PrecoJusto.Calcular(Alvo, [.. vendas, Venda(90e6)], [], Opcoes);
        Assert.Equal(FontePreco.VendasEstrito, s?.Fonte);
        Assert.Equal(3, s?.Amostras);
    }

    [Fact]
    public void Forma_especie_shiny_e_p5_separam_grupos()
    {
        var vendas = new[]
        {
            Venda(80e6) with { Forma = "mega" },
            Venda(80e6) with { EspecieId = 123 },
            Venda(80e6) with { Shiny = true },
            Venda(80e6) with { P5 = true },
        };
        Assert.Null(PrecoJusto.Calcular(Alvo, vendas, [], Opcoes with { AmostrasMinimas = 1 }));
    }

    [Fact]
    public void Vendas_mais_antigas_que_dias_vendas_sao_ignoradas()
    {
        var velhas = new[] { 80e6, 90e6, 100e6 }.Select(p => Venda(p) with { Em = Agora - 15 * Dia }).ToList();
        Assert.Null(PrecoJusto.Calcular(Alvo, velhas, [], Opcoes));
        Assert.Equal(90e6, PrecoJusto.Calcular(Alvo, velhas, [], Opcoes with { DiasVendas = 30 })?.Valor);
    }

    [Fact]
    public void Revendas_do_mesmo_pokemon_contam_uma_vez_pela_venda_mais_recente()
    {
        var vendas = new[]
        {
            Venda(109e6) with { PokemonId = "77", Em = Agora - 2 * Dia },
            Venda(200e6) with { PokemonId = "77", Em = Agora - Dia },
            Venda(29e6) with { PokemonId = "78" },
            Venda(90e6) with { PokemonId = "79" },
        };
        var r = PrecoJusto.Calcular(Alvo, vendas, [], Opcoes);
        Assert.Equal(90e6, r?.Valor);
        Assert.Equal(3, r?.Amostras);
    }

    [Fact]
    public void Sem_amostras_suficientes_em_nenhum_degrau_devolve_null()
    {
        Assert.Null(PrecoJusto.Calcular(Alvo, [Venda(80e6), Venda(90e6)], [Anuncio(1e6)], Opcoes));
    }

    [Fact]
    public void Criterio_nulo_nas_vendas_sai_da_comparacao_e_aparece_em_sem_criterios()
    {
        var vendas = new[] { 80e6, 90e6, 100e6 }.Select(p => Venda(p) with { IvTotal = null, Refino = null }).ToList();
        Igual(PrecoJusto.Calcular(Alvo, vendas, [], Opcoes), 90e6, FontePreco.VendasEstrito, 3, CriterioComparavel.Refino, CriterioComparavel.Iv);
    }
}
