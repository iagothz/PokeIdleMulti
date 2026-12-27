using PokeIdleDeck.Painel.Apresentacao;
using PokeIdleDeck.Painel.Dominio;
using PokeIdleDeck.Painel.Registro;
using static PokeIdleDeck.Painel.Tests.Fixture;

namespace PokeIdleDeck.Painel.Tests.Dominio;

public class TetoPokemonTests
{
    private static TetoPokemon? Ler(params string[] mensagens)
    {
        var estado = new EstadoJogo(new LogMemoria());
        foreach (var m in mensagens)
            estado.AplicarMensagem(J(m));
        return estado.Jogador()!.Teto;
    }

    private const string Base = """
        {"t":"welcome","estado":{"cheio":true,"nick":"a",
          "pokemons":[{"id":1,"slot":0},{"id":2,"slot":null},{"id":3},{"id":"4"},{"id":5,"slot":null}],
          "automation":{"pokemonTravado":[1,"3",4]},
          "teto":{"maxDepot":5000,"maxColecao":4000,"anunciadosDepot":10,"anunciadosColecao":20,"leilaoColecao":3}}}
        """;

    [Fact]
    public void Conta_depot_e_colecao_com_anunciados_e_lances_sem_a_equipe() =>
        Assert.Equal(new TetoPokemon(new(12, 5000), new(25, 4000)), Ler(Base));

    [Fact]
    public void Acompanha_as_mudancas_parciais_do_estado()
    {
        var t = Ler(Base, """{"t":"estado","estado":{"pkMud":[{"id":9,"slot":null}],"pkFora":[2],"automation":{"pokemonTravado":[3,4,5]}}}""");
        Assert.Equal(new TetoPokemon(new(11, 5000), new(26, 4000)), t);
    }

    [Theory]
    [InlineData("""{"t":"welcome","estado":{"cheio":true,"nick":"a","pokemons":[]}}""")]
    [InlineData("""{"t":"welcome","estado":{"cheio":true,"nick":"a","pokemons":[],"teto":{"maxDepot":0,"maxColecao":5000}}}""")]
    [InlineData("""{"t":"welcome","estado":{"cheio":true,"nick":"a","pokemons":[],"teto":{"maxDepot":"x","maxColecao":5000}}}""")]
    public void Sem_os_maximos_do_jogo_nao_ha_teto(string mensagem) => Assert.Null(Ler(mensagem));

    [Theory]
    [InlineData(4749, NivelTeto.Ok)]
    [InlineData(4750, NivelTeto.Perto)]
    [InlineData(4999, NivelTeto.Perto)]
    [InlineData(5000, NivelTeto.Cheio)]
    [InlineData(5200, NivelTeto.Cheio)]
    public void Nivel_segue_os_95_por_cento_do_jogo(long n, NivelTeto esperado) => Assert.Equal(esperado, new LadoTeto(n, 5000).Nivel);

    [Fact]
    public void Textos_do_painel()
    {
        Assert.Null(VistaTeto.Aviso(null));
        Assert.Null(VistaTeto.Aviso(new(new(10, 5000), new(10, 5000))));
        Assert.Equal("Depot quase cheio: 4.800 / 5.000", VistaTeto.Aviso(new(new(4800, 5000), new(10, 5000))));
        Assert.Equal("Depot cheio (5.000 / 5.000): a captura parou\nColeção cheia (5.100 / 5.000): o Mercado não entrega pokémon", VistaTeto.Aviso(new(new(5000, 5000), new(5100, 5000))));
        Assert.Equal("Depot 12 / 5.000 · Coleção 25 / 4.000", VistaTeto.Resumo(new(new(12, 5000), new(25, 4000))));
        Assert.Null(VistaTeto.Resumo(null));
    }
}
