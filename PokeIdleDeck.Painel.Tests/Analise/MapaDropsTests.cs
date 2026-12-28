using System.Text.Json.Nodes;
using PokeIdleDeck.Painel.Analise;
using PokeIdleDeck.Painel.Dominio;

namespace PokeIdleDeck.Painel.Tests.Analise;

public class MapaDropsTests
{
    private static CatalogoEspecies Catalogo()
    {
        var c = new CatalogoEspecies();
        c.AdicionarJson(JsonNode.Parse("""
            [{"pokeId":1,"name":"A","type1":"GRASS","evolvesToId":2,"loot":[{"name":"Rubber Ball","chance":50000,"minCount":1,"maxCount":3}]},
             {"pokeId":2,"name":"B","type1":"GRASS","type2":"FIRE","loot":[{"name":"Leaf Stone","chance":100000,"minCount":1,"maxCount":1}]}]
            """));
        return c;
    }

    private static Item? ItemPorNome(string n) => n.ToLowerInvariant() switch
    {
        "leaf stone" => new Item(10, "Leaf Stone", null, null),
        "bicycle fragment" => new Item(70013, "Bicycle Fragment", null, null),
        _ => null,
    };

    private const double PorAbateLeaf = 0.75 * 0.002 + 0.25 * 0.0035;

    private static ContextoDrops Contexto(TierOutland? tier = null) =>
        new(Catalogo(), ItemPorNome, ParametrosDrops.Padrao, tier ?? Drops.TiersOutlandPadrao[0]);

    private static Hunt H(string slug, double nivel, string? area = null) =>
        new(slug, slug.ToUpperInvariant(), nivel, area, null, new[] { new EspecieHunt(1, 3), new EspecieHunt(2, 1) });

    [Fact]
    public void As_especies_soltam_so_as_pedras_dos_tipos_ponderadas_pelos_pontos()
    {
        var d = MapaDrops.DropsDaHunt(H("h", 100), Contexto());
        Assert.Equal(["10", "nome:Fire Stone"], d.Select(x => x.Chave));
        Assert.Equal(PorAbateLeaf, d[0].Chance, 10);
        Assert.Equal(PorAbateLeaf, d[0].QtdPorAbate, 10);
        Assert.Null(d[1].ItemId);
        Assert.Equal("Fire Stone", d[1].Nome);
        Assert.Equal(0.25 * 0.0035, d[1].QtdPorAbate, 10);
        Assert.All(d, x => Assert.Equal(FonteDrop.Especie, x.Fonte));
    }

    [Fact]
    public void O_bonus_de_loot_aumenta_as_pedras_e_nao_os_exclusivos_nem_o_ovo()
    {
        static double Qtd(Hunt h, string chave, double bonus) =>
            MapaDrops.DropsDaHunt(h, Contexto() with { BonusLootPct = bonus }).Single(d => d.Chave == chave).QtdPorAbate;
        Assert.Equal(PorAbateLeaf * 1.25, Qtd(H("h", 5000), "10", 25), 10);
        Assert.Equal(Qtd(H("h", 5000), "70017", 0), Qtd(H("h", 5000), "70017", 25), 15);
        Assert.Equal(Qtd(H("out", 150, "outland"), "70013", 0), Qtd(H("out", 150, "outland"), "70013", 25), 15);
    }

    [Fact]
    public void Na_outland_soma_os_exclusivos_com_o_multiplicador_do_tier()
    {
        var d = MapaDrops.DropsDaHunt(H("out", 150, "outland"), Contexto(Drops.TiersOutlandPadrao[39]));
        var bike = d.First(x => x.Chave == "70013");
        Assert.Equal(FonteDrop.Outland, bike.Fonte);
        Assert.Equal("Bicycle Fragment", bike.Nome);
        Assert.Equal(0.000004 * 20, bike.Chance, 12);
        Assert.Equal(0.0001 * 20, d.First(x => x.Chave == "70000").Chance, 12);
    }

    [Fact]
    public void Fragmento_de_ovo_shiny_so_fora_da_outland_e_a_partir_do_nivel_5000()
    {
        Assert.Equal(0, MapaDrops.ChanceOvoShiny(H("x", 4999)));
        Assert.Equal(Drops.ChanceOvoShinyBase, MapaDrops.ChanceOvoShiny(H("x", 5000)), 15);
        Assert.Equal(Drops.ChanceOvoShinyBase * 1.04, MapaDrops.ChanceOvoShiny(H("x", 5400)), 15);
        Assert.Equal(0, MapaDrops.ChanceOvoShiny(H("x", 9000, "outland")));
        Assert.Contains(MapaDrops.DropsDaHunt(H("h", 5000), Contexto()), x => x.Fonte == FonteDrop.Ovo);
    }

