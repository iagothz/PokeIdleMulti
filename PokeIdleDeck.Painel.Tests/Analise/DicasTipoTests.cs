using PokeIdleDeck.Painel.Analise;
using static PokeIdleDeck.Painel.Tests.Analise.Dados;

namespace PokeIdleDeck.Painel.Tests.Analise;

public class DicasTipoTests
{
    [Fact]
    public void Le_tipos_de_ataque_e_defesa_do_pokemon()
    {
        var t = DicasTipo.TiposDoPokemon(Charmander, Especies)!;
        Assert.Equal(["FIRE", "NORMAL"], t.Ataque);
        Assert.Equal(["FIRE"], t.Defesa);
        var gelo = DicasTipo.TiposDoPokemon(Pokemon("""{"id":9,"tipos":["ice"]}"""), Especies)!;
        Assert.Equal(["ICE"], gelo.Ataque);
        Assert.Equal(["ICE"], gelo.Defesa);
        Assert.Null(DicasTipo.TiposDoPokemon(Pokemon("""{"id":9}"""), Especies));
        Assert.Null(DicasTipo.TiposDoPokemon(null, Especies));
    }

    [Fact]
    public void Classifica_vantagem_desvantagem_e_perigo()
    {
        var fogo = DicasTipo.TiposDoPokemon(Charmander, Especies);
        var a = DicasTipo.AvaliarHunt(Bellsprout, fogo, Especies, Tabela);
        Assert.Equal((2d, Classificacao.Vantagem, false), (a.Ofensiva, a.Classificacao, a.Perigo));
        var contraPedra = DicasTipo.AvaliarHunt(Geodude, fogo, Especies, Tabela);
        Assert.Equal(Classificacao.Desvantagem, contraPedra.Classificacao);
        Assert.Equal(2, contraPedra.Defensiva);
        Assert.True(contraPedra.Perigo);
        var nada = DicasTipo.AvaliarHunt(Geodude, null, Especies, Tabela);
        Assert.Equal(((double?)null, Classificacao.Desconhecido, 0), (nada.Ofensiva, nada.Classificacao, nada.EspeciesConhecidas));
        Assert.Equal(Classificacao.Neutro, DicasTipo.Classificar(1));
    }

    private static AvaliacaoTipo Av(double? ofensiva, double? defensiva) => new(ofensiva, defensiva, DicasTipo.Classificar(ofensiva), false, 1, 1);

    [Fact]
    public void Pontua_o_pokemon_pesando_dano_causado_dano_recebido_e_nivel()
    {
        var hunt = Geodude with { Nivel = 10 };
        var forteFragil = DicasTipo.PontuarParaHunt(Av(2, 4), 50, hunt)!.Value;
        var equilibrado = DicasTipo.PontuarParaHunt(Av(1.8, 1), 50, hunt)!.Value;
        Assert.True(equilibrado > forteFragil);
        Assert.True(DicasTipo.PontuarParaHunt(Av(2, 1), 5, hunt) < DicasTipo.PontuarParaHunt(Av(2, 1), 10, hunt));
        Assert.Equal(DicasTipo.PontuarParaHunt(Av(2, 1), 999, hunt), DicasTipo.PontuarParaHunt(Av(2, 1), 10, hunt));
        Assert.Equal(DicasTipo.PontuarParaHunt(Av(2, 1), 10, hunt), DicasTipo.PontuarParaHunt(Av(2, 1), null, hunt));
        Assert.Equal(4, DicasTipo.PontuarParaHunt(Av(2, 0), 10, hunt)!.Value, 6);
        Assert.Null(DicasTipo.PontuarParaHunt(Av(null, 1), 10, hunt));
    }

    [Fact]
    public void Nao_sugere_um_atacante_forte_que_apanha_super_efetivo_quando_ha_opcao_equilibrada()
    {
        var fragil = Pokemon("""{"id":10,"speciesId":4,"level":5,"nome":"Frágil","tipos":["FIRE"]}""");
        var equilibrado = Pokemon("""{"id":11,"speciesId":7,"level":8,"nome":"Equilibrado","tipos":["WATER"]}""");
        var s = DicasTipo.MelhorDoTime(Geodude, [fragil, equilibrado], Especies, Tabela);
        Assert.Equal("Equilibrado", s?.Pokemon.Nome);
        Assert.True(s!.Pontuacao > 0);
    }

    [Fact]
    public void Sugere_o_melhor_pokemon_do_time_para_a_hunt()
    {
        Assert.Equal("Squirtle", DicasTipo.MelhorDoTime(Geodude, [Charmander, Squirtle], Especies, Tabela)?.Pokemon.Nome);
        Assert.Equal("Charmander", DicasTipo.MelhorDoTime(Bellsprout, [Charmander, Squirtle], Especies, Tabela)?.Pokemon.Nome);
        Assert.Null(DicasTipo.MelhorDoTime(Geodude, [Pokemon("""{"id":1}""")], Especies, Tabela));
        var voador = Pokemon("""{"id":3,"speciesId":7,"level":8,"nome":"Squirtle","tipos":["WATER","FLYING"]}""");
        Assert.Equal("3", DicasTipo.MelhorDoTime(Bellsprout, [Squirtle, voador], Especies, Tabela)?.Pokemon.Id.Texto);
    }
}
