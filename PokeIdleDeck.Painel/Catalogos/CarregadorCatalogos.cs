using PokeIdleDeck.Painel.Configuracao;
using PokeIdleDeck.Painel.Dominio;
using PokeIdleDeck.Painel.Registro;

namespace PokeIdleDeck.Painel.Catalogos;

public static class CarregadorCatalogos
{
    public static async Task<(CatalogoEspecies Especies, CatalogoItens Itens)> CarregarAsync(ConfigJogo jogo, IFontesCatalogo fontes, ILogPainel log, CancellationToken ct)
    {
        var especies = new CatalogoEspecies();
        var itens = new CatalogoItens();

        async Task<T?> Tentar<T>(string caminho, Func<string, CancellationToken, Task<T>> baixar) where T : class?
        {
            try
            {
                return await baixar(caminho, ct).ConfigureAwait(false);
            }
            catch (Exception erro) when (erro is not OperationCanceledException || !ct.IsCancellationRequested)
            {
                log.Warn("Catálogo indisponível", new Dictionary<string, object?> { ["caminho"] = caminho, ["erro"] = erro.Message });
                return null;
            }
        }

        async Task<IReadOnlyDictionary<int, T>> Tabela<T>(string caminho, Func<string, IReadOnlyDictionary<int, T>> ler)
        {
            if (await Tentar(caminho, fontes.BaixarTextoAsync).ConfigureAwait(false) is not { } texto)
                return new Dictionary<int, T>();
            var tabela = ler(texto);
            if (tabela.Count == 0)
                log.Warn("Tabela do jogo vazia ou em formato desconhecido", new Dictionary<string, object?> { ["caminho"] = caminho });
            return tabela;
        }

        var listas = Task.WhenAll(jogo.AssetsEspecies.Select(c => Tentar(c, fontes.BaixarJsonAsync)));
        var jsonItens = Tentar(jogo.AssetItens, fontes.BaixarJsonAsync);
        var overrides = Tentar(jogo.AssetOverrides, fontes.BaixarJsonAsync);
        var planilha = Tentar(jogo.AssetGolpes, fontes.BaixarTextoAsync);
        var elos = Tabela(jogo.AssetElosEvolutivos, TabelasDoJogo.LerElos);
        var ramos = Tabela(jogo.AssetRamosEvolutivos, TabelasDoJogo.LerRamos);
        var pedrasHoenn = Tabela(jogo.AssetPedrasHoenn, TabelasDoJogo.LerPedrasHoenn);
        await Task.WhenAll(listas, jsonItens, overrides, planilha, elos, ramos, pedrasHoenn).ConfigureAwait(false);

        foreach (var lista in listas.Result)
            if (lista is not null)
                especies.AdicionarJson(lista);
        if (jsonItens.Result is { } ji)
            itens.AdicionarJson(ji);
        var comOverride = overrides.Result is { } ov ? especies.AplicarOverridesJson(ov) : 0;
        var planilhas = planilha.Result is { } texto ? GolpesPlanilhas.Ler(texto) : null;
        var comGolpes = planilhas is null ? 0 : especies.SubstituirGolpes(planilhas.Golpes);
        especies.CompletarGolpesEspeciais(planilhas?.Fechadas ?? new HashSet<int>());
        especies.DefinirElos(elos.Result);
        especies.DefinirRamos(ramos.Result);
        especies.DefinirChancesPedra(pedrasHoenn.Result);
        log.Info("Catálogos carregados", new Dictionary<string, object?>
        {
            ["especies"] = especies.Tamanho,
            ["comOverride"] = comOverride,
            ["comGolpesDasPlanilhas"] = comGolpes,
            ["elosEvolutivos"] = elos.Result.Count,
            ["ramosEvolutivos"] = ramos.Result.Count,
            ["pedrasHoenn"] = pedrasHoenn.Result.Count,
        });
        return (especies, itens);
    }
}
