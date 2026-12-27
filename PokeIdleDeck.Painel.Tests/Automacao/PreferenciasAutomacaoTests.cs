using System.Text.Json.Nodes;
using PokeIdleDeck.Painel.Automacao;

namespace PokeIdleDeck.Painel.Tests.Automacao;

public class PreferenciasAutomacaoTests
{
    private static PreferenciasAutomacao Ler(string json) => PreferenciasAutomacao.Ler(JsonNode.Parse(json));

    private static string Texto(PreferenciasAutomacao p) => p.ParaJson().ToJsonString();

    [Theory]
    [InlineData("{\"ligada\":true}", ModoAutomacao.Recomendar)]
    [InlineData("{\"ligada\":false}", ModoAutomacao.Manual)]
    [InlineData("{}", ModoAutomacao.Manual)]
    [InlineData("{\"ligada\":true,\"modo\":\"automatico\"}", ModoAutomacao.Automatico)]
    [InlineData("{\"ligada\":true,\"modo\":\"xyz\"}", ModoAutomacao.Recomendar)]
    [InlineData("{\"modo\":\"manual\",\"ligada\":true}", ModoAutomacao.Manual)]
    public void Modo_vem_do_campo_modo_ou_deriva_de_ligada_sem_nunca_virar_automatico(string json, ModoAutomacao esperado) =>
        Assert.Equal(esperado, Ler(json).Modo);

    [Fact]
    public void Modo_e_confirmacao_fazem_ida_e_volta_e_gravam_ligada()
    {
        var p = PreferenciasAutomacao.Padrao with { Modo = ModoAutomacao.Automatico, AutomaticoConfirmado = true };
        var json = p.ParaJson();
        Assert.True(json["ligada"]!.GetValue<bool>());
        Assert.Equal("automatico", json["modo"]!.GetValue<string>());
        Assert.Equal(json.ToJsonString(), PreferenciasAutomacao.Ler(json).ParaJson().ToJsonString());
        Assert.True(PreferenciasAutomacao.Ler(json).AutomaticoConfirmado);
    }

    [Fact]
    public void Limite_do_top_catch_aceita_zero_nunca_desistir()
    {
        Assert.Equal(new PreferenciasTopCatch(true, 0), Ler("""{"topCatch":{"ligado":true,"limiteMin":0}}""").TopCatch);
        Assert.Equal(20, Ler("""{"topCatch":{"ligado":true,"limiteMin":-1}}""").TopCatch.LimiteMin);
    }

    [Fact]
    public void Vem_desligadas_por_padrao_e_descartam_valores_invalidos()
    {
        Assert.Equal(Texto(PreferenciasAutomacao.Padrao), Texto(PreferenciasAutomacao.Ler(null)));
        Assert.Equal(ModoAutomacao.Manual, PreferenciasAutomacao.Padrao.Modo);
        Assert.False(PreferenciasAutomacao.Padrao.Ligada);
        var p = Ler("""
            {"ligada":true,
             "rotacao":{"ligada":true,"criterio":"outro"}}
            """);
        Assert.True(p.Ligada);
        Assert.True(p.Viagem);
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
        Assert.Equal(Texto(PreferenciasAutomacao.Padrao with { Modo = ModoAutomacao.Recomendar }), Texto(p));
    }

    [Fact]
    public void Ida_e_volta_preserva_tudo()
    {
        var p = new PreferenciasAutomacao(
            ModoAutomacao.Automatico, false, true,
            new PreferenciasRotacao(true, CriterioRotacao.Nivel, 30, 7.5),
            150,
            new PreferenciasFarm(true, "nome:Pedra", "Pedra"),
            new PreferenciasTopCatch(true, 45),
            true);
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
    public void Passe_e_prey_vem_desligados_e_sobrevivem_ao_json()
    {
        Assert.False(PreferenciasAutomacao.Padrao.Passe);
        Assert.False(PreferenciasAutomacao.Padrao.Prey);
        var p = PreferenciasAutomacao.Ler((PreferenciasAutomacao.Padrao with { Passe = true, Prey = true }).ParaJson());
        Assert.True(p.Passe);
        Assert.True(p.Prey);
    }
}
