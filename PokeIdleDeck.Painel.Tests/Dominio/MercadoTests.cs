using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using PokeIdleDeck.Painel.Dominio;

namespace PokeIdleDeck.Painel.Tests.Dominio;

public class MercadoTests
{
    private const long Agora = 1_796_425_000_000;
    private static readonly string[] Nicks = ["jogador1", "jogador2", "jogador3", "jogador4", "jogador5", "jogador9"];

    private static JsonNode Vitrine() => Fixture.Json("mercado-vitrine.json");

    private static JsonNode Historico() => Fixture.Json("mercado-historico-global.json");

    private static RespostaVitrine LerVitrine(JsonNode dados, string? nick = null) =>
        Assert.IsType<RespostaVitrine>(LeituraMercado.LerRespostaMercado(dados, Agora, nick));

    private static RespostaHistoricoGlobal LerHistorico(JsonNode dados, long agora = Agora, string? nick = null) =>
        Assert.IsType<RespostaHistoricoGlobal>(LeituraMercado.LerRespostaMercado(dados, agora, nick));

    [Fact]
    public void Le_a_vitrine_em_ouro_com_ficha_preco_e_pagina()
    {
        var r = LerVitrine(Vitrine());
        Assert.Equal(1, r.Pagina);
        Assert.Equal(235, r.TotalPaginas);
        Assert.Equal(0, r.Invalidos);
        Assert.Equal(3, r.Linhas);
        Assert.Equal("baratos", r.Ordem);
        Assert.Equal(3, r.Anuncios.Count);
        var esperado = new AnuncioMercado
        {
            Id = "2649686",
            EspecieId = 416,
            Nome = "Vespiquen",
            Forma = "",
            Nivel = 207,
            Nota = 3.651,
            IvTotal = 120,
            Qualidade = 1.8,
            Shiny = false,
            P5 = false,
            Refino = 0,
            Lendario = false,
            Mitico = false,
            Preco = 32_000_000,
            Moeda = Moeda.Ouro,
            Qtd = 1,
            RetidoAte = 1796424893694,
            ExpiraEm = 1796511173694,
            Meu = false,
            VistoEm = Agora,
        };
        Assert.Equal(esperado, r.Anuncios[0]);
    }

    [Fact]
    public void Le_a_tabela_de_precos_com_instante_e_chave_estavel()
    {
        var a = LerHistorico(Historico());
        var b = LerHistorico(Historico().DeepClone(), Agora + 5);
        Assert.Equal(1, a.Pagina);
        Assert.True(a.TemMais);
        Assert.Equal(4, a.Seq);
        var v = a.Vendas[0];
        Assert.Equal("2787327", v.Chave);
        Assert.Equal(257, v.EspecieId);
        Assert.Equal(150, v.Nivel);
        Assert.Equal(37_400_000, v.Preco);
        Assert.Equal(Moeda.Ouro, v.Moeda);
        Assert.Equal(1796424847227, v.Em);
        Assert.Equal(123, v.IvTotal);
        Assert.False(a.Vendas[1].P5);
        Assert.Equal(a.Vendas.Select(x => x.Chave), b.Vendas.Select(x => x.Chave));
    }

    [Fact]
    public void Descarta_preco_invalido_e_moeda_de_gemas_e_conta_invalidos()
    {
        var h = Historico();
        h["linhas"]![0]!["bruto"] = 0;
        var r = LerHistorico(h);
        Assert.Equal(["2787321", "2787317"], r.Vendas.Select(x => x.Chave));
        Assert.All(r.Vendas, x => Assert.True(x.PokemonId is null || Regex.IsMatch(x.PokemonId, @"^\d+$")));
        Assert.Equal(2, r.Invalidos);
        var v = Vitrine();
        v["linhas"]![1]!["preco"] = "muito";
        v["linhas"]![2]!["moeda"] = "orb";
        var rv = LerVitrine(v);
        Assert.Single(rv.Anuncios);
        Assert.Equal(2, rv.Invalidos);
    }

    [Fact]
    public void Marca_o_anuncio_do_proprio_jogador_sem_guardar_nick()
    {
        var r = LerVitrine(Vitrine(), "jogador2");
        Assert.Equal([false, false, true], r.Anuncios.Select(a => a.Meu));
        var h = LerHistorico(Historico(), nick: "jogador2");
        var texto = JsonSerializer.Serialize<object[]>([r, h], JsonMercado.Opcoes);
        foreach (var nick in Nicks)
            Assert.DoesNotContain(nick, texto);
    }

    [Fact]
    public void Campos_ausentes_viram_null_nao_zero()
    {
        var h = Historico();
        var ficha = h["linhas"]![0]!["ficha"]!.AsObject();
        foreach (var campo in new[] { "ivTotal", "ivs", "nota", "refinoTotal", "quality" })
            ficha.Remove(campo);
        var v = LerHistorico(h).Vendas[0];
        Assert.Null(v.IvTotal);
        Assert.Null(v.Nota);
        Assert.Null(v.Refino);
        Assert.Null(v.Qualidade);
    }

    [Fact]
    public void Soma_os_ivs_quando_nao_vem_o_total()
    {
        var h = Historico();
        h["linhas"]![0]!["ficha"]!.AsObject().Remove("ivTotal");
        Assert.Equal(123, LerHistorico(h).Vendas[0].IvTotal);
    }

    [Fact]
    public void Outras_abas_devolvem_null()
    {
        Assert.Null(LeituraMercado.LerRespostaMercado(Fixture.J("""{"t":"market","aba":"especies","linhas":[]}"""), Agora, null));
        Assert.Null(LeituraMercado.LerRespostaMercado(Fixture.J("""{"t":"market","aba":"meus","linhas":[]}"""), Agora, null));
        Assert.Null(LeituraMercado.LerRespostaMercado(Fixture.J("""{"t":"estado"}"""), Agora, null));
        Assert.Null(LeituraMercado.LerRespostaMercado(null, Agora, null));
    }

    [Fact]
    public void Resposta_sem_linhas_vira_lista_vazia()
    {
        var r = LerVitrine(Fixture.J("""{"t":"market","aba":"vitrine","pagina":3}"""));
        Assert.Equal(3, r.Pagina);
        Assert.Null(r.TotalPaginas);
        Assert.Empty(r.Anuncios);
    }
}
