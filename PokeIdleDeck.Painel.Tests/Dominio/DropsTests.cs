using System.Text.Json.Nodes;
using PokeIdleDeck.Painel.Dominio;

namespace PokeIdleDeck.Painel.Tests.Dominio;

public class DropsTests
{
    [Fact]
    public void Le_chances_tiers_e_bosses_do_welcome_com_padroes_do_jogo()
    {
        var p = Drops.LerParametros(JsonNode.Parse("""
            {
              "chanceBossToken": 0.0002,
              "bicicletas": {"fragmento": {"chanceDrop": 0.00001, "itemId": 70013}},
              "shinyStone": {"chanceDrop": "x", "fragmentoId": 70012},
              "outlandTiers": [
                {"tier": 102, "nivel": 500, "mult": 1.1},
                {"tier": 101, "numero": 1, "rotulo": "Outland 1", "nivel": 150, "mult": 1},
                {"tier": "x"}
              ],
              "bossesCatalogo": [
                {
                  "key": "articuno", "nome": "Articuno", "posicao": 0,
                  "entrada": {"itemId": 70000, "qtd": 3, "nome": "Bronze Boss Token"},
                  "dropsDetalhe": [{"itemId": 59194, "nome": "TM Disk Piece", "chance": 0.01}, {"lixo": 1}],
                  "dropsDetalhePorPremio": {"mega": [{"itemId": 70014, "nome": "Mega", "chance": null}]}
                },
                {"sem": "key"}
              ]
            }
            """));
        Assert.Equal(new (long, double)[] { (70000, 0.0002), (70011, 0.000004), (70012, 0.000004), (70013, 0.00001), (70018, 0.000004) },
            p.Outland.Select(f => (f.ItemId, f.Chance)).ToArray());
        Assert.Equal(new[] { (101, "Outland 1"), (102, "Outland 2") }, p.Tiers.Select(t => (t.Tier, t.Rotulo)).ToArray());
        var boss = Assert.Single(p.Bosses);
        Assert.Equal("articuno", boss.Key);
        Assert.Equal("Articuno", boss.Nome);
        Assert.Equal(0, boss.Posicao);
        Assert.Null(boss.Nivel);
        Assert.Equal(new EntradaBoss(70000, 3, "Bronze Boss Token"), boss.Entrada);
        Assert.Equal(new[] { new DropBoss(59194, "TM Disk Piece", 0.01, 1) }, boss.Drops);
        Assert.Equal(new[] { "mega" }, boss.DropsPorPremio.Keys);
        Assert.Equal(new[] { new DropBoss(70014, "Mega", null, 1) }, boss.DropsPorPremio["mega"]);
        Assert.Equal(40, ParametrosDrops.Padrao.Tiers.Count);
        var ultimo = ParametrosDrops.Padrao.Tiers[^1];
        Assert.Equal((140, 65_000d, 20d), (ultimo.Tier, ultimo.Nivel, ultimo.Mult));
    }
}
