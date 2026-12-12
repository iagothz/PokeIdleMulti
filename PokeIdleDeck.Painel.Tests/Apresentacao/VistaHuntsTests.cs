using System.Text.Json.Nodes;
using PokeIdleDeck.Painel.Analise;
using PokeIdleDeck.Painel.Apresentacao;
using PokeIdleDeck.Painel.Automacao;
using PokeIdleDeck.Painel.Configuracao;
using PokeIdleDeck.Painel.Conta;
using PokeIdleDeck.Painel.Tests.Dominio;

namespace PokeIdleDeck.Painel.Tests.Apresentacao;

public class VistaHuntsTests
{
    private const long T0 = 1795730000000;

    private static readonly FiltrosHunts Xp = FiltrosHunts.Padrao with { Criterio = Criterio.Xp };

    private static ValoresRanking V(double xp, double? lucro = 100) => new(xp, xp, 200, lucro);

    private static LinhaRanking Linha(string slug, double nivel, double xp, double? lucro = 100, Medido? medido = null, ProjecaoLinha? projecao = null, double? xpTime = null) =>
        new(slug, slug.ToUpperInvariant(), nivel, null, Fonte.Simulado, 0, 0, xp, xpTime ?? xp, V(xp / 2, lucro), 200, lucro is null ? null : 100, lucro, 1000,
            new AvaliacaoTipo(null, null, Classificacao.Neutro, false, 0, 0), null, new ResumoSimulacao(3, 2, null), null, medido, projecao);

    private static ModeloConta Modelo(IReadOnlyList<LinhaRanking> linhas, double? nivel = 10, Calibracao? calib = null, ModeloFarm? farm = null, string? huntAtual = null, bool temAtivo = true) =>
        new(null, null, farm, null, new ResumoFaixa(false, null, null, null, null), 0, 0, [],
            new ResultadoRanking(linhas, null, null, Multiplicadores.Neutros, calib), nivel, HuntAtual: huntAtual, TemAtivo: temAtivo);

    private static AplicacaoConta App()
    {
        var app = new AplicacaoConta(new LogMemoria(), ConfigPainel.Padrao with { SessaoMinimaMs = 0 }, () => T0);
        var (especies, itens) = CatalogoTests.Catalogos();
        app.DefinirCatalogos(especies, itens);
        return app;
    }

    [Fact]
    public void Sem_ranking_pede_o_login()
    {
        var v = VistaHunts.Montar(null, FiltrosHunts.Padrao);
        Assert.Equal("O ranking aparece depois do login no jogo.", v.Vazio);
        Assert.Empty(v.Linhas);
    }

    [Fact]
    public void Ranking_da_fixture_lista_as_hunts_com_tipo_e_fontes()
    {
        var app = App();
        app.Receber(Fixture.Json("welcome.json"), T0);
        var v = VistaHunts.Montar(app.Modelo(), Xp);
        Assert.Null(v.Vazio);
        Assert.Contains(v.Linhas, l => l.Nome == "Geodude");
        Assert.Equal(["bellsprout"], VistaHunts.Montar(app.Modelo(), Xp with { SoLiberadas = true }).Linhas.Select(l => l.Slug));
        Assert.All(v.Linhas, l => Assert.StartsWith("simulado ", l.Dica.Split(" · ", 2)[1]));
        Assert.Contains("Geodude", v.Texto());
        Assert.Equal("XP/h", v.CabecalhoValor);
    }

    [Fact]
    public void Xp_share_e_valores_crus_no_bloco_avancado()
    {
        var app = App();
        var welcome = Fixture.Json("welcome.json").AsObject();
        var estado = welcome["estado"]!.AsObject();
        estado["casa"] = Fixture.J("""{"lista":[{"id":1,"rar":"lendaria","postos":[2,null]}]}""");
        estado["bicicleta"] = Fixture.J("""{"equipadaRar":"comum"}""");
        app.Receber(welcome, T0);
        var v = VistaHunts.Montar(app.Modelo(), Xp);
        Assert.Contains(v.TextosAvancado, t => t.StartsWith("XP Share ativo (+100%): \"time\" é o XP do ativo somado"));
        Assert.Contains(v.TextosAvancado, t => t.StartsWith("Valores crus: sem VIP"));
        Assert.Contains(v.Linhas, l => l.Time is { } t && t.StartsWith("time "));
        Assert.Equal("Avançado · Estimativa combinada · sem bônus", v.ResumoAvancado);
    }

