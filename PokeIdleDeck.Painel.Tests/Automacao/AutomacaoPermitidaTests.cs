using System.Text.Json.Nodes;
using PokeIdleDeck.Painel.Protocolo;

namespace PokeIdleDeck.Painel.Tests.Automacao;

public class AutomacaoPermitidaTests
{
    [Theory]
    [InlineData("""{"t":"auto.set","autoBall":true}""")]
    [InlineData("""{"t":"shop.buy","kind":"ball","id":1,"qty":10}""")]
    [InlineData("""{"t":"ball.throw","ballId":1,"slot":3}""")]
    [InlineData("""{"t":"torre.info"}""")]
    [InlineData("""{"t":"torre.entrar","alvo":10}""")]
    [InlineData("""{"t":"torre.escolher","opcao":"cura"}""")]
    [InlineData("""{"t":"centro.ir"}""")]
    [InlineData("""{"t":"centro.curar"}""")]
    [InlineData("""{"t":"pvp.fila.entrar"}""")]
    [InlineData("""{"t":"team.active","pokemonId":12}""")]
    [InlineData("""{"t":"outland.tier","tier":101}""")]
    [InlineData("""{"t":"passe.resgatar"}""")]
    [InlineData("""{"t":"prey.roletar","cartela":0,"categoria":"tudo","dia":"2026-12-27","n":0}""")]
    [InlineData("""{"t":"prey.escolher","cartela":0,"dia":"2026-12-27","pk":4}""")]
    public void O_que_jogaria_pela_pessoa_nao_sai_do_Deck(string json) =>
        Assert.Null(Comandos.Ler(JsonNode.Parse(json)));

    [Theory]
    [InlineData("""{"t":"hunt.select","slug":"rota-1"}""")]
    [InlineData("""{"t":"market.comprar","id":5,"qtd":1,"preco":10,"moeda":"gold","sorteioUi":1}""")]
    [InlineData("""{"t":"shop.autoVendaDepot","ativo":true}""")]
    public void O_que_a_pessoa_clica_no_Deck_continua(string json) =>
        Assert.NotNull(Comandos.Ler(JsonNode.Parse(json)));
}
