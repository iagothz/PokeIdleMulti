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

        var listas = Task.WhenAll(jogo.AssetsEspecies.Select(c => Tentar(c, fontes.BaixarJsonAsync)));
        var jsonItens = Tentar(jogo.AssetItens, fontes.BaixarJsonAsync);
        var overrides = Tentar(jogo.AssetOverrides, fontes.BaixarJsonAsync);
        var planilha = Tentar(jogo.AssetGolpes, fontes.BaixarTextoAsync);
        await Task.WhenAll(listas, jsonItens, overrides, planilha).ConfigureAwait(false);

        foreach (var lista in listas.Result)
            if (lista is not null)
                especies.AdicionarJson(lista);
        if (jsonItens.Result is { } ji)
            itens.AdicionarJson(ji);
        var comOverride = overrides.Result is { } ov ? especies.AplicarOverridesJson(ov) : 0;
        var planilhas = planilha.Result is { } texto ? GolpesPlanilhas.Ler(texto) : null;
        var comGolpes = planilhas is null ? 0 : especies.SubstituirGolpes(planilhas.Golpes);
        especies.CompletarGolpesEspeciais(planilhas?.Fechadas ?? new HashSet<int>());
        log.Info("Catálogos carregados", new Dictionary<string, object?>
        {
            ["especies"] = especies.Tamanho,
            ["comOverride"] = comOverride,
            ["comGolpesDasPlanilhas"] = comGolpes,
        });
        return (especies, itens);
    }
}