    [Fact]
    public void Linhas_filtradas_por_fonte_e_ordenadas_com_desempate_por_nivel()
    {
        var medido = new Medido(Fonte.Real, 2, 600_000, 1000, V(500), V(250));
        var linhas = new[] { Linha("a", 3, 100), Linha("b", 1, 100), Linha("c", 2, 300, medido: medido) };
        var v = VistaHunts.Montar(Modelo(linhas), Xp with { Fonte = "simulacao" });
        Assert.Equal(["c", "b", "a"], v.Linhas.Select(l => l.Slug));
        Assert.Equal("nv 1", v.Linhas[1].Nivel);
        Assert.Equal(1, v.Linhas[0].FracaoBarra);
        Assert.Equal(1d / 3, v.Linhas[1].FracaoBarra, 10);
        Assert.Equal("150 · simulado 150 · medido 250 em 10min", v.Linhas[0].Dica);
        var soMedido = VistaHunts.Montar(Modelo(linhas), Xp with { Fonte = "medido" });
        Assert.Equal(["c"], soMedido.Linhas.Select(l => l.Slug));
        Assert.Equal("250", soMedido.Linhas[0].Valor);
        Assert.Equal("Avançado · Medido (histórico) · sem bônus", soMedido.ResumoAvancado);
        Assert.Empty(VistaHunts.Montar(Modelo(linhas), Xp with { Fonte = "projecao" }).Linhas);
        Assert.Contains("sem histórico", v.Linhas[1].Segunda);
        Assert.Contains(" · 2 golpes · ", v.Linhas[1].Segunda);
        Assert.Contains("10min medidos", v.Linhas[0].Segunda);
    }

    [Fact]
    public void So_liberadas_esconde_acima_do_nivel_e_sem_nivel_mostra_aviso()
    {
        var linhas = new[] { Linha("a", 5, 100), Linha("b", 20, 300) };
        var v = VistaHunts.Montar(Modelo(linhas, 10), Xp with { SoLiberadas = true });
        Assert.Equal(["a"], v.Linhas.Select(l => l.Slug));
        Assert.Equal("só as liberadas (treinador nv 10)", v.RotuloLiberadas);
        Assert.Null(v.AvisoNivel);
        var sem = VistaHunts.Montar(Modelo(linhas, null), Xp with { SoLiberadas = true });
        Assert.Equal(2, sem.Linhas.Count);
        Assert.Equal("só as liberadas", sem.RotuloLiberadas);
        Assert.Equal("O nível do treinador ainda não foi identificado; mostrando todas as hunts.", sem.AvisoNivel);
    }

    [Fact]
    public void Lucro_sem_consumo_marca_asterisco_e_rodape()
    {
        var linhas = new[] { Linha("a", 1, 100, lucro: null), Linha("b", 1, 100, lucro: 50) };
        var v = VistaHunts.Montar(Modelo(linhas), FiltrosHunts.Padrao with { Fonte = "simulacao" });
        Assert.Equal("Lucro/h", v.CabecalhoValor);
        Assert.Equal(["200*", "50"], v.Linhas.Select(l => l.Valor));
        Assert.Equal("* gold bruto: sem dados de consumo para descontar ainda.", v.Rodape);
        Assert.Null(VistaHunts.Montar(Modelo(linhas), Xp).Rodape);
    }

