using System.Text.Json.Nodes;
using PokeIdleDeck.Painel.Automacao;

namespace PokeIdleDeck.Painel.Tests.Automacao;

public class PreferenciasAutomacaoTests
{
    private static PreferenciasAutomacao Ler(string json) => PreferenciasAutomacao.Ler(JsonNode.Parse(json));

    private static string Texto(PreferenciasAutomacao p) => p.ParaJson().ToJsonString();

    [Fact]
    public void Limite_do_top_catch_aceita_zero_nunca_desistir()
    {
        Assert.Equal(new PreferenciasTopCatch(true, 0), Ler("""{"topCatch":{"ligado":true,"limiteMin":0}}""").TopCatch);
        Assert.Equal(20, Ler("""{"topCatch":{"ligado":true,"limiteMin":-1}}""").TopCatch.LimiteMin);
    }

    [Fact]
    public void Arremessar_sem_parar_vem_desligado_e_aceita_true()
    {
        Assert.False(PreferenciasAutomacao.Padrao.BolaSemParar);
        Assert.True(Ler("""{"bolaSemParar":true}""").BolaSemParar);
        Assert.False(Ler("""{"bolaSemParar":"x"}""").BolaSemParar);
    }

    [Fact]
    public void Vem_desligadas_por_padrao_e_descartam_regras_invalidas()
    {
        Assert.Equal(Texto(PreferenciasAutomacao.Padrao), Texto(PreferenciasAutomacao.Ler(null)));
        var p = Ler("""
            {"ligada":true,"reposicao":{"ligada":true,"reservaGold":-5,
              "regras":[{"kind":"ball","id":3,"minimo":200,"alvo":1000},{"kind":"ball","id":4,"minimo":500,"alvo":100},"x"]},
             "rotacao":{"ligada":true,"criterio":"outro"}}
            """);
        Assert.True(p.Ligada);
        Assert.True(p.Viagem);
        Assert.Equal(0, p.Reposicao.ReservaGold);
        Assert.Equal(new[] { new RegraReposicao(KindCompra.Ball, 3, 200, 1000) }, p.Reposicao.Regras);
        Assert.Equal(PreferenciasAutomacao.RegraPadrao(KindCompra.Ball, 3), p.Reposicao.Regras[0]);
        Assert.Equal(CriterioRotacao.Lucro, p.Rotacao.Criterio);
        Assert.Equal(15, p.Rotacao.ReavaliarMin);
        Assert.Equal(5, p.Rotacao.MargemPct);
    }

    [Fact]
    public void Valida_intervalo_e_margem_da_rotacao()
    {
        var p = Ler("""{"rotacao":{"ligada":true,"criterio":"xp","reavaliarMin":30,"margemPct":2.5}}""");
        Assert.Equal(new PreferenciasRotacao(true, CriterioRotacao.Xp, 30, 2.5), p.Rotacao);
        var q = Ler("""{"rotacao":{"ligada":true,"reavaliarMin":-1,"margemPct":90}}""");
        Assert.Equal(15, q.Rotacao.ReavaliarMin);
        Assert.Equal(5, q.Rotacao.MargemPct);
    }

    [Fact]
    public void Json_invalido_no_meta_vira_padrao()
    {
        Assert.Equal(Texto(PreferenciasAutomacao.Padrao), Texto(Ler("\"x\"")));
        Assert.Equal(Texto(PreferenciasAutomacao.Padrao), Texto(Ler("[1,2]")));
    }

    [Fact]
    public void Campo_desconhecido_e_ignorado()
    {
        var p = Ler("""{"ligada":true,"futuro":1}""");
        Assert.True(p.Ligada);
        Assert.Equal(Texto(PreferenciasAutomacao.Padrao with { Ligada = true }), Texto(p));
    }

    [Fact]
    public void Ida_e_volta_preserva_tudo()
    {
        var p = new PreferenciasAutomacao(
            true, false, true, true, 4, true,
            new PreferenciasReposicao(true, 5000, new[] { new RegraReposicao(KindCompra.Ball, 1, 10, 20), new RegraReposicao(KindCompra.Item, 7, 0, 3) }),
            new PreferenciasRotacao(true, CriterioRotacao.Nivel, 30, 7.5),
            150,
            new PreferenciasFarm(true, "nome:Pedra", "Pedra"),
            new PreferenciasTopCatch(true, 45));
        Assert.Equal(Texto(p), Texto(PreferenciasAutomacao.Ler(p.ParaJson())));
        Assert.Equal("maximo", PreferenciasAutomacao.Padrao.ParaJson()["outlandTier"]!.GetValue<string>());
    }

    [Fact]
    public void Farm_item_fora_do_formato_vira_nulo()
    {
        Assert.Null(Ler("""{"farm":{"ligado":true,"item":"abc"}}""").Farm.Item);
        Assert.Equal("12", Ler("""{"farm":{"ligado":true,"item":"12"}}""").Farm.Item);
        Assert.Null(Ler("""{"outlandTier":99}""").OutlandTier);
        Assert.Equal(120, Ler("""{"outlandTier":120}""").OutlandTier);
    }

    [Fact]
    public void Chave_duplicada_no_meta_vale_a_ultima_como_no_navegador()
    {
        var p = PreferenciasAutomacao.LerTexto("""{"ligada":false,"viagem":false,"ligada":true,"rotacao":{"ligada":true,"criterio":"xp","criterio":"nivel"}}""");
        Assert.True(p.Ligada);
        Assert.False(p.Viagem);
        Assert.Equal(CriterioRotacao.Nivel, p.Rotacao.Criterio);
    }

    [Fact]
    public void Id_maior_que_o_inteiro_seguro_descarta_a_regra()
    {
        var p = Ler("""{"reposicao":{"regras":[{"kind":"ball","id":1e300,"minimo":1,"alvo":2},{"kind":"item","id":9007199254740991,"minimo":1,"alvo":2}]}}""");
        Assert.Equal(new[] { new RegraReposicao(KindCompra.Item, 9007199254740991, 1, 2) }, p.Reposicao.Regras);
    }
}
