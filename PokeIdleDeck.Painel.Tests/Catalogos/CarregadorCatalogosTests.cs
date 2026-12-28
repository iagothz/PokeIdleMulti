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
        public Dictionary<string, string> Textos { get; } = new()
        {
            [Jogo.AssetGolpes] = Planilha,
            [Jogo.AssetElosEvolutivos] = "export const CADEIAS_TRUNCADAS = {\n  74: { para: 69, nivel: 100 },\n};\n",
            [Jogo.AssetRamosEvolutivos] = "export const EVOLUCOES_RAMIFICADAS = {\n  69: [{ para: 70, nivel: 100 }, { para: 74, nivel: 100 }],\n};\n",
            [Jogo.AssetPedrasHoenn] = "export const ECONOMIA_HOENN = new Map([\n  [74, [100, 200]],\n]);\n",
        };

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
                : Task.FromResult(Textos[caminho]);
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
    public async Task Liga_evolucoes_e_chances_de_pedra_das_tabelas_do_jogo()
    {
        var log = new LogMemoria();
        var (especies, _) = await CarregadorCatalogos.CarregarAsync(Jogo, new Fontes(), log, CancellationToken.None);
        Assert.Contains(74, especies.Destinos(69));
        Assert.Equal(0.002, especies.ChancePedra(74));
        Assert.Null(especies.ChancePedra(69));
    }

    [Fact]
    public async Task Avisa_quando_a_tabela_do_jogo_muda_de_formato()
    {
        var log = new LogMemoria();
        var fontes = new Fontes();
        fontes.Textos[Jogo.AssetPedrasHoenn] = "export const OUTRO_NOME = 1;";
        var (especies, _) = await CarregadorCatalogos.CarregarAsync(Jogo, fontes, log, CancellationToken.None);
        Assert.Null(especies.ChancePedra(74));
        Assert.Contains("Tabela do jogo vazia ou em formato desconhecido", log.Mensagens(NivelLog.Warn));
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
