using System.Text.Json.Nodes;
using PokeIdleDeck.Painel.Protocolo;

namespace PokeIdleDeck.Painel.Tests.Protocolo;

public class ComandosRadarTests
{
    [Theory]
    [InlineData("""{"t":"market.anuncio","id":7}""")]
    [InlineData("""{"t":"market.historicoCompras","pagina":0,"seq":100000001}""")]
    [InlineData("""{"t":"market.comprar","id":7,"qtd":1,"preco":1500000,"moeda":"gold","sorteioUi":1}""")]
    [InlineData("""{"t":"shop.autoVendaDepot","ativo":true}""")]
    public void Aceita_os_comandos_novos(string json) => Assert.NotNull(Comandos.Ler(JsonNode.Parse(json)));

    [Theory]
    [InlineData("""{"t":"market.comprar","id":7,"qtd":1,"preco":10,"moeda":"orb","sorteioUi":1}""")]
    [InlineData("""{"t":"market.comprar","id":7,"qtd":1,"preco":10,"moeda":"diamante","sorteioUi":1}""")]
    [InlineData("""{"t":"market.comprar","id":7,"qtd":1,"preco":10,"sorteioUi":1}""")]
    [InlineData("""{"t":"market.comprar","id":7,"qtd":2,"preco":10,"moeda":"gold","sorteioUi":1}""")]
    [InlineData("""{"t":"market.comprar","id":7,"qtd":1,"preco":0,"moeda":"gold","sorteioUi":1}""")]
    [InlineData("""{"t":"market.comprar","id":7,"qtd":1,"preco":1.5,"moeda":"gold","sorteioUi":1}""")]
    [InlineData("""{"t":"market.comprar","id":7,"qtd":1,"preco":10,"moeda":"gold","sorteioUi":1,"tfa":"123456"}""")]
    [InlineData("""{"t":"market.comprarLote","itemId":7,"qtd":1,"precoMax":10,"totalMax":10}""")]
    [InlineData("""{"t":"shop.autoVendaDepot","ativo":1}""")]
    [InlineData("""{"t":"shop.sellPokemon","pokemonId":9}""")]
    [InlineData("""{"t":"shop.sellAllPokemons","ateId":9}""")]
    public void Recusa_gemas_lote_venda_direta_e_campos_errados(string json) => Assert.Null(Comandos.Ler(JsonNode.Parse(json)));

    [Fact]
    public void Compra_e_auto_venda_nao_sao_leitura()
    {
        foreach (var t in new[] { "market.comprar", "shop.autoVendaDepot" })
            Assert.DoesNotContain(t, Comandos.DeLeitura);
        foreach (var t in new[] { "market.anuncio", "market.historicoCompras" })
            Assert.Contains(t, Comandos.DeLeitura);
    }

    [Fact]
    public void A_ponte_da_pagina_libera_os_mesmos_comandos_do_validador()
    {
        var raiz = AppContext.BaseDirectory;
        while (raiz is not null && !File.Exists(Path.Combine(raiz, "PokeIdleMulti.sln")))
            raiz = Path.GetDirectoryName(raiz);
        var js = File.ReadAllText(Path.Combine(raiz!, "PokeIdleMulti", "painel.js"));
        var inicio = js.IndexOf("TIPOS_COMANDO = new Set([", StringComparison.Ordinal);
        var bloco = js[inicio..js.IndexOf("]);", inicio, StringComparison.Ordinal)];
        var tipos = System.Text.RegularExpressions.Regex.Matches(bloco, "'([^']+)'").Select(m => m.Groups[1].Value).Order().ToList();
        Assert.Equal(Comandos.Tipos.Order().ToList(), tipos);
    }
}
