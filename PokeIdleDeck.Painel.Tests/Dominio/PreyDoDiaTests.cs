using System.Text.Json.Nodes;
using PokeIdleDeck.Painel.Dominio;

namespace PokeIdleDeck.Painel.Tests.Dominio;

public class PreyDoDiaTests
{
    private static long Ms(string iso) => DateTimeOffset.Parse(iso, System.Globalization.CultureInfo.InvariantCulture).ToUnixTimeMilliseconds();

    private static readonly long Tarde = Ms("2026-12-11T12:00:00-03:00");

    private static PreyDoDia Ler(string json, long agora) => PreyDoDia.Ler(JsonNode.Parse(json), agora);

    [Fact]
    public void O_dia_vira_as_18h_de_brasilia()
    {
        Assert.Equal("2026-12-11", PreyDoDia.ChaveDoDia(Ms("2026-12-11T17:59:59-03:00")));
        Assert.Equal("2026-12-12", PreyDoDia.ChaveDoDia(Ms("2026-12-11T18:00:00-03:00")));
    }

    [Fact]
    public void Le_a_cartela_do_dia()
    {
        var p = Ler("""{"preyCartela2":1,"prey":{"dia":"2026-12-11","cartelas":[{"lista":[1,4,13252],"pk":4,"bonus":"captura","est":2,"n":[0,1,0]},null]}}""", Tarde);
        Assert.Equal(2, p.Liberadas);
        var c = p.Cartelas[0]!;
        Assert.Equal(new[] { 1, 4, 252 }, c.Lista);
        Assert.Equal((4, "captura", 2, 0), (c.Pk!.Value, c.Bonus!, c.Estrelas!.Value, c.RoletadasDeLista));
        Assert.Equal(4, c.Valor);
        Assert.Null(p.Cartelas[1]);
    }

    [Fact]
    public void Cartela_de_outro_dia_conta_como_vazia()
    {
        var p = Ler("""{"prey":{"dia":"2026-12-10","cartelas":[{"lista":[1],"pk":1,"bonus":"dano","est":1}]}}""", Tarde);
        Assert.Equal(1, p.Liberadas);
        Assert.Equal("2026-12-11", p.Dia);
        Assert.All(p.Cartelas, Assert.Null);
    }

    [Theory]
    [InlineData("""{"prey":"x"}""")]
    [InlineData("""{"prey":{"dia":"2026-12-11","cartelas":[{"lista":["a"],"pk":9}]}}""")]
    [InlineData("""{}""")]
    public void Formato_inesperado_vira_vazio(string json) => Assert.All(Ler(json, Tarde).Cartelas, Assert.Null);

    [Fact]
    public void Escolha_fora_da_lista_nao_conta() =>
        Assert.Null(Ler("""{"prey":{"dia":"2026-12-11","cartelas":[{"lista":[1],"pk":9,"bonus":"dano","est":1}]}}""", Tarde).Cartelas[0]!.Pk);
}
