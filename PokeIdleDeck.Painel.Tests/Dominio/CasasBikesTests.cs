using System.Text.Json.Nodes;
using PokeIdleDeck.Painel.Dominio;

namespace PokeIdleDeck.Painel.Tests.Dominio;

public class CasasBikesTests
{
    [Fact]
    public void Le_so_as_casas_em_uso_com_raridade_conhecida_e_os_postos()
    {
        var casas = CasasBikes.LerCasas(JsonNode.Parse("""
            {"lista":[
              {"id":1,"rar":"rara","postos":[10,null],"emUso":true},
              {"id":2,"rar":"comum","postos":[11],"emUso":false},
              {"id":3,"rar":"incomum","postos":[12],"anunciada":true},
              {"id":4,"rar":"falsa","postos":[13]},
              {"id":5,"rar":"lendaria","postos":["14","x",null]},
              "lixo"]}
            """));
        Assert.Equal(2, casas.Count);
        Assert.Equal("1", casas[0].Id);
        Assert.Equal(Raridade.Rara, casas[0].Raridade);
        Assert.Equal(new string?[] { "10", null }, casas[0].Postos);
        Assert.Equal("5", casas[1].Id);
        Assert.Equal(Raridade.Lendaria, casas[1].Raridade);
        Assert.Equal(new string?[] { "14", "x", null }, casas[1].Postos);
        Assert.Empty(CasasBikes.LerCasas(null));
        Assert.Empty(CasasBikes.LerCasas(JsonNode.Parse("""{"lista":"x"}""")));
    }

    [Fact]
    public void Le_a_raridade_da_bike_equipada()
    {
        Assert.Equal(Raridade.Rara, CasasBikes.LerBicicleta(JsonNode.Parse("""{"equipada":7,"equipadaRar":"rara"}""")));
        Assert.Null(CasasBikes.LerBicicleta(JsonNode.Parse("""{"equipada":null,"equipadaRar":null}""")));
        Assert.Null(CasasBikes.LerBicicleta(JsonNode.Parse("""{"equipadaRar":"turbo"}""")));
        Assert.Null(CasasBikes.LerBicicleta(null));
    }
}
