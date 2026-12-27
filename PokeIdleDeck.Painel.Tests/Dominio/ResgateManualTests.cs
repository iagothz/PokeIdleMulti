using PokeIdleDeck.Painel.Dominio;

namespace PokeIdleDeck.Painel.Tests.Dominio;

public class ResgateManualTests
{
    private static readonly SaldoCanal Bom = new(DateTime.MinValue, 5690, 5000, 10, "Capture Boost (10h)", false, OfertaBonus.Tem, null);

    [Fact]
    public void Trava_SoUmResgatePorCanal()
    {
        var trava = new TravaCanais();
        var primeira = trava.Tentar("Rodil");
        Assert.NotNull(primeira);
        Assert.True(trava.Presa("rodil"));
        Assert.Null(trava.Tentar("RODIL"));
        using (var outro = trava.Tentar("yetz"))
            Assert.NotNull(outro);
        primeira.Dispose();
        primeira.Dispose();
        Assert.False(trava.Presa("rodil"));
        using var segunda = trava.Tentar("rodil");
        primeira.Dispose();
        Assert.True(trava.Presa("rodil"));
    }

    [Fact]
    public void Trava_SoltaQuandoDaErro()
    {
        var trava = new TravaCanais();
        void Falhar()
        {
            using var presa = trava.Tentar("a");
            throw new InvalidOperationException();
        }
        Assert.Throws<InvalidOperationException>(Falhar);
        Assert.False(trava.Presa("a"));
    }

    [Fact]
    public void Antes_PedeBonusEVinculo()
    {
        Assert.Contains("Escolha o bônus", ResgateManual.ImpedimentoDaConta(SiteLive.Kick, null, true, null));
        Assert.Contains("não está vinculada", ResgateManual.ImpedimentoDaConta(SiteLive.Kick, BonusLive.Xp, false, null));
        Assert.Contains("parado", ResgateManual.ImpedimentoDaConta(SiteLive.Kick, BonusLive.Xp, true, "os pontos voltaram"));
        Assert.Null(ResgateManual.ImpedimentoDaConta(SiteLive.Kick, BonusLive.Xp, true, null));
        Assert.Null(ResgateManual.ImpedimentoDaConta(SiteLive.Kick, BonusLive.Xp, null, null));
    }

    [Fact]
    public void Saldo_ImpedeSemPontosPausadoOuSemBonus()
    {
        Assert.Null(ResgateManual.ImpedimentoDoSaldo(Bom));
        Assert.Contains("Faltam 10 pontos", ResgateManual.ImpedimentoDoSaldo(Bom with { Pontos = 4990 }));
        Assert.Contains("pausado", ResgateManual.ImpedimentoDoSaldo(Bom with { Pausado = true }));
        Assert.Contains("não tem", ResgateManual.ImpedimentoDoSaldo(Bom with { Custo = null, Oferta = OfertaBonus.SemEste }));
        Assert.Contains("saldo: erro 429", ResgateManual.ImpedimentoDoSaldo(Bom with { Pontos = null, Custo = null, Problema = "saldo: erro 429" }));
        Assert.NotNull(ResgateManual.ImpedimentoDoSaldo(Bom with { Custo = null, Oferta = OfertaBonus.Desconhecida }));
        Assert.NotNull(ResgateManual.ImpedimentoDoSaldo(Bom with { Titulo = null }));
        Assert.NotNull(ResgateManual.ImpedimentoDoSaldo(Bom with { Custo = 0 }));
    }

    [Fact]
    public void Confirmacao_DizContaCanalBonusHorasCustoEQuantoSobra()
    {
        var t = ResgateManual.Confirmacao("Principal", SiteLive.Twitch, "rodil", BonusLive.Captura, Bom, true);
        foreach (var parte in new[] { "Principal", "rodil", "Twitch", "Captura", "10 h", "5.000", "690" })
            Assert.Contains(parte, t);
        Assert.DoesNotContain("não informou", t);
        Assert.Contains("não informou", ResgateManual.Confirmacao("P", SiteLive.Twitch, "rodil", BonusLive.Captura, Bom with { Horas = null }, null));
    }

    [Theory]
    [InlineData("""{"me":"123456","channelId":"99","refused":"NOT_ENOUGH_POINTS"}""", "NOT_ENOUGH_POINTS")]
    [InlineData("""{"me":"123456","status":403}""", "erro 403")]
    [InlineData("""{"me":"123456","error":"canal sem o bônus"}""", "canal sem o bônus")]
    [InlineData("""{"me":"123456","points":10}""", "o site não disse o motivo")]
    [InlineData("", "a página do canal não respondeu")]
    public void Motivo_NuncaLevaOsIdsDaConta(string json, string esperado) => Assert.Equal(esperado, ResgateManual.Motivo(json));

    [Theory]
    [InlineData("""{"points":690,"cost":500,"redeemed":true}""", DesfechoResgate.Resgatado)]
    [InlineData("""{"points":690,"cost":600,"changed":true}""", DesfechoResgate.Mudou)]
    [InlineData("""{"points":690,"cost":500,"redeemed":false,"status":400}""", DesfechoResgate.Recusado)]
    [InlineData("""{"points":690,"cost":500,"refused":"NOT_ENOUGH_POINTS"}""", DesfechoResgate.Recusado)]
    [InlineData("""{"points":690,"cost":500,"paused":true}""", DesfechoResgate.NaoFeito)]
    [InlineData("""{"points":690,"error":"canal sem o bônus"}""", DesfechoResgate.NaoFeito)]
    [InlineData("""{"error":"sem resposta da Kick: x"}""", DesfechoResgate.Incerto)]
    [InlineData("""{"points":690,"cost":500,"refused":"sem resposta"}""", DesfechoResgate.Incerto)]
    [InlineData("""{"error":"saldo: erro 500"}""", DesfechoResgate.NaoFeito)]
    [InlineData("""{"points":690,"cost":500,"refused":"service timeout","unsure":true}""", DesfechoResgate.Incerto)]
    [InlineData("""{"points":690,"cost":500,"refused":"service timeout","unsure":false}""", DesfechoResgate.Recusado)]
    [InlineData("", DesfechoResgate.Incerto)]
    [InlineData("7", DesfechoResgate.Incerto)]
    public void Desfecho_SoDizResgatadoQuandoOSiteConfirmou(string json, DesfechoResgate esperado) =>
        Assert.Equal(esperado, ResgateManual.Desfecho(json));
}
