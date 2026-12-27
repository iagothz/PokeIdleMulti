using PokeIdleDeck.Painel.Apresentacao;

namespace PokeIdleDeck.Painel.Tests.Apresentacao;

public sealed class CacheMetaTests
{
    [Fact]
    public void Mesma_chave_dentro_da_validade_nao_recalcula()
    {
        long agora = 0;
        var calculos = 0;
        var cache = new CacheMeta(() => agora, 5_000);
        ResultadoMeta? Calcular()
        {
            calculos++;
            return new ResultadoMeta($"r{calculos}", "");
        }
        Assert.Equal("r1", cache.Obter("Treinador|150|120", Calcular)!.Faltam);
        agora = 4_000;
        Assert.Equal("r1", cache.Obter("Treinador|150|120", Calcular)!.Faltam);
        Assert.Equal("r2", cache.Obter("Treinador|151|120", Calcular)!.Faltam);
        agora = 9_001;
        Assert.Equal("r3", cache.Obter("Treinador|151|120", Calcular)!.Faltam);
        Assert.Equal(3, calculos);
    }
}
