using PokeIdleDeck.Painel.Analise;
using PokeIdleDeck.Painel.Apresentacao;

namespace PokeIdleDeck.Painel.Tests.Apresentacao;

public class VistaMercadoFonteTests
{
    [Theory]
    [InlineData(FontePreco.VendasEstrito, 3, "vendas · 3")]
    [InlineData(FontePreco.VendasGrupo, 7, "grupo · 7")]
    [InlineData(FontePreco.Anuncios, 1, "anúncios · 1")]
    public void Fonte_curta_diz_o_degrau_e_as_amostras(FontePreco fonte, int amostras, string esperado) =>
        Assert.Equal(esperado, VistaMercado.TextoFonteCurto(new EstimativaPreco(50_000_000, fonte, amostras, [])));

    [Fact]
    public void Justo_limitado_por_anuncio_aparece_na_fonte()
    {
        var p = new EstimativaPreco(35_000_000, FontePreco.VendasEstrito, 3, []) { Teto = 35_000_000 };
        Assert.Equal("menor anúncio", VistaMercado.TextoFonteCurto(p));
        Assert.Contains("limitado pelo anúncio mais barato", VistaMercado.TextoFonte(p));
    }
}
