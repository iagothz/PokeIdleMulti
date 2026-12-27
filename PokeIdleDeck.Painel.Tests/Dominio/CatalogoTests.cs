using PokeIdleDeck.Painel.Dominio;
using static PokeIdleDeck.Painel.Tests.Fixture;

namespace PokeIdleDeck.Painel.Tests.Dominio;

public class CatalogoTests
{
    internal static (CatalogoEspecies Especies, CatalogoItens Itens) Catalogos()
    {
        var especies = new CatalogoEspecies();
        especies.AdicionarJson(Json("creatures.json"));
        var itens = new CatalogoItens();
        itens.AdicionarJson(Json("items.json"));
        return (especies, itens);
    }

    [Fact]
    public void Guarda_stats_base_golpes_completos_evolucao_e_preco()
    {
        var e = Catalogos().Especies.Obter(69)!;
        Assert.Equal("Bellsprout", e.Nome);
        Assert.Equal(new Bases(50, 75, 35, 70, 30, 40), e.Bases);
        Assert.Equal((70, 30d, 80d), (e.EvolvesToId, e.EvolveLevel, e.PriceNpc));
        Assert.Equal(new Golpe("Vine Whip", "GRASS", Categoria.Physical, 45, 10000, 1), e.Golpes[0]);
    }

    [Fact]
    public void Aceita_especie_sem_stats_nem_golpes_completos_com_valores_neutros()
    {
        var c = new CatalogoEspecies();
        c.AdicionarJson(J("""[{"pokeId":1,"name":"X","type1":"normal","attacks":[{"type":"normal"}]}]"""));
        var e = c.Obter(1)!;
        Assert.Null(e.Bases);
        Assert.Empty(e.Golpes);
        Assert.Equal((0, 0d), (e.EvolvesToId, e.PriceNpc));
    }

    [Fact]
    public void Aplica_os_overrides_de_auditoria_de_stats_e_golpes()
    {
        var especies = Catalogos().Especies;
        var n = especies.AplicarOverridesJson(J("""
            {"overrides":[
              {"pokeId":74,"baseAtk":99,"attacks":[{"name":"Rollout","type":"ROCK","category":"PHYSICAL","power":30,"cooldownMs":11700,"learnLevel":1}]},
              {"pokeId":9999,"baseAtk":1},
              "lixo"]}
            """));
        Assert.Equal(1, n);
        Assert.Equal(99, especies.Obter(74)!.Bases!.Atk);
        Assert.Equal(100, especies.Obter(74)!.Bases!.Def);
        Assert.Equal(new[] { "Rollout" }, especies.Obter(74)!.Golpes.Select(g => g.Nome));
        Assert.Equal(0, especies.AplicarOverridesJson(J("\"lixo\"")));
    }

    [Fact]
    public void Da_dois_golpes_600_as_formas_finais_como_o_jogo_exceto_tabelas_fechadas()
    {
        var c = new CatalogoEspecies();
        const string bases = "\"baseHp\":70,\"baseAtk\":100,\"baseDef\":70,\"baseSpDef\":70,\"baseSpeed\":70";
        c.AdicionarJson(J($$"""
            [
              {"pokeId":6,"name":"Final","type1":"FIRE","type2":"FLYING",{{bases}},"baseSpAtk":80,"evolvesToId":0,
               "attacks":[{"name":"Ember","type":"FIRE","category":"SPECIAL","power":40}]},
              {"pokeId":9,"name":"UmTipo","type1":"WATER",{{bases}},"baseSpAtk":120,"evolvesToId":0,
               "attacks":[{"name":"Hydro","type":"WATER","category":"SPECIAL","power":600}]},
              {"pokeId":4,"name":"Basico","type1":"FIRE",{{bases}},"baseSpAtk":80,"evolvesToId":5,"attacks":[]},
              {"pokeId":10,"name":"Fechado","type1":"BUG",{{bases}},"baseSpAtk":80,"evolvesToId":0,"attacks":[]}
            ]
            """));
        c.CompletarGolpesEspeciais(new HashSet<int> { 10 });
        var finais = c.Obter(6)!.Golpes.Where(g => g.Poder >= 600).ToList();
        Assert.Equal(new[] { "FIRE", "FLYING" }, finais.Select(g => g.Tipo).Order());
        Assert.All(finais, g => Assert.Equal((Categoria.Physical, 60000d), (g.Categoria, g.CooldownMs)));
        var agua = c.Obter(9)!.Golpes.Where(g => g.Poder >= 600).ToList();
        Assert.Equal(2, agua.Count);
        Assert.All(agua, g => Assert.Equal(("WATER", Categoria.Special), (g.Tipo, g.Categoria)));
        Assert.Empty(c.Obter(4)!.Golpes);
        Assert.Empty(c.Obter(10)!.Golpes);
    }

    [Fact]
    public void Substitui_golpes_por_especie_e_lista_todas_as_especies()
    {
        var especies = Catalogos().Especies;
        especies.SubstituirGolpes(new Dictionary<int, IReadOnlyList<Golpe>>
        {
            [69] = new[] { new Golpe("Novo", "GRASS", Categoria.Special, 100, 30000, 1) },
        });
        Assert.Equal(new[] { "Novo" }, especies.Obter(69)!.Golpes.Select(g => g.Nome));
        Assert.Equal(new[] { "GRASS" }, especies.Obter(69)!.TiposAtaque);
        Assert.Equal(5, especies.Todas().Count());
    }

    [Fact]
    public void Com_nome_repetido_devolve_o_numero_da_Pokedex_nao_a_copia_antiga_de_Hoenn()
    {
        var c = new CatalogoEspecies();
        c.AdicionarJson(J("""[{"pokeId":13252,"name":"Treecko"},{"pokeId":252,"name":"Treecko"},{"pokeId":9,"name":"Blastoise"},{"pokeId":10001,"name":"Blastoise"}]"""));
        Assert.Equal(252, c.IdPorNome("treecko"));
        Assert.Equal(9, c.IdPorNome(" Blastoise "));
        Assert.Null(c.IdPorNome("Mudkip"));
    }

    [Fact]
    public void O_catalogo_guarda_o_loot_das_especies_como_probabilidade_por_abate()
    {
        var c = new CatalogoEspecies();
        c.AdicionarJson(J("""
            [{"pokeId":1,"name":"A","loot":[
               {"name":"Leaf","chance":50000,"minCount":1,"maxCount":3},
               {"name":"Nada","chance":0,"minCount":1,"maxCount":1},
               {"name":"Misterio","chance":1000,"minCount":2,"maxCount":2}]}]
            """));
        Assert.Equal(new[] { new LootEspecie("Leaf", 0.5, 1, 3), new LootEspecie("Misterio", 0.01, 2, 2) }, c.Obter(1)!.Loot);
    }

    [Fact]
    public void Itens_por_id_e_por_nome()
    {
        var itens = Catalogos().Itens;
        Assert.Equal("Potion", itens.Obter(11)!.Name);
        Assert.Equal(11, itens.PorNome(" potion ")!.Id);
        Assert.Equal("Potion", itens.Nome("11"));
        Assert.Equal("Coisa", itens.Nome("nome:Coisa"));
        Assert.Equal("Item 999", itens.Nome("999"));
    }
}
