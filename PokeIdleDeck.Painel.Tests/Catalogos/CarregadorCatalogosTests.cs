using System.Text.Json.Nodes;
using PokeIdleDeck.Painel.Catalogos;
using PokeIdleDeck.Painel.Configuracao;
using PokeIdleDeck.Painel.Registro;
using static PokeIdleDeck.Painel.Tests.Fixture;

namespace PokeIdleDeck.Painel.Tests.Catalogos;

public class CarregadorCatalogosTests
{
    private const string Planilha = "\nexport const GOLPES_X = {\n  69: [\n    ['Power Whip', 'GRASS', 'PHYSICAL', 120],\n  ],\n};\nconst TABELAS = [\n  GOLPES_X,\n];\n";

    private static readonly ConfigJogo Jogo = ConfigPainel.Padrao.Jogo;
    private static readonly int EspeciesSemFixture = Jogo.AssetsEspecies.Count - 1;

    private sealed class Fontes(params string[] falhar) : IFontesCatalogo
    {
        private readonly Dictionary<string, JsonNode> _json = new()
        {
            [Jogo.AssetsEspecies[0]] = Json("creatures.json"),
            [Jogo.AssetItens] = Json("items.json"),
            [Jogo.AssetOverrides] = J("""{"overrides":[{"pokeId":74,"baseDef":200}]}"""),
        };

        public Task<JsonNode?> BaixarJsonAsync(string caminho, CancellationToken ct) =>
            falhar.Contains(caminho) || !_json.TryGetValue(caminho, out var j)
                ? Task.FromException<JsonNode?>(new HttpRequestException("HTTP 404 em " + caminho))
                : Task.FromResult<JsonNode?>(j.DeepClone());

        public Task<string> BaixarTextoAsync(string caminho, CancellationToken ct) =>
            falhar.Contains(caminho)
                ? Task.FromException<string>(new HttpRequestException("HTTP 500 em " + caminho))
                : Task.FromResult(Planilha);
    }

    [Fact]
    public async Task Monta_especies_com_overrides_golpes_das_planilhas_e_golpes_600_e_itens()
    {
        var log = new LogMemoria();
        var (especies, itens) = await CarregadorCatalogos.CarregarAsync(Jogo, new Fontes(), log, CancellationToken.None);
        Assert.Equal(200, especies.Obter(74)!.Bases!.Def);
        Assert.Equal(new[] { "Power Whip" }, especies.Obter(69)!.Golpes.Select(g => g.Nome));
        Assert.Equal("Potion", itens.Obter(11)!.Name);
        Assert.Contains("Catálogos carregados", log.Mensagens(NivelLog.Info));
        Assert.Equal(EspeciesSemFixture, log.Mensagens(NivelLog.Warn).Count);
    }

    [Fact]
    public async Task Segue_com_o_que_conseguiu_baixar_quando_um_asset_falha()
    {
        var log = new LogMemoria();
        var (especies, _) = await CarregadorCatalogos.CarregarAsync(Jogo, new Fontes(Jogo.AssetGolpes, Jogo.AssetOverrides), log, CancellationToken.None);
        Assert.Equal(new[] { "Vine Whip", "Poison Powder" }, especies.Obter(69)!.Golpes.Select(g => g.Nome));
        Assert.Equal(EspeciesSemFixture + 2, log.Mensagens(NivelLog.Warn).Count);
    }
}
