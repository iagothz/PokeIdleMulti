using System.Text.Json.Nodes;
using PokeIdleDeck.Painel.Dominio;

namespace PokeIdleDeck.Painel.Tests.Dominio;

public class LimitesDoDiaTests
{
    private const long Hora = 3_600_000;
    private const long Agora = 1_800_000_000_000;

    private static LimitesDoDia? Ler(long hoje, long faltaMs, LimitesDoDia? anterior = null, long agora = Agora) =>
        LimitesDoDia.Ler(JsonNode.Parse($$"""{"t":"tetosDoDia","faltaMs":{{faltaMs}},"tetos":[{"itemId":70017,"hoje":{{hoje}},"teto":1000}]}"""), agora, anterior);

    [Fact]
    public void Le_o_que_caiu_o_teto_e_a_hora_de_zerar()
    {
        var l = Ler(250, 12 * Hora)!;
        Assert.Equal(Agora + 12 * Hora, l.ZeraEm);
        Assert.Equal((70017L, 250L, 1000L, false), (l.Itens[0].ItemId, l.Itens[0].Hoje, l.Itens[0].Teto, l.Itens[0].Esgotado));
        Assert.Same(l.Itens[0], l.Do(70017));
        Assert.Null(l.Do(1));
    }

    [Fact]
    public void Ritmo_do_servidor_diz_que_parte_do_dia_o_item_cai()
    {
        Assert.Equal(1, Ler(250, 12 * Hora)!.Itens[0].ParcelaDoDia);
        Assert.Equal(0.625, Ler(800, 12 * Hora)!.Itens[0].ParcelaDoDia);
        Assert.Equal(1, Ler(0, 12 * Hora)!.Itens[0].ParcelaDoDia);
        Assert.Equal(1, Ler(500, 23 * Hora + Hora / 2)!.Itens[0].ParcelaDoDia);
    }

    [Fact]
    public void Esgotado_guarda_a_menor_parcela_vista_no_mesmo_dia()
    {
        var cedo = Ler(1000, 18 * Hora)!;
        Assert.True(cedo.Itens[0].Esgotado);
        Assert.Equal(0.25, cedo.Itens[0].ParcelaDoDia);
        var tarde = Ler(1000, 6 * Hora, cedo, Agora + 12 * Hora)!;
        Assert.Equal(0.25, tarde.Itens[0].ParcelaDoDia);
        var amanha = Ler(1000, 12 * Hora, tarde, Agora + 30 * Hora)!;
        Assert.Equal(0.5, amanha.Itens[0].ParcelaDoDia);
    }

    [Theory]
    [InlineData("""{"t":"tetosDoDia"}""")]
    [InlineData("""{"t":"tetosDoDia","faltaMs":0,"tetos":[{"itemId":1,"hoje":1,"teto":1}]}""")]
    [InlineData("""{"t":"tetosDoDia","faltaMs":90000000,"tetos":[{"itemId":1,"hoje":1,"teto":1}]}""")]
    [InlineData("""{"t":"tetosDoDia","faltaMs":1000,"tetos":[{"itemId":1,"hoje":-1,"teto":5},{"itemId":0,"hoje":1,"teto":5},{"itemId":2,"hoje":1,"teto":0},null]}""")]
    public void Mensagem_invalida_nao_vira_limite(string json) =>
        Assert.Null(LimitesDoDia.Ler(JsonNode.Parse(json), Agora, null));
}
