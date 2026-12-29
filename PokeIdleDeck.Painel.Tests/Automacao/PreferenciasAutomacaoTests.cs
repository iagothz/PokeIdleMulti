using System.Text.Json.Nodes;
using PokeIdleDeck.Painel.Analise;
using PokeIdleDeck.Painel.Automacao;

namespace PokeIdleDeck.Painel.Tests.Automacao;

public class PreferenciasAutomacaoTests
{
    private const string AntigaNoAutomatico = """
        {"modo":"automatico","ligada":true,"viagem":true,"melhorAtivo":true,
         "rotacao":{"ligada":true,"criterio":"nivel","reavaliarMin":1,"margemPct":7.5},
         "outlandTier":150,"farm":{"ligado":true,"item":"12","nome":"X"},
         "topCatch":{"ligado":true,"limiteMin":20},"automaticoConfirmado":true,"passe":true,"prey":true}
        """;

    private static PreferenciasAutomacao Ler(string json) => PreferenciasAutomacao.Ler(JsonNode.Parse(json));

    [Fact]
    public void Preferencia_antiga_guarda_so_o_que_serve_a_recomendacao_e_perde_as_chaves_de_automacao()
    {
        var p = Ler(AntigaNoAutomatico);
        Assert.Equal(new PreferenciasAutomacao(Criterio.Xp, 7.5, 150), p);
        Assert.Equal("""{"rotacao":{"criterio":"xp","margemPct":7.5},"outlandTier":150}""", p.ParaJson().ToJsonString());
    }

    [Theory]
    [InlineData("lucro", Criterio.Lucro)]
    [InlineData("xp", Criterio.Xp)]
    [InlineData("nivel", Criterio.Xp)]
    [InlineData("outro", Criterio.Lucro)]
    public void Criterio_antigo_vira_lucro_ou_xp(string criterio, Criterio esperado) =>
        Assert.Equal(esperado, Ler("""{"rotacao":{"criterio":"?"}}""".Replace("?", criterio)).Criterio);

    [Fact]
    public void Valores_invalidos_voltam_ao_padrao()
    {
        Assert.Equal(PreferenciasAutomacao.Padrao, PreferenciasAutomacao.Ler(null));
        Assert.Equal(PreferenciasAutomacao.Padrao, Ler("\"x\""));
        Assert.Equal(PreferenciasAutomacao.Padrao, Ler("[1,2]"));
        Assert.Equal(PreferenciasAutomacao.Padrao, Ler("""{"rotacao":{"margemPct":90},"outlandTier":99,"futuro":1}"""));
        Assert.Equal(PreferenciasAutomacao.Padrao, PreferenciasAutomacao.LerTexto("{quebrado"));
        Assert.Equal(PreferenciasAutomacao.Padrao, PreferenciasAutomacao.LerTexto(null));
    }

    [Fact]
    public void Ida_e_volta_preserva_tudo()
    {
        foreach (var p in new[] { PreferenciasAutomacao.Padrao, new PreferenciasAutomacao(Criterio.Xp, 12.5, 200) })
            Assert.Equal(p, PreferenciasAutomacao.Ler(p.ParaJson()));
        Assert.Equal("maximo", PreferenciasAutomacao.Padrao.ParaJson()["outlandTier"]!.GetValue<string>());
        Assert.Equal(0.05, PreferenciasAutomacao.Padrao.MargemRecomendacao);
    }

    [Fact]
    public void Chave_duplicada_no_meta_vale_a_ultima_como_no_navegador() =>
        Assert.Equal(Criterio.Xp, PreferenciasAutomacao.LerTexto("""{"rotacao":{"criterio":"lucro","criterio":"xp"}}""").Criterio);
}
