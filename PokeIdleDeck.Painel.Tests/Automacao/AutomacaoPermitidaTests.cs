using System.Text.Json.Nodes;
using PokeIdleDeck.Painel.Automacao;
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
    public void O_que_o_jogo_ja_automatiza_nao_sai_do_Deck(string json) =>
        Assert.Null(Comandos.Ler(JsonNode.Parse(json)));

    [Theory]
    [InlineData("""{"t":"hunt.select","slug":"rota-1"}""")]
    [InlineData("""{"t":"team.active","pokemonId":12}""")]
    [InlineData("""{"t":"outland.tier","tier":101}""")]
    [InlineData("""{"t":"passe.resgatar"}""")]
    [InlineData("""{"t":"prey.roletar","cartela":0,"categoria":"tudo","dia":"2026-12-27","n":0}""")]
    [InlineData("""{"t":"market.comprar","id":5,"qtd":1,"preco":10,"moeda":"gold","sorteioUi":1}""")]
    public void O_que_o_jogo_nao_automatiza_continua(string json) =>
        Assert.NotNull(Comandos.Ler(JsonNode.Parse(json)));

    [Fact]
    public void Preferencias_antigas_perdem_as_chaves_retiradas_e_mantem_o_resto()
    {
        var p = PreferenciasAutomacao.LerTexto("""
            {"modo":"automatico","viagem":true,"autoBallDex":true,"bolaSemParar":true,"bolaCaidos":4,"melhorAtivo":true,
             "reposicao":{"ligada":true,"reservaGold":10,"regras":[{"kind":"ball","id":1,"minimo":1,"alvo":2}]},
             "rotacao":{"ligada":true,"criterio":"xp","reavaliarMin":7,"margemPct":3},
             "cura":{"ligada":true},"torre":{"ligada":true,"alvo":20},"passe":true,"prey":true,"automaticoConfirmado":true}
            """);
        var json = p.ParaJson();
        foreach (var chave in new[] { "autoBallDex", "bolaSemParar", "bolaCaidos", "reposicao", "cura", "torre" })
            Assert.False(json.ContainsKey(chave), chave);
        Assert.Equal(ModoAutomacao.Automatico, p.Modo);
        Assert.True(p is { Viagem: true, MelhorAtivo: true, Passe: true, Prey: true, AutomaticoConfirmado: true });
        Assert.Equal(new PreferenciasRotacao(true, CriterioRotacao.Xp, 7, 3), p.Rotacao);
    }
}
