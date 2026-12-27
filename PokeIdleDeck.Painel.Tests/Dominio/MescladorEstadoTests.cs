using System.Text.Json.Nodes;
using PokeIdleDeck.Painel.Dominio;

namespace PokeIdleDeck.Painel.Tests.Dominio;

public class MescladorEstadoTests
{
    private static string? J(JsonNode? n) => n?.ToJsonString();

    [Fact]
    public void Sem_estado_anterior_o_primeiro_parcial_vira_o_estado_completo()
    {
        var m = new MescladorEstado();
        Assert.Null(m.Atual());
        Assert.Equal("""{"gold":1,"activeId":1,"pokemons":[{"id":1,"level":5}]}""",
            J(m.Mesclar(JsonNode.Parse("""{"gold":1,"activeId":1,"pokemons":[{"id":1,"level":5}]}"""))));
    }

    [Fact]
    public void Aplica_campos_de_forma_rasa_e_pokemons_por_pkMud_e_pkFora()
    {
        var m = new MescladorEstado();
        m.Mesclar(JsonNode.Parse("""{"gold":1,"loja":{"vipAte":10,"boosts":{"xp":5}},"pokemons":[{"id":1,"level":5},{"id":2,"level":8}]}"""));
        var r = m.Mesclar(JsonNode.Parse("""{"gold":2,"loja":{"vipAte":20},"pkMud":[{"id":2,"level":9},{"id":3,"level":1}],"pkFora":[1]}"""));
        Assert.Equal("""{"gold":2,"loja":{"vipAte":20},"pokemons":[{"id":2,"level":9},{"id":3,"level":1}]}""", J(r));
    }

    [Fact]
    public void Cheio_recomeca_o_estado_e_uma_lista_de_pokemons_substitui_a_anterior()
    {
        var m = new MescladorEstado();
        m.Mesclar(JsonNode.Parse("""{"gold":1,"nick":"a","pokemons":[{"id":1}]}"""));
        var r = m.Mesclar(JsonNode.Parse("""{"pokemons":[{"id":9}]}"""))!;
        Assert.Equal("a", (string?)r["nick"]);
        Assert.Equal("""[{"id":9}]""", J(r["pokemons"]));
        Assert.Equal("""{"gold":5,"pokemons":[]}""", J(m.Mesclar(JsonNode.Parse("""{"cheio":true,"gold":5}"""))));
    }

    [Fact]
    public void Mescla_a_pokedex_por_dexMud_e_dexFora()
    {
        var m = new MescladorEstado();
        m.Mesclar(JsonNode.Parse("""{"pokedex":{"1":1,"2":1}}"""));
        Assert.Equal("""{"2":1,"3":1}""", J(m.Mesclar(JsonNode.Parse("""{"dexMud":{"3":1},"dexFora":["1"]}"""))!["pokedex"]));
    }

    [Fact]
    public void Ignora_entradas_que_nao_sao_objetos_e_pokemons_sem_id()
    {
        var m = new MescladorEstado();
        Assert.Null(m.Mesclar(JsonValue.Create("lixo")));
        m.Mesclar(JsonNode.Parse("""{"pokemons":[{"id":1},"x",{"sem":"id"}],"pkMud":"quebrado","pkFora":"x"}"""));
        Assert.Equal("""[{"id":1}]""", J(m.Atual()!["pokemons"]));
        m.Limpar();
        Assert.Null(m.Atual());
    }
}