    [Fact]
    public void Maior_liberado_pelo_nivel_do_treinador_ou_o_tier_escolhido()
    {
        var tiers = Drops.TiersOutlandPadrao;
        Assert.Equal(4, MapaDrops.TierEfetivo(tiers, null, 1100)?.Numero);
        Assert.Equal(1, MapaDrops.TierEfetivo(tiers, null, 10)?.Numero);
        Assert.Equal(1, MapaDrops.TierEfetivo(tiers, null, null)?.Numero);
        Assert.Equal(20, MapaDrops.TierEfetivo(tiers, 140, 10)?.Mult);
        Assert.Null(MapaDrops.TierEfetivo(tiers, 999, 10));
        Assert.Null(MapaDrops.TierEfetivo(Array.Empty<TierOutland>(), null, 10));
    }

    private static IReadOnlyList<LinhaMapaHunt> Linhas(IReadOnlyDictionary<string, double>? abates = null) =>
        MapaDrops.MapaPorHunt(new[] { H("baixa", 100), H("alta", 2000), H("out", 150, "outland") },
            abates ?? new Dictionary<string, double> { ["baixa"] = 1000, ["alta"] = 3000, ["out"] = 2000 },
            1500, Contexto(Drops.TiersOutlandPadrao[3]));

    [Fact]
    public void Converte_por_abate_em_por_hora_e_marca_o_que_esta_liberado()
    {
        var linhas = Linhas();
        Assert.Equal(new[] { ("baixa", true), ("alta", false), ("out", true) }, linhas.Select(l => (l.Slug, l.Liberada)));
        var leaf = linhas[0].Drops.First(d => d.Chave == "10");
        Assert.Equal(leaf.QtdPorAbate * 1000, leaf.PorHora!.Value, 6);
        Assert.Null(Linhas(new Dictionary<string, double>())[0].Drops[0].PorHora);
    }

    [Fact]
    public void Melhor_hunt_liberada_com_o_maior_por_hora_do_item()
    {
        var linhas = Linhas();
        Assert.Equal("out", MapaDrops.MelhorHuntParaItem("10", linhas)?.Linha.Slug);
        Assert.Equal("out", MapaDrops.MelhorHuntParaItem("70013", linhas)?.Linha.Slug);
        Assert.Null(MapaDrops.MelhorHuntParaItem("inexistente", linhas));
    }

    [Fact]
    public void Lista_onde_cai_do_maior_por_hora_e_os_bosses()
    {
        var linhas = Linhas();
        var bosses = new[] { new BossCatalogo("zapdos", "Zapdos", null, null, null, [new DropBoss(10, "Leaf Stone", 0.5, 2)], new Dictionary<string, IReadOnlyList<DropBoss>>()) };
        var onde = MapaDrops.MapaPorItem("10", linhas, bosses);
        Assert.Equal(["alta", "out", "baixa", "zapdos"], onde.Select(o => o is OndeCaiHunt h ? h.Slug : ((OndeCaiBoss)o).Key));
        var primeiro = Assert.IsType<OndeCaiHunt>(onde[0]);
        Assert.True(Math.Abs(1 / PorAbateLeaf - primeiro.AbatesAteUm!.Value) < 5e-7);
        Assert.Contains("Bicycle Fragment", MapaDrops.ItensDoMapa(linhas, bosses).Select(i => i.Nome));
    }

    [Fact]
    public void Ordem_das_hunts_no_mapa_por_item_liberadas_primeiro_depois_o_maior_por_hora()
    {
        static OndeCaiHunt H(string slug, bool liberada, double? porHora) =>
            new(slug, slug, 1, false, liberada, FonteDrop.Especie, 0.1, 0.1, 10, porHora);
        Assert.Equal(["c", "b", "d", "a"], MapaDrops.OrdenarOnde([H("a", false, 99), H("b", true, 1), H("c", true, 5), H("d", true, null)]).Select(o => o.Slug));
    }

    [Fact]
    public void O_por_hora_desconta_a_parte_do_dia_em_que_o_limite_ja_acabou()
    {
        var limites = new LimitesDoDia([new LimiteDrop(70013, 5000, 5000, 0.25), new LimiteDrop(70000, 10, 200_000)], 1);
        IReadOnlyList<DropPorHora> Da(LimitesDoDia? l) =>
            MapaDrops.MapaPorHunt([H("out", 150, "outland")], new Dictionary<string, double> { ["out"] = 2000 }, 1500, Contexto() with { Limites = l })[0].Drops;
        DropPorHora Um(LimitesDoDia? l, string chave) => Da(l).Single(d => d.Chave == chave);
        Assert.Equal(Um(null, "70013").PorHora!.Value * 0.25, Um(limites, "70013").PorHora!.Value, 12);
        Assert.Equal(Um(null, "70013").Chance, Um(limites, "70013").Chance);
        Assert.True(Um(limites, "70013").Limite!.Esgotado);
        Assert.Equal(Um(null, "70000").PorHora, Um(limites, "70000").PorHora);
        Assert.Null(Um(limites, "10").Limite);
    }
}
