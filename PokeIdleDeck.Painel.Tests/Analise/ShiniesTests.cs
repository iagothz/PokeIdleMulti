using System.Text.Json.Nodes;
using PokeIdleDeck.Painel.Analise;

namespace PokeIdleDeck.Painel.Tests.Analise;

public class ShiniesTests
{
    private static SessaoShiny S(string id, long fim, int vistos, int shinies) => new(id, fim - 1000, fim, id, id.ToUpperInvariant(), vistos, shinies);

    [Fact]
    public void Lista_so_as_sessoes_com_shiny_da_mais_recente_para_a_mais_antiga()
    {
        var r = Shinies.DasSessoes(new[] { S("a", 10, 0, 0), S("b", 20, 3, 1), S("c", 30, 2, 0) });
        Assert.Equal(new[] { "c", "b" }, r.Select(s => s.SessaoId));
        Assert.True(r[0].Escapou);
        Assert.Equal(2, r[0].Lancamentos);
        Assert.Equal(0, r[0].Capturados);
        Assert.Equal("C", r[0].HuntNome);
        Assert.False(r[1].Escapou);
    }

    [Fact]
    public void Le_vistos_e_capturados_e_acha_os_nunca_capturados()
    {
        var dex = Shinies.LerShinyDex(JsonNode.Parse("""
            {"74":{"c":3,"sv":2,"sc":0},"16":{"c":1,"sv":1,"sc":1},"19":{"c":1},"x":{"sv":9},"20":null}
            """));
        Assert.Equal(new[] { new ShinyNaDex(16, 1, 1), new ShinyNaDex(74, 2, 0) }, dex);
        Assert.Equal(new[] { 74 }, Shinies.NuncaCapturados(dex).Select(d => d.SpeciesId));
        Assert.Empty(Shinies.LerShinyDex(null));
    }
}