    [Fact]
    public void Calibracao_e_bonus_no_bloco_avancado()
    {
        var calib = new Calibracao(0.823, 3);
        var v = VistaHunts.Montar(Modelo([Linha("a", 1, 100)], calib: calib), Xp with { ComBonus = true });
        Assert.Contains("Simulação ajustada pelo seu ritmo real (82% do simulado).", v.TextosAvancado);
        Assert.Contains("Com os bônus de agora (nenhum ativo), e o dia sazonal nas hunts simuladas.", v.TextosAvancado);
        Assert.Equal("Avançado · Estimativa combinada · com bônus de agora", v.ResumoAvancado);
        Assert.Contains("Cace 5 min para calibrar a simulação com o seu ritmo real.", VistaHunts.Montar(Modelo([Linha("a", 1, 100)]), Xp).TextosAvancado);
    }

    [Fact]
    public void Card_diz_ja_esta_va_para_ou_empate()
    {
        var linhas = new[] { Linha("a", 1, 1000), Linha("b", 1, 800), Linha("c", 1, 990) };
        var ja = VistaHunts.Card(Recomendacoes.Recomendar(linhas, "a", Criterio.Xp, 10, 0.05), Criterio.Xp);
        Assert.Equal("✓ Você já está na melhor hunt: A", ja.Titulo);
        Assert.False(ja.Vale);
        var va = VistaHunts.Card(Recomendacoes.Recomendar(linhas, "b", Criterio.Xp, 10, 0.05), Criterio.Xp);
        Assert.Equal("→ Vá para A", va.Titulo);
        Assert.Equal("~1.000 XP/h · +25% sobre B · lucro +100/h", va.Valores);
        Assert.Equal("confiança baixa", va.Confianca);
        Assert.StartsWith("nv 1 · ", va.Motivos);
        Assert.True(va.Vale);
        var empate = VistaHunts.Card(Recomendacoes.Recomendar(linhas, "c", Criterio.Xp, 10, 0.05), Criterio.Xp);
        Assert.Equal("✓ Você está numa das melhores hunts: empate com A (+1%)", empate.Titulo);
        Assert.Equal("~990 XP/h · lucro +100/h", empate.Valores);
        Assert.Equal("Ainda sem dados para recomendar. Entre numa hunt e cace alguns minutos.", VistaHunts.Card(null, Criterio.Xp).Vazio);
    }

    [Fact]
    public void Card_fica_vazio_sem_nivel_do_treinador_ou_sem_ativo()
    {
        var linhas = new[] { Linha("a", 1, 100), Linha("b", 50, 900) };
        Assert.Equal(VistaHunts.TextoSemRecomendacao, VistaHunts.Montar(Modelo(linhas, nivel: null), Xp).CardRecomendacao!.Vazio);
        Assert.Equal(VistaHunts.TextoSemRecomendacao, VistaHunts.Montar(Modelo(linhas, temAtivo: false), Xp).CardRecomendacao!.Vazio);
        Assert.Equal("→ Vá para A", VistaHunts.Montar(Modelo(linhas), Xp).CardRecomendacao!.Titulo);
    }

    [Fact]
    public void Card_e_delta_usam_a_hunt_atual_do_modelo_mesmo_sem_sessao_ao_vivo()
    {
        var linhas = new[] { Linha("a", 1, 1000), Linha("b", 1, 500) };
        var v = VistaHunts.Montar(Modelo(linhas, huntAtual: "a"), Xp);
        Assert.Equal("✓ Você já está na melhor hunt: A", v.CardRecomendacao!.Titulo);
        Assert.True(v.Linhas.Single(l => l.Slug == "a").Atual);
        Assert.Equal("-50%", v.Linhas.Single(l => l.Slug == "b").Delta);
    }

    [Theory]
    [InlineData(0.25, "+25%")]
    [InlineData(-0.1, "-10%")]
    [InlineData(0, "0%")]
    [InlineData(10, "×11")]
    public void Texto_do_ganho_igual_a_extensao(double ganho, string esperado) =>
        Assert.Equal(esperado, VistaHunts.TextoGanho(ganho));

    [Fact]
    public void Ganho_nulo_vira_vazio() => Assert.Equal("", VistaHunts.TextoGanho(null));

