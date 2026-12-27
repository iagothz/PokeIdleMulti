using PokeIdleDeck.Painel.Analise;
using PokeIdleDeck.Painel.Apresentacao;
using PokeIdleDeck.Painel.Dominio;
using PokeIdleDeck.Painel.Mercado;

namespace PokeIdleDeck.Painel.Tests.Apresentacao;

public class VistaMercadoCompraTests
{
    private static ModeloMercado Modelo(StatusCompra? compra = null) => new(
        new ProgressoVarredura(FaseVarredura.Parada, 0, 0, 0, 0, 0, false, null),
        [new Oportunidade(
            new AnuncioMercado(new FichaMercado { EspecieId = 69, Nome = "Bellsprout", Nivel = 120 }) { Id = "7", Preco = 800_000 },
            new EstimativaPreco(1_500_000, FontePreco.VendasEstrito, 5, []),
            375_000,
            46.9)],
        [],
        null,
        new TotaisMercado(1, 5),
        null,
        PreferenciasMercado.Padrao)
    {
        Compra = compra ?? new StatusCompra("Compra automática desligada.", 0, []),
    };

    [Fact]
    public void Confirmacao_da_compra_mostra_nome_preco_e_margem()
    {
        var linha = VistaMercado.Montar(Modelo(), TimeZoneInfo.Utc).Oportunidades.Single();
        Assert.Equal(800_000, linha.Preco);
        Assert.Contains("Bellsprout", linha.Confirmacao);
        Assert.Contains("nível 120", linha.Confirmacao);
        Assert.Contains("800.000 Coins", linha.Confirmacao);
        Assert.Contains("375 mil", linha.Confirmacao.Replace('\u00a0', ' '));
        Assert.Contains("47%", linha.Confirmacao);
    }

    [Fact]
    public void Linha_traz_a_fonte_curta_do_valor_justo() =>
        Assert.Equal("vendas · 5", VistaMercado.Montar(Modelo(), TimeZoneInfo.Utc).Oportunidades.Single().FonteCurta);

    [Fact]
    public void Mostra_a_situacao_e_as_ultimas_compras()
    {
        var v = VistaMercado.Montar(Modelo(new StatusCompra("Gasto", 800_000,
        [
            new CompraRegistrada("7", "Bellsprout", 69, 120, 800_000, 0, SituacaoCompra.Comprada, true),
            new CompraRegistrada("8", "Oddish", 43, 100, 300_000, 0, SituacaoCompra.NaoComprada, false, "x"),
            new CompraRegistrada("9", "Abra", 63, 100, 300_000, 0, SituacaoCompra.Pendente, false),
        ], "Comprado.", true)), TimeZoneInfo.Utc);
        Assert.Equal("Gasto", v.TextoCompra);
        Assert.Equal("Comprado.", v.MensagemCompra);
        Assert.False(v.PodeComprar);
        Assert.Equal(3, v.Compras.Count);
        Assert.Contains("comprado", v.Compras[0]);
        Assert.Contains("não comprado", v.Compras[1]);
        Assert.Contains("conferindo", v.Compras[2]);
        Assert.Contains("Gasto", v.Textos());
    }

    [Fact]
    public void Campos_da_compra_aceitam_vazio_e_a_margem_nao_fica_abaixo_de_um()
    {
        var p = PreferenciasMercado.Padrao;
        Assert.Equal("", VistaMercado.ValorCampo(p, CampoMercado.PrecoMaxCompra));
        Assert.Equal("", VistaMercado.ValorCampo(p, CampoMercado.GastoMaxDia));
        Assert.Equal("", VistaMercado.ValorCampo(p, CampoMercado.ReservaGold));
        Assert.Equal("30", VistaMercado.ValorCampo(p, CampoMercado.MargemCompra));
        p = VistaMercado.AplicarCampo(p, CampoMercado.PrecoMaxCompra, "1000000");
        p = VistaMercado.AplicarCampo(p, CampoMercado.GastoMaxDia, "2000000");
        p = VistaMercado.AplicarCampo(p, CampoMercado.ReservaGold, "0");
        p = VistaMercado.AplicarCampo(p, CampoMercado.MargemCompra, "45");
        Assert.Equal((1_000_000L, 2_000_000L, 0L, 45d), (p.PrecoMaxCompra, p.GastoMaxDia, p.ReservaGold, p.MargemCompraPct));
        Assert.Null(VistaMercado.AplicarCampo(p, CampoMercado.GastoMaxDia, "").GastoMaxDia);
        Assert.Null(VistaMercado.AplicarCampo(p, CampoMercado.ReservaGold, "abc").ReservaGold);
        Assert.Equal(45, VistaMercado.AplicarCampo(p, CampoMercado.MargemCompra, "0").MargemCompraPct);
    }

    [Theory]
    [InlineData("1.500.000", 1_500_000)]
    [InlineData("1,5", 1)]
    [InlineData("1.5", 1)]
    [InlineData("1 500 000", 1_500_000)]
    public void Valores_em_coins_com_separador_de_milhar_nao_viram_outro_valor(string texto, long esperado) =>
        Assert.Equal(esperado, VistaMercado.AplicarCampo(PreferenciasMercado.Padrao, CampoMercado.PrecoMaxCompra, texto).PrecoMaxCompra);
}
