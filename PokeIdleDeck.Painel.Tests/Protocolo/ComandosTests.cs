using System.Text.Json;
using System.Text.Json.Nodes;
using PokeIdleDeck.Painel.Protocolo;

namespace PokeIdleDeck.Painel.Tests.Protocolo;

public class ComandosTests
{
    private static bool Aceita(string json) => Comandos.Ler(JsonNode.Parse(json)) is not null;

    private static JsonObject Pedido(string nome) =>
        JsonNode.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "mercado-pedidos.json")))![nome]!.AsObject();

    private static bool Aceita(JsonObject baseObj, Action<JsonObject> mudar)
    {
        var o = baseObj.DeepClone().AsObject();
        mudar(o);
        return Comandos.Ler(o) is not null;
    }

    [Fact]
    public void Aceita_so_os_tipos_da_lista_branca_com_os_campos_esperados()
    {
        Assert.True(Aceita("""{"t":"hunt.select","slug":"pineco-1"}"""));
        Assert.True(Aceita("""{"t":"team.active","pokemonId":"42"}"""));
        Assert.True(Aceita("""{"t":"outland.tier","tier":140}"""));
        Assert.False(Aceita("""{"t":"outland.tier","tier":7}"""));
        Assert.False(Aceita("""{"t":"outland.tier","tier":101.5}"""));
        Assert.False(Aceita("""{"t":"chat.send","texto":"oi"}"""));
        Assert.False(Aceita("""{"t":"hello","token":"x"}"""));
        Assert.False(Aceita("""{"t":"hunt.select","slug":"../x"}"""));
        Assert.False(Aceita("""{"t":"hunt.select","slug":"a","extra":1}"""));
    }

    [Fact]
    public void Aceita_market_listar_e_market_historicoGlobal_exatamente_como_o_jogo_envia()
    {
        var listar = Pedido("listar");
        var historico = Pedido("historico");
        Assert.True(Aceita(listar, _ => { }));
        Assert.True(Aceita(historico, _ => { }));
        Assert.True(Aceita(listar, o => { o["pagina"] = 0; o["precoMin"] = "1000000"; o["precoMax"] = "55000000"; }));
        Assert.True(Aceita(historico, o => o["busca"] = "Scizor"));
    }

    [Fact]
    public void Recusa_market_listar_com_tipo_diferente_de_pokemon_moeda_de_gemas_campo_extra_ou_pagina_fora_de_0_a_500()
    {
        var listar = Pedido("listar");
        var historico = Pedido("historico");
        Assert.False(Aceita(listar, o => o["tipo"] = "item"));
        Assert.False(Aceita(listar, o => o["moeda"] = "orb"));
        Assert.False(Aceita(listar, o => o["comprar"] = 1));
        Assert.False(Aceita(listar, o => o["pagina"] = 501));
        Assert.False(Aceita(listar, o => o["pagina"] = -1));
        Assert.False(Aceita(listar, o => o["precoMax"] = "abc"));
        Assert.False(Aceita(historico, o => o["tipo"] = "item"));
        Assert.False(Aceita(historico, o => o["moeda"] = "orb"));
        Assert.False(Aceita(historico, o => o["id"] = 1));
    }

    [Fact]
    public void Pedidos_do_mercado_sao_de_leitura()
    {
        Assert.Contains("market.listar", Comandos.DeLeitura);
        Assert.Contains("market.historicoGlobal", Comandos.DeLeitura);
    }

    [Fact]
    public void Limites_do_dia_sao_pedidos_como_leitura_e_sem_campos()
    {
        Assert.Equal("{\"t\":\"wiki.economia\"}", Comando.WikiEconomia().ParaJson());
        Assert.Contains("wiki.economia", Comandos.DeLeitura);
        Assert.False(Aceita("{\"t\":\"wiki.economia\",\"x\":1}"));
    }

    [Fact]
    public void Limita_por_tipo_e_por_minuto()
    {
        var l = new LimitadorComandos(new LimitesComando(IntervaloPorTipoMs: 1000, MaximoPorMinuto: 3));
        Assert.True(l.Permitir("a", 0));
        Assert.False(l.Permitir("a", 500));
        Assert.True(l.Permitir("b", 500));
        Assert.True(l.Permitir("a", 1000));
        Assert.False(l.Permitir("c", 1500));
        Assert.True(l.Permitir("c", 60_000));
    }

    [Fact]
    public void Fabricas_montam_o_json_que_o_jogo_espera_e_recusam_valores_invalidos()
    {
        Assert.Equal("""{"t":"hunt.select","slug":"pineco-1"}""", Comando.HuntSelect("pineco-1")!.ParaJson());
        Assert.Equal("""{"t":"team.active","pokemonId":"42"}""", Comando.TeamActive("42")!.ParaJson());
        Assert.Equal("""{"t":"topcatch.pedir"}""", Comando.TopCatchPedir().ParaJson());
        Assert.Equal("""{"t":"ranking.pedir","aba":"capturas"}""", Comando.RankingPedir().ParaJson());
        Assert.Null(Comando.HuntSelect("../x"));
        Assert.Null(Comando.OutlandTier(7));
    }

    [Fact]
    public void Envelope_leva_a_origem_o_id_e_o_comando()
    {
        var env = JsonDocument.Parse(EnvelopeComando.Montar(7, Comando.TopCatchPedir())).RootElement;
        Assert.Equal("deck-painel.comando", env.GetProperty("origem").GetString());
        Assert.Equal(7, env.GetProperty("id").GetInt32());
        Assert.Equal("topcatch.pedir", env.GetProperty("comando").GetProperty("t").GetString());
    }

    [Theory]
    [InlineData("""{"t":"passe.resgatar"}""")]
    [InlineData("""{"t":"prey.roletar","cartela":0,"categoria":"tudo","dia":"2026-12-11","n":0}""")]
    [InlineData("""{"t":"prey.roletar","cartela":1,"categoria":"tudo","dia":"2026-12-11","n":0}""")]
    [InlineData("""{"t":"prey.escolher","cartela":0,"dia":"2026-12-11","pk":4}""")]
    public void Passe_e_prey_gratis_passam(string json) => Assert.True(Aceita(json));

    [Theory]
    [InlineData("""{"t":"passe.comprarVip"}""")]
    [InlineData("""{"t":"passe.resgatar","vip":true}""")]
    [InlineData("""{"t":"prey.desbloquear"}""")]
    [InlineData("""{"t":"prey.roletar","cartela":0,"categoria":"pokemon","dia":"2026-12-11","n":0}""")]
    [InlineData("""{"t":"prey.roletar","cartela":0,"categoria":"bonus","dia":"2026-12-11","n":0}""")]
    [InlineData("""{"t":"prey.roletar","cartela":0,"categoria":"estrelas","dia":"2026-12-11","n":0}""")]
    [InlineData("""{"t":"prey.roletar","cartela":0,"categoria":"tudo","dia":"2026-12-11","n":1}""")]
    [InlineData("""{"t":"prey.roletar","cartela":2,"categoria":"tudo","dia":"2026-12-11","n":0}""")]
    [InlineData("""{"t":"prey.roletar","cartela":0,"categoria":"tudo","dia":"hoje","n":0}""")]
    [InlineData("""{"t":"prey.escolher","cartela":0,"dia":"2026-12-11"}""")]
    [InlineData("""{"t":"prey.escolher","cartela":0,"dia":"2026-12-11","pk":0}""")]
    public void Passe_e_prey_pagos_ou_invalidos_nao_passam(string json) => Assert.False(Aceita(json));
}
