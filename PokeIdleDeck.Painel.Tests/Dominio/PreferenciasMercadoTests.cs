using PokeIdleDeck.Painel.Dominio;

namespace PokeIdleDeck.Painel.Tests.Dominio;

public class PreferenciasMercadoTests
{
    private static PreferenciasMercado Ler(string json) => PreferenciasMercado.Ler(Fixture.J(json));

    [Fact]
    public void Padrao_limites_e_valores_invalidos()
    {
        Assert.Equal(new PreferenciasMercado(15, 1, 3, 14, null, null, 60), PreferenciasMercado.Padrao);
        Assert.Equal(PreferenciasMercado.Padrao, PreferenciasMercado.Ler(null));
        Assert.Equal(1, Ler("""{"diasAnuncio":0}""").DiasAnuncio);
        Assert.Equal(30, Ler("""{"diasAnuncio":45}""").DiasAnuncio);
        Assert.Equal(1, Ler("""{"paginasMax":0}""").PaginasMax);
        Assert.Equal(200, Ler("""{"paginasMax":999}""").PaginasMax);
        Assert.Equal(15, Ler("""{"margemMinimaPct":-5}""").MargemMinimaPct);
        Assert.Equal(3, Ler("""{"amostrasMinimas":"x"}""").AmostrasMinimas);
        var p = Ler("""{"precoMin":1e6,"precoMax":-1}""");
        Assert.Equal(1_000_000, p.PrecoMin);
        Assert.Null(p.PrecoMax);
    }

    [Fact]
    public void Preco_acima_de_15_digitos_fica_no_teto_amostras_e_dias_de_vendas_limitados()
    {
        Assert.Equal(999_999_999_999_999, PreferenciasMercado.PrecoMaximo);
        var p = Ler("""{"precoMax":5e15,"precoMin":2.7e15}""");
        Assert.Equal(PreferenciasMercado.PrecoMaximo, p.PrecoMax);
        Assert.Equal(PreferenciasMercado.PrecoMaximo, p.PrecoMin);
        Assert.Equal(12_345_678, Ler("""{"precoMax":12345678.9}""").PrecoMax);
        Assert.Equal(100, Ler("""{"amostrasMinimas":500}""").AmostrasMinimas);
        Assert.Equal(1, Ler("""{"amostrasMinimas":0}""").AmostrasMinimas);
        Assert.Equal(1, Ler("""{"diasVendas":0}""").DiasVendas);
        Assert.Equal(60, Ler("""{"diasVendas":90}""").DiasVendas);
    }
}
