using System.Text.Json.Nodes;
using PokeIdleDeck.Painel.Analise;
using PokeIdleDeck.Painel.Dominio;

namespace PokeIdleDeck.Painel.Tests.Analise;

public class BestiarioTests
{
    private const long Hora = 3_600_000;
    private static readonly CatalogoEspecies Catalogo = CriarCatalogo();

    private static CatalogoEspecies CriarCatalogo()
    {
        var c = new CatalogoEspecies();
        c.AdicionarJson(JsonNode.Parse("""
            {"creatures":[
              {"pokeId":4,"name":"Charmander","type1":"FIRE"},
              {"pokeId":6,"name":"Charizard","type1":"FIRE","type2":"FLYING"},
              {"pokeId":16,"name":"Pidgey","type1":"NORMAL","type2":"FLYING"},
              {"pokeId":167,"name":"Spinarak","type1":"BUG","type2":"POISON"},
              {"pokeId":13004,"name":"Charmander Orre","type1":"FIRE"}
            ]}
            """));
        return c;
    }

    private static Hunt NovaHunt(string slug, double nivel, int[] ids, string? area = null) =>
        new(slug, slug.ToUpperInvariant(), nivel, area, null, ids.Select(i => new EspecieHunt(i, 1)).ToList());

    private static SessaoRitmo Sessao(string slug, double horas, double abates, params (string Id, double Qtd)[] spawns) =>
        new(slug, slug.ToUpperInvariant(), horas * Hora, abates, spawns.ToDictionary(s => s.Id, s => s.Qtd));

    private static readonly Hunt[] Hunts =
    [
        NovaHunt("charmander", 1, [4, 16]),
        NovaHunt("charizard", 300, [6, 13004]),
        NovaHunt("spinarak", 50, [167]),
        NovaHunt("fora", 10, [167, 6], "outland"),
    ];

    private static void Perto(double esperado, double atual, int casas = 2) =>
        Assert.True(Math.Abs(esperado - atual) < Math.Pow(10, -casas) / 2, $"esperado {esperado}, veio {atual}");

    [Fact]
    public void Vale_o_maior_degrau_alcancado()
    {
        Assert.Equal(0, Bestiario.DegrauDoBestiario(24_999));
        Assert.Equal(1, Bestiario.DegrauDoBestiario(25_000));
        Assert.Equal(2, Bestiario.DegrauDoBestiario(99_999));
        Assert.Equal(3, Bestiario.DegrauDoBestiario(150_000));
        Assert.Equal(0, Bestiario.BpDaEspecie(0));
        Assert.Equal(15, Bestiario.BpDaEspecie(60_000));
        Assert.Equal(50, Bestiario.BpDaEspecie(100_000));
        Assert.Equal(new DegrauBestiario(50_000, 15), Bestiario.ProximoDegrau(30_000));
        Assert.Null(Bestiario.ProximoDegrau(100_000));
    }

    [Fact]
    public void Soma_os_bonus_das_duas_tipagens_do_alvo_em_pontos_base()
    {
        Perto(1.0065, Bestiario.MultBestiario(new Dictionary<string, double> { ["FIRE"] = 50, ["FLYING"] = 15 }, ["FIRE", "FLYING"]));
        Perto(1.005, Bestiario.MultBestiario(new Dictionary<string, double> { ["FIRE"] = 50 }, ["FIRE", "FIRE"]));
        Assert.Equal(1, Bestiario.MultBestiario(new Dictionary<string, double>(), ["WATER"]));
    }

    [Fact]
    public void A_chave_da_pokedex_junta_as_formas_regionais_a_especie_base()
    {
        Assert.Equal(4, Bestiario.ChaveBestiario(4));
        Assert.Equal(4, Bestiario.ChaveBestiario(13004));
        Assert.Null(Bestiario.ChaveBestiario(0));
    }

    [Fact]
    public void Le_os_abates_da_pokedex()
    {
        var m = Bestiario.LerAbatesDex(JsonNode.Parse("""{"4":{"k":30000,"c":1},"16":{"k":"12"},"x":{"k":9},"20":null}"""));
        Assert.Equal([(4, 30_000d), (16, 12d)], m.Select(kv => (kv.Key, kv.Value)));
        Assert.Empty(Bestiario.LerAbatesDex(null));
    }

    [Fact]
    public void Soma_os_bonus_por_tipo_e_conta_as_especies_com_bonus()
    {
        var r = Bestiario.Montar(new EntradaBestiario(Hunts, Catalogo, JsonNode.Parse("""{"4":{"k":60000},"6":{"k":100000},"167":{"k":13146}}"""), []));
        TipoBestiario De(string t) => r.Tipos.Single(x => x.Tipo == t);
        Assert.Equal(18, r.Tipos.Count);
        Assert.Equal(new TipoBestiario("FIRE", 65, 2, 2), De("FIRE"));
        Assert.Equal(new TipoBestiario("FLYING", 50, 1, 2), De("FLYING"));
        Assert.Equal(new TipoBestiario("BUG", 0, 0, 1), De("BUG"));
        Assert.Equal([4, 6, 16, 167], r.Especies.Select(e => e.Chave).Order());
    }

    [Fact]
    public void Ordena_pelo_que_falta_e_estima_o_tempo_pelo_ritmo_das_sessoes()
    {
        var r = Bestiario.Montar(new EntradaBestiario(Hunts, Catalogo, JsonNode.Parse("""{"4":{"k":24000},"167":{"k":13146},"16":{"k":400}}"""),
        [
            Sessao("spinarak", 2, 2_000, ("167", 2_000)),
            Sessao("charmander", 1, 600, ("4", 300), ("16", 300)),
            Sessao("charmander", 1, 400, ("4", 100), ("16", 100)),
        ]));
        var primeiro = r.Proximos[0];
        var segundo = r.Proximos[1];
        Assert.Equal((4, 1_000d, new DegrauBestiario(25_000, 5), "charmander", 250d), (primeiro.Chave, primeiro.Faltam!.Value, primeiro.Proximo!, primeiro.Ritmo!.Slug, primeiro.Ritmo.AbatesH));
        Assert.Equal(4 * Hora, primeiro.EtaMs);
        Assert.Equal((167, 11_854d, 1_000d), (segundo.Chave, segundo.Faltam!.Value, segundo.Ritmo!.AbatesH));
        Assert.Null(r.Proximos.Single(e => e.Chave == 6).Ritmo);
        Assert.Null(r.Proximos.Single(e => e.Chave == 6).EtaMs);
    }

    [Fact]
    public void Especie_completa_sai_da_lista_de_proximos()
    {
        var r = Bestiario.Montar(new EntradaBestiario(Hunts, Catalogo, JsonNode.Parse("""{"6":{"k":120000}}"""), []));
        Assert.DoesNotContain(r.Proximos, e => e.Chave == 6);
        var seis = r.Especies.Single(e => e.Chave == 6);
        Assert.Equal((3, 50d), (seis.Degrau, seis.Bp));
    }
}
