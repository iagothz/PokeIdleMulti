using PokeIdleDeck.Painel.Dominio;

namespace PokeIdleDeck.Painel.Tests.Dominio;

public class LeituraLivesTests
{
    private static readonly DateTime Agora = new(2026, 12, 14, 20, 0, 0);

    [Fact]
    public void Twitch_LeNoArEspectadoresEFoto()
    {
        const string Json = """
            {"data":{"users":[
              {"login":"rodil","displayName":"Rodil","profileImageURL":"https://static-cdn.jtvnw.net/a-70x70.png","stream":{"id":"1","viewersCount":1526}},
              {"login":"parado","displayName":"Parado","profileImageURL":"https://static-cdn.jtvnw.net/b.png","stream":null},
              null]}}
            """;
        var r = LeituraLives.Twitch(["Rodil", "parado", "sumido"], Json);
        Assert.Equal(new DetalheCanal(true, 1526, new Uri("https://static-cdn.jtvnw.net/a-70x70.png"), "Rodil"), r["Rodil"]);
        Assert.False(r["parado"].NoAr);
        Assert.Null(r["parado"].Espectadores);
        Assert.False(r["sumido"].NoAr);
    }

    [Theory]
    [InlineData("")]
    [InlineData("<html>")]
    [InlineData("[]")]
    [InlineData("{\"data\":null}")]
    [InlineData("{\"data\":{\"users\":7}}")]
    [InlineData("{\"errors\":[]}")]
    public void Twitch_RespostaEstranhaNaoDizQueEstaOffline(string json) =>
        Assert.Null(LeituraLives.Twitch(["rodil"], json)["rodil"].NoAr);

    [Fact]
    public void Twitch_CamposDeTipoErradoNaoDerrubamOsOutrosCanais()
    {
        const string Json = """
            {"data":{"users":[5,{"login":3},{"login":"a","stream":{"viewersCount":"x"},"profileImageURL":9,"displayName":{}},{"login":"b","stream":{"viewersCount":7}}]}}
            """;
        var r = LeituraLives.Twitch(["a", "b"], Json);
        Assert.Equal(new DetalheCanal(true, null, null, null), r["a"]);
        Assert.Equal(7, r["b"].Espectadores);
    }

    [Fact]
    public void Kick_LeNoArEspectadoresEFoto()
    {
        var r = LeituraLives.Kick("""{"user":{"username":"YetZ","profile_pic":"https://files.kick.com/x.webp"},"livestream":{"is_live":true,"viewer_count":6503}}""");
        Assert.Equal(new DetalheCanal(true, 6503, new Uri("https://files.kick.com/x.webp"), "YetZ"), r);
    }

    [Theory]
    [InlineData("{\"livestream\":null}", false)]
    [InlineData("{\"livestream\":{\"is_live\":false}}", false)]
    [InlineData("{\"livestream\":{}}", true)]
    [InlineData("{}", null)]
    [InlineData("[]", null)]
    [InlineData("nada", null)]
    public void Kick_NoAr(string json, bool? esperado) => Assert.Equal(esperado, LeituraLives.Kick(json).NoAr);

    [Theory]
    [InlineData("https://static-cdn.jtvnw.net/a.png", true)]
    [InlineData("https://files.kick.com/a.webp", true)]
    [InlineData("http://files.kick.com/a.webp", false)]
    [InlineData("https://files.kick.com.mal.example/a.webp", false)]
    [InlineData("https://eu@files.kick.com/a.webp", false)]
    [InlineData("https://files.kick.com:8443/a.webp", false)]
    [InlineData("https://127.0.0.1/a.png", false)]
    [InlineData("file:///c:/a.png", false)]
    [InlineData("/a.png", false)]
    [InlineData(null, false)]
    public void Foto_SoHttpsDosHostsDeImagem(string? endereco, bool vale) => Assert.Equal(vale, LeituraLives.Foto(endereco) is not null);

    [Theory]
    [InlineData("Bônus de +15% Capture Boost (10h)", "10 horas de +15% na chance", 10)]
    [InlineData("Bônus de +15% Capture Boost", "1 hora de +15% na chance", 1)]
    [InlineData("Bônus +15% XP PokeIdle (3 h)", null, 3)]
    [InlineData("Bônus +15% XP PokeIdle", "sem duração", null)]
    [InlineData("Bônus 15 hits", null, null)]
    [InlineData("Bônus (0h)", null, null)]
    [InlineData(null, null, null)]
    public void Horas_DoTituloOuDaDescricao(string? titulo, string? descricao, int? horas) =>
        Assert.Equal(horas, LeituraLives.Horas(titulo, descricao));

    [Fact]
    public void Saldo_LeCustoHorasEPausa()
    {
        var s = LeituraLives.Saldo("""{"points":690,"cost":5000,"title":"Capture (10h)","about":"10 horas","paused":true,"cheapest":5000}""", Agora);
        Assert.Equal(new SaldoCanal(Agora, 690, 5000, 10, "Capture (10h)", true, OfertaBonus.Tem, null), s);
    }

    [Theory]
    [InlineData("""{"points":10,"error":"canal sem o bônus","pokeidle":false}""", OfertaBonus.SemPokeIdle)]
    [InlineData("""{"points":10,"error":"canal sem o bônus","pokeidle":true}""", OfertaBonus.SemEste)]
    [InlineData("""{"points":10}""", OfertaBonus.Desconhecida)]
    public void Saldo_SeparaCanalSemPokeIdleDeCanalSemEsteBonus(string json, OfertaBonus oferta)
    {
        var s = LeituraLives.Saldo(json, Agora);
        Assert.Equal(oferta, s.Oferta);
        Assert.Equal(10, s.Pontos);
        Assert.Null(s.Problema);
    }

    [Theory]
    [InlineData("""{"failed":"erro 429","error":"saldo: erro 429"}""", "saldo: erro 429")]
    [InlineData("", "resposta estranha do site")]
    [InlineData("[1]", "resposta estranha do site")]
    [InlineData("{}", "resposta estranha do site")]
    public void Saldo_SemPontosDizOMotivo(string json, string motivo)
    {
        var s = LeituraLives.Saldo(json, Agora);
        Assert.Null(s.Pontos);
        Assert.Equal(motivo, s.Problema);
    }

    [Fact]
    public void Textos_DosSitesSaoCortadosESemControle()
    {
        Assert.Equal("ab", LeituraLives.Texto("a\r\n\u202Eb", 10));
        Assert.Equal("abc…", LeituraLives.Texto("abcdefgh", 4));
        Assert.Null(LeituraLives.Texto(" \n ", 10));
    }

    [Theory]
    [InlineData("rodil", true)]
    [InlineData("_a-1", true)]
    [InlineData("a/b", false)]
    [InlineData("a b", false)]
    [InlineData("", false)]
    public void Canal_NomeValidoParaEndereco(string nome, bool vale) => Assert.Equal(vale, LeituraLives.CanalValido(nome));

    [Fact]
    public void Saldo_TituloComTextoInvalidoNaoDerrubaALeitura() =>
        Assert.Null(LeituraLives.Saldo("{\"points\":10,\"cost\":5,\"title\":\"\\ud800\"}", DateTime.Now).Pontos);
}
