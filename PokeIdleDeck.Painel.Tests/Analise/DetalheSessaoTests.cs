using PokeIdleDeck.Painel.Analise;
using PokeIdleDeck.Painel.Dominio.Sessao;

namespace PokeIdleDeck.Painel.Tests.Analise;

public class DetalheSessaoTests
{
    private const long Hora = 3_600_000;

    private static Sessao NovaSessao()
    {
        var s = Sessao.NovaSessao("geodude", "Geodude", 0);
        s.Fim = 2 * Hora;
        s.MsAtivo = Hora;
        s.XpTreinador = 1000;
        s.XpPokemon = 800;
        s.Gold = 5000;
        s.Abates = 300;
        s.Capturas = 4;
        s.ShiniesVistos = 2;
        s.Bolas = new() { ["1"] = 10 };
        s.Pocoes = new() { ["7"] = 2 };
        s.Drops = new() { ["50"] = new DropSessao("Rock Stone", 3), ["nome:Pena"] = new DropSessao("Pena", 1) };
        s.Spawns = new() { ["74"] = 290, ["95"] = 0 };
        s.Pokemon = new PokemonDaSessao("9", 6, 200, 203);
        s.Bonus = new BonusDaSessao(1, 1, 0, ["XP +50%"]);
        return s;
    }

    private static readonly Precos PrecosDetalhe = new(id => id == 1 ? 100 : 0, id => id == 7 ? 50 : id == 50 ? 200 : 0);

    private static readonly NomesDetalhe Nomes = new(id => $"Bola {id}", id => $"Item {id}", id => id == 6 ? "Charizard" : id == 74 ? "Geodude" : $"#{id}");

    [Fact]
    public void Reune_totais_consumo_drops_spawns_e_o_pokemon()
    {
        var d = DetalheSessao.Detalhar(NovaSessao(), PrecosDetalhe, Nomes);
        Assert.Equal(("Geodude", Hora, 2 * Hora), (d.HuntNome, d.MsAtivo, d.MsTotal));
        Assert.Equal((1000d, 800d, 5000d, 1100d), (d.Totais.XpTreinador, d.Totais.XpPokemon, d.Totais.Gold, d.Totais.Custo));
        Assert.Equal((300, 4, 2), (d.Contagens.Abates, d.Contagens.Capturas, d.Contagens.ShiniesVistos));
        Assert.Equal([new LinhaQuantidade("Bola 1", 10, 1000), new LinhaQuantidade("Item 7", 2, 100)], d.Consumo);
        Assert.Equal([new LinhaQuantidade("Rock Stone", 3, 600), new LinhaQuantidade("Pena", 1, 0)], d.Drops);
        Assert.Equal([new LinhaQuantidade("Geodude", 290, null)], d.Spawns);
        Assert.Equal(new PokemonDoDetalhe("Charizard", 200, 203), d.Pokemon);
        Assert.Equal(["XP +50%"], d.Bonus!);
        Assert.True(Math.Abs(300 - d.Taxas.AbatesH) < 5e-7);
    }
}
