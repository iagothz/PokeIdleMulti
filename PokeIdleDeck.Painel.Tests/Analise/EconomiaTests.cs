using PokeIdleDeck.Painel.Analise;
using PokeIdleDeck.Painel.Dominio;
using static PokeIdleDeck.Painel.Tests.Fixture;

namespace PokeIdleDeck.Painel.Tests.Analise;

public class EconomiaTests
{
    private static CatalogoEspecies Catalogo()
    {
        var c = new CatalogoEspecies();
        c.AdicionarJson(J("""
            [
              {"pokeId":1,"name":"Basico","type1":"GRASS","type2":"POISON","baseHp":50,"baseAtk":50,"baseDef":50,"baseSpAtk":50,"baseSpDef":50,"baseSpeed":50,"evolvesToId":2,"priceNpc":100},
              {"pokeId":2,"name":"Medio","type1":"GRASS","type2":"POISON","baseHp":50,"baseAtk":50,"baseDef":50,"baseSpAtk":50,"baseSpDef":50,"baseSpeed":50,"evolvesToId":3,"priceNpc":1000},
              {"pokeId":3,"name":"Final","type1":"GRASS","baseHp":50,"baseAtk":50,"baseDef":50,"baseSpAtk":50,"baseSpDef":50,"baseSpeed":50,"evolvesToId":0,"priceNpc":10000},
              {"pokeId":10,"name":"Solo","type1":"GHOST","type2":"DARK","baseHp":50,"baseAtk":50,"baseDef":50,"baseSpAtk":50,"baseSpDef":50,"baseSpeed":50,"evolvesToId":0,"priceNpc":50000},
              {"pokeId":20,"name":"Par1","type1":"WATER","baseHp":50,"baseAtk":50,"baseDef":50,"baseSpAtk":50,"baseSpDef":50,"baseSpeed":50,"evolvesToId":21,"priceNpc":0},
              {"pokeId":21,"name":"Par2","type1":"WATER","baseHp":50,"baseAtk":50,"baseDef":50,"baseSpAtk":50,"baseSpDef":50,"baseSpeed":50,"evolvesToId":0,"priceNpc":0}
            ]
            """));
        return c;
    }

    private static Hunt NovaHunt(params EspecieHunt[] especies) => new("h", "H", 10, null, null, especies);

    private static void Perto(double esperado, double atual, int casas) =>
        Assert.True(Math.Abs(esperado - atual) < Math.Pow(10, -casas) / 2, $"esperado {esperado}, obtido {atual}");

    [Fact]
    public void Estagio_e_tamanho_da_cadeia_pela_evolucao()
    {
        var e = Economia.EstagiosEvolutivos(Catalogo());
        Assert.Equal(new EstagioEvolutivo(0, 3), e[1]);
        Assert.Equal(new EstagioEvolutivo(1, 3), e[2]);
        Assert.Equal(new EstagioEvolutivo(2, 3), e[3]);
        Assert.Equal(new EstagioEvolutivo(0, 1), e[10]);
        Assert.Equal(new EstagioEvolutivo(1, 2), e[21]);
    }

    [Fact]
    public void Teto_pela_escada_da_cadeia()
    {
        var e = Economia.EstagiosEvolutivos(Catalogo());
        Assert.Equal([20, 40, 100, 100, 40, 100, 100], new[] { 1, 2, 3, 10, 20, 21, 99 }.Select(id => Economia.TetoDeCaptura(id, e)));
    }

    [Fact]
    public void Fator_pelo_degrau_da_hunt_ou_pela_raridade_do_preco()
    {
        Assert.Equal(2.8669, Economia.FatorDeCaptura(20, true, 100, 17));
        Assert.Equal(4.4681, Economia.FatorDeCaptura(70, true, 100, 17));
        Perto(1 + 8.0 / 17, Economia.FatorDeCaptura(20, false, 1000, 17), 10);
        Perto(1 + 1.0 / 17, Economia.FatorDeCaptura(20, false, 10, 17), 10);
    }

    [Fact]
    public void Chance_limitada_entre_piso_e_teto_com_corpo_caido()
    {
        var c = ParametrosCaptura.Padrao;
        Perto(0.0075 * (1 / 2.8669) * 1.4, Economia.ChanceDeCaptura(1, 2.8669, c), 10);
        Assert.Equal(0.003, Economia.ChanceDeCaptura(0.01, 2.8669, c));
        Assert.Equal(0.1, Economia.ChanceDeCaptura(200, 2.8669, c));
        Assert.Equal(1, Economia.ChanceDeCaptura(255, 2.8669, c));
    }

    [Fact]
    public void Analisa_cada_especie_da_hunt_por_bola_e_aponta_a_mais_barata_por_captura()
    {
        var c = Catalogo();
        var hunt = NovaHunt(new EspecieHunt(1, 3), new EspecieHunt(2, 1));
        Bola[] bolas =
        [
            new(1, "Poke", null, 50, null, 1),
            new(2, "Great", null, 300, null, 2),
            new(3, "Master", null, 99999, null, 255),
        ];
        var r = Economia.AnalisarCaptura(hunt, c, bolas, ParametrosCaptura.Padrao, [hunt]);
        Assert.Equal(2, r.Count);
        var basico = r[0];
        Assert.Equal("Basico", basico.Nome);
        Perto(0.75, basico.Peso, 10);
        var poke = basico.PorBola.First(b => b.BolaId == 1);
        Perto(0.0075 * (1 / 2.8669) * 1.4, poke.Chance, 10);
        Perto(1 / poke.Chance, poke.BolasPorCaptura, 10);
        Perto(50 / poke.Chance, poke.CustoPorCaptura, 6);
        Assert.Equal(1, basico.MelhorBolaId);
        Assert.Equal(1, basico.PorBola.First(b => b.BolaId == 3).Chance);
    }

