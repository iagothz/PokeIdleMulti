using System.Text.Json.Nodes;
using PokeIdleDeck.Painel.Analise;
using PokeIdleDeck.Painel.Dominio;
using static PokeIdleDeck.Painel.Tests.Analise.Dados;

namespace PokeIdleDeck.Painel.Tests.Analise;

public class TimeElementosTests
{
    private static readonly IReadOnlyDictionary<string, IReadOnlyDictionary<string, double>> TabelaTeste = new Dictionary<string, IReadOnlyDictionary<string, double>>
    {
        ["FIRE"] = new Dictionary<string, double> { ["GRASS"] = 2, ["ICE"] = 2, ["WATER"] = 0.5 },
        ["WATER"] = new Dictionary<string, double> { ["FIRE"] = 2, ["ROCK"] = 2 },
        ["GRASS"] = new Dictionary<string, double> { ["WATER"] = 2, ["ROCK"] = 2, ["FIRE"] = 0.5 },
        ["ELECTRIC"] = new Dictionary<string, double> { ["WATER"] = 2 },
    };

    private static readonly CatalogoEspecies Catalogo = CriarCatalogo();

    private static CatalogoEspecies CriarCatalogo()
    {
        var c = new CatalogoEspecies();
        c.AdicionarJson(JsonNode.Parse("""
            {"creatures":[
              {"pokeId":4,"name":"Charmander","type1":"FIRE"},
              {"pokeId":7,"name":"Squirtle","type1":"WATER"},
              {"pokeId":1,"name":"Bulbasaur","type1":"GRASS"},
              {"pokeId":25,"name":"Pikachu","type1":"ELECTRIC"},
              {"pokeId":74,"name":"Geodude","type1":"ROCK"}
            ]}
            """));
        return c;
    }

    private static PokemonJogador Pk(int id, int especie, double nivel, string extra = "") =>
        Pokemon($$"""{"id":{{id}},"speciesId":{{especie}},"level":{{nivel}}{{extra}}}""");

    private static Hunt NovaHunt(string slug, double nivel, params int[] ids) =>
        new(slug, slug, nivel, null, null, ids.Select(i => new EspecieHunt(i, 1)).ToList());

    private static readonly Hunt[] HuntsTeste = [NovaHunt("squirtle", 50, 7), NovaHunt("squirtle-alto", 300, 7), NovaHunt("travada", 999, 7)];

    private static ResultadoTimeElementos Montar(IReadOnlyList<PokemonJogador> pokemons, double nivelMinimo = 0) =>
        TimeElementos.Montar(new EntradaTimeElementos(pokemons, "1", Catalogo, TabelaTeste, HuntsTeste, 400, nivelMinimo));

    [Fact]
    public void Lista_os_tipos_do_jogo_pela_tabela()
    {
        Assert.Equal(["ELECTRIC", "FIRE", "GRASS", "ICE", "ROCK", "WATER"], TimeElementos.TiposDoJogo(TabelaTeste));
    }

    [Fact]
    public void Acha_o_melhor_de_cada_elemento_com_o_local_e_os_sem_cobertura()
    {
        var r = Montar([Pk(1, 4, 500, ""","slot":0"""), Pk(2, 4, 50), Pk(3, 1, 120)]);
        CoberturaTipo De(string t) => r.Cobertura.Single(c => c.Tipo == t);
        Assert.Equal(2, De("GRASS").Opcoes);
        Assert.Equal(LocalPokemon.Equipe, De("GRASS").Melhor!.Local);
        Assert.Equal("1", De("GRASS").Melhor!.Pokemon.Id.Texto);
        Assert.Equal(LocalPokemon.Guardado, De("WATER").Melhor!.Local);
        Assert.Equal(["ROCK", "WATER"], De("WATER").Melhor!.Cobre);
        Assert.Null(De("FIRE").Melhor);
        Assert.Equal(["ELECTRIC", "FIRE"], r.DescobertosNoSugerido);
    }

    [Fact]
    public void O_time_sugerido_cobre_o_maximo_de_elementos_com_ate_5()
    {
        var r = Montar([Pk(1, 4, 500), Pk(2, 1, 120), Pk(3, 1, 300), Pk(4, 7, 10)]);
        Assert.Equal(["1", "3", "4"], r.Sugerido.Select(c => c.Pokemon.Id.Texto));
        Assert.Equal(["ELECTRIC"], r.DescobertosNoSugerido);
    }

    [Fact]
    public void Pesa_a_forca_um_forte_cobrindo_menos_vence_um_fraco_cobrindo_mais()
    {
        var forte = Pk(1, 1, 168, ""","stats":{"hp":500,"atk":300,"def":300,"spAtk":400,"spDef":300,"speed":200}""");
        var fraco = Pk(2, 74, 30, ""","tmElemental":"WATER","stats":{"hp":90,"atk":60,"def":60,"spAtk":60,"spDef":60,"speed":40}""");
        var r = Montar([fraco, forte]);
        Assert.Equal("1", r.Cobertura.Single(c => c.Tipo == "ROCK").Melhor!.Pokemon.Id.Texto);
        Assert.Equal("1", r.Sugerido[0].Pokemon.Id.Texto);
        Assert.True(r.Sugerido[0].Forca > 10 * r.Sugerido[1].Forca);
    }

    [Fact]
    public void O_tm_elemental_conta_como_ataque_e_o_nivel_minimo_filtra()
    {
        var r = Montar([Pk(1, 74, 500, ""","tmElemental":"WATER" """), Pk(2, 1, 20)], 100);
        Assert.Equal("1", r.Cobertura.Single(c => c.Tipo == "FIRE").Melhor!.Pokemon.Id.Texto);
        Assert.Null(r.Cobertura.Single(c => c.Tipo == "WATER").Melhor);
    }

    [Fact]
    public void Sugere_capturas_nas_hunts_liberadas_para_os_elementos_descobertos()
    {
        var r = Montar([]);
        Assert.Equal([7], r.CapturasPorTipo["FIRE"].Select(c => c.SpeciesId));
        Assert.Equal(7, r.Capturas[0].SpeciesId);
        Assert.Equal(["FIRE", "ROCK"], r.Capturas[0].Cobre);
        Assert.Equal(("squirtle-alto", 300d), (r.Capturas[0].Hunt.Slug, r.Capturas[0].Hunt.Nivel));
    }
}