    private static ModeloConta ComPrefs(ModeloConta m, PreferenciasAutomacao p, bool naTorre = false, StatusViagem? viagem = null) =>
        m with
        {
            PreferenciasAutomacao = p,
            Automacao = new ModeloAutomacao(p.Ligada, false, viagem, null, [], null, null, naTorre),
        };

    [Fact]
    public void Margem_vem_das_preferencias()
    {
        var linhas = new[] { Linha("a", 1, 1000), Linha("b", 1, 800) };
        var m = Modelo(linhas, huntAtual: "b");
        Assert.True(VistaHunts.Montar(ComPrefs(m, PreferenciasAutomacao.Padrao), Xp).CardRecomendacao!.Vale);
        var largo = PreferenciasAutomacao.Padrao with { Rotacao = PreferenciasAutomacao.Padrao.Rotacao with { MargemPct = 50 } };
        var card = VistaHunts.Montar(ComPrefs(m, largo), Xp).CardRecomendacao!;
        Assert.False(card.Vale);
        Assert.StartsWith("✓ Você está numa das melhores hunts", card.Titulo);
    }

    [Fact]
    public void Criterio_da_faixa_vem_das_preferencias()
    {
        var app = App();
        app.Receber(Fixture.Json("welcome.json"), T0);
        var p = PreferenciasAutomacao.Padrao with { Rotacao = new PreferenciasRotacao(false, CriterioRotacao.Xp, 15, 50) };
        app.SalvarPreferenciasAutomacao(p);
        var m = app.Modelo();
        var esperado = Recomendacoes.Recomendar(m.Ranking!.Linhas, m.HuntAtual, Criterio.Xp, m.NivelTreinador, 0.5);
        Assert.NotNull(m.Recomendacao);
        Assert.Equal(esperado!.Melhor.Slug, m.Recomendacao!.Melhor.Slug);
        Assert.Equal(esperado.Ganho, m.Recomendacao.Ganho);
        Assert.Equal(esperado.Vale, m.Recomendacao.Vale);
        Assert.Equal(Criterio.Xp, VistaHunts.CriterioDaRotacao(p));
        Assert.Equal(Criterio.Xp, VistaHunts.CriterioDaRotacao(p with { Rotacao = p.Rotacao with { Criterio = CriterioRotacao.Nivel } }));
        Assert.Equal(Criterio.Lucro, VistaHunts.CriterioDaRotacao(PreferenciasAutomacao.Padrao));
    }

    [Fact]
    public void Ir_agora_desabilitado_sem_automacao_ligada()
    {
        var m = Modelo(new[] { Linha("a", 1, 1000), Linha("b", 1, 800) }, huntAtual: "b");
        Assert.False(VistaHunts.Montar(m, Xp).PodeViajar);
        Assert.False(VistaHunts.Montar(ComPrefs(m, PreferenciasAutomacao.Padrao), Xp).PodeViajar);
        Assert.False(VistaHunts.Montar(ComPrefs(m, PreferenciasAutomacao.Padrao with { Modo = ModoAutomacao.Recomendar, Viagem = false }), Xp).PodeViajar);
        Assert.False(VistaHunts.Montar(ComPrefs(m, PreferenciasAutomacao.Padrao with { Modo = ModoAutomacao.Recomendar }, naTorre: true), Xp).PodeViajar);
    }

    [Fact]
    public void Ir_agora_habilitado_com_automacao_e_viagem()
    {
        var m = Modelo(new[] { Linha("a", 1, 1000), Linha("b", 1, 800) }, huntAtual: "b");
        var v = VistaHunts.Montar(ComPrefs(m, PreferenciasAutomacao.Padrao with { Modo = ModoAutomacao.Recomendar }, viagem: new StatusViagem("a", T0, 3)), Xp);
        Assert.True(v.PodeViajar);
        Assert.Equal("Indo para a · tentativa 3", v.TextoViagem);
        Assert.Null(VistaHunts.Montar(ComPrefs(m, PreferenciasAutomacao.Padrao with { Modo = ModoAutomacao.Recomendar }), Xp).TextoViagem);
    }
}