    [Fact]
    public void Pedras_por_estagio_e_tipo_Ghost_e_Dark_contam_uma_pedra_so()
    {
        var r = Economia.PedrasPorAbate(NovaHunt(new EspecieHunt(1, 1), new EspecieHunt(10, 1)), Catalogo());
        Perto(0.5 * 0.002, r["Leaf Stone"], 10);
        Perto(0.5 * 0.002, r["Venom Stone"], 10);
        Perto(0.5 * 0.005, r["Darkness Stone"], 10);
    }

    private static CatalogoEspecies CatalogoComRamos()
    {
        var c = new CatalogoEspecies();
        c.AdicionarJson(J("""
            [
              {"pokeId":273,"name":"Seedot","type1":"GRASS","evolvesToId":274},
              {"pokeId":274,"name":"Nuzleaf","type1":"GRASS","type2":"DARK","evolvesToId":275},
              {"pokeId":275,"name":"Shiftry","type1":"GRASS","type2":"DARK","evolvesToId":0},
              {"pokeId":479,"name":"Rotom","type1":"ELECTRIC","type2":"GHOST","evolvesToId":0},
              {"pokeId":1479,"name":"Mow Rotom","type1":"ELECTRIC","type2":"GRASS","evolvesToId":0},
              {"pokeId":8479,"name":"Heat Rotom","type1":"ELECTRIC","type2":"FIRE","evolvesToId":0},
              {"pokeId":554,"name":"Darumaka","type1":"FIRE","evolvesToId":555},
              {"pokeId":555,"name":"Darmanitan","type1":"FIRE","evolvesToId":0},
              {"pokeId":8555,"name":"Darmanitan Zen","type1":"FIRE","type2":"PSYCHIC","evolvesToId":0},
              {"pokeId":2011,"name":"Ancient Dragonair","type1":"DRAGON","evolvesToId":149},
              {"pokeId":149,"name":"Dragonite","type1":"DRAGON","evolvesToId":0}
            ]
            """));
        c.DefinirElos(new Dictionary<int, int> { [479] = 1479, [555] = 9999, [273] = 8479 });
        c.DefinirRamos(new Dictionary<int, IReadOnlyList<int>> { [479] = [1479, 8479, 12479], [554] = [555, 8555] });
        c.DefinirChancesPedra(new Dictionary<int, double> { [274] = 0.002, [275] = 0.005 });
        return c;
    }

    [Theory]
    [InlineData(479, "Thunder Stone", 0.002)]
    [InlineData(1479, "Leaf Stone", 0.0035)]
    [InlineData(8479, "Fire Stone", 0.0035)]
    [InlineData(554, "Fire Stone", 0.002)]
    [InlineData(555, "Fire Stone", 0.0035)]
    [InlineData(8555, "Enigma Stone", 0.0035)]
    [InlineData(273, "Leaf Stone", 0.002)]
    [InlineData(274, "Leaf Stone", 0.002)]
    [InlineData(275, "Darkness Stone", 0.005)]
    [InlineData(2011, "Ancient Stone", 0.005)]
    [InlineData(149, "Ancient Stone", 0.005)]
    public void Pedras_seguem_os_ramos_e_a_tabela_de_Hoenn_do_jogo(int pokeId, string pedra, double chance)
    {
        var r = Economia.PedrasPorAbate(NovaHunt(new EspecieHunt(pokeId, 1)), CatalogoComRamos());
        Perto(chance, r[pedra], 10);
    }

    [Fact]
    public void Estagio_conta_ramos_e_ignora_destino_fora_do_catalogo()
    {
        var e = Economia.EstagiosEvolutivos(CatalogoComRamos());
        Assert.Equal(new EstagioEvolutivo(0, 2), e[479]);
        Assert.Equal(new EstagioEvolutivo(1, 2), e[8479]);
        Assert.Equal(new EstagioEvolutivo(1, 2), e[555]);
        Assert.Equal(new EstagioEvolutivo(0, 3), e[273]);
        Assert.Equal(40, Economia.TetoDeCaptura(479, e));
    }

    [Fact]
    public void Fragmento_de_ovo_shiny_por_degrau_a_partir_do_nivel_5000_nunca_no_Outland()
    {
        Assert.Equal(0, Economia.ChanceFragmentoOvoShiny(4999));
        Perto(1.0 / 150_000, Economia.ChanceFragmentoOvoShiny(5000), 15);
        Perto(1.0 / 150_000 * 1.04, Economia.ChanceFragmentoOvoShiny(5400), 15);
        Perto(1.0 / 150_000 * (1 + 0.04 * 31), Economia.ChanceFragmentoOvoShiny(200_000), 15);
        Assert.Equal(0, Economia.ChanceFragmentoOvoShiny(6000, "outland"));
    }
}
