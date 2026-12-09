using PokeIdleDeck.Painel.Apresentacao;

namespace PokeIdleDeck.Painel.Tests.Apresentacao;

public class FormatarTests
{
    [Theory]
    [InlineData(9999, "9.999")]
    [InlineData(10000, "10 mil")]
    [InlineData(12345, "12,3 mil")]
    [InlineData(99950, "100 mil")]
    [InlineData(123456, "123,5 mil")]
    [InlineData(999999, "1 mi")]
    [InlineData(1234567, "1,2 mi")]
    [InlineData(-45678, "-45,7 mil")]
    [InlineData(-999999, "-1 mi")]
    [InlineData(2500000000, "2,5 bi")]
    [InlineData(1.5e12, "1,5 tri")]
    [InlineData(9.99e14, "999 tri")]
    [InlineData(1e15, "1000 tri")]
    public void Curto_compacta_a_partir_de_10_mil(double v, string esperado) => Assert.Equal(esperado, Formatar.Curto(v));

    [Theory]
    [InlineData(1234, "1.234")]
    [InlineData(99999, "99.999")]
    [InlineData(0.5, "1")]
    [InlineData(1.5, "2")]
    [InlineData(2.5, "3")]
    [InlineData(-0.4, "-0")]
    [InlineData(123456, "123,5 mil")]
    [InlineData(100000, "100 mil")]
    public void Numero_compacta_a_partir_de_100_mil(double v, string esperado) => Assert.Equal(esperado, Formatar.Numero(v));

    [Fact]
    public void Nulo_ou_nao_finito_vira_traco()
    {
        Assert.Equal("—", Formatar.Numero(null));
        Assert.Equal("—", Formatar.Numero(double.NaN));
        Assert.Equal("—", Formatar.Curto(double.PositiveInfinity));
        Assert.Equal("—", Formatar.Fracao(null));
        Assert.Equal("—", Formatar.Chance(null));
        Assert.Equal("—", Formatar.Quantidade(double.NaN));
    }

    [Theory]
    [InlineData(0.125, "0,13")]
    [InlineData(1.005, "1,01")]
    [InlineData(1234.5678, "1.234,57")]
    [InlineData(3, "3")]
    [InlineData(-0.004, "-0")]
    public void Fracao_ate_duas_casas(double v, string esperado) => Assert.Equal(esperado, Formatar.Fracao(v));

    [Theory]
    [InlineData(0, "0s")]
    [InlineData(59_000, "59s")]
    [InlineData(61_000, "1min 01s")]
    [InlineData(600_000, "10min")]
    [InlineData(3_660_000, "1h 01min")]
    [InlineData(90_000_000, "1d 01h")]
    [InlineData(-5, "0s")]
    public void Duracao_em_unidades(double ms, string esperado) => Assert.Equal(esperado, Formatar.Duracao(ms));

    [Theory]
    [InlineData(1500, "+1.500")]
    [InlineData(0.4, "0")]
    [InlineData(-10, "-10")]
    [InlineData(25000, "+25 mil")]
    public void Com_sinal_so_soma_quando_positivo_apos_arredondar(double v, string esperado) => Assert.Equal(esperado, Formatar.ComSinal(v));

    [Theory]
    [InlineData(0.12345, "12,3%")]
    [InlineData(0.05, "5%")]
    [InlineData(0.9995, "100%")]
    public void Chance_em_tres_algarismos(double p, string esperado) => Assert.Equal(esperado, Formatar.Chance(p));

    [Theory]
    [InlineData(0.0012345, "0,00123")]
    [InlineData(5, "5")]
    [InlineData(0.5, "0,5")]
    [InlineData(1234.5, "1.235")]
    [InlineData(12345, "12,3 mil")]
    public void Quantidade_pequena_em_tres_algarismos(double v, string esperado) => Assert.Equal(esperado, Formatar.Quantidade(v));
}
