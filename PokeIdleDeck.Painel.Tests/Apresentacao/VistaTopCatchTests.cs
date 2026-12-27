using System.Text.Json.Nodes;
using PokeIdleDeck.Painel.Analise;
using PokeIdleDeck.Painel.Apresentacao;
using PokeIdleDeck.Painel.Automacao;
using PokeIdleDeck.Painel.Configuracao;
using PokeIdleDeck.Painel.Conta;
using PokeIdleDeck.Painel.Dominio;
using PokeIdleDeck.Painel.Tests.Dominio;

namespace PokeIdleDeck.Painel.Tests.Apresentacao;

public class VistaTopCatchTests
{
    private readonly long _agora = DateTimeOffset.Parse("2026-11-29T15:00:00Z").ToUnixTimeMilliseconds();

    private AplicacaoConta Cenario(bool comLista = true)
    {
        var app = new AplicacaoConta(new LogMemoria(), ConfigPainel.Padrao, () => _agora);
        var (especies, itens) = CatalogoTests.Catalogos();
        app.DefinirCatalogos(especies, itens);
        var w = Fixture.Json("welcome.json").AsObject();
        w["estado"]!["level"] = 50;
        w["estado"]!["topCatch"] = JsonNode.Parse("""{"s":"2026-11-29","n":2,"r":0}""");
        app.Receber(w, _agora);
        if (comLista)
        {
            app.Receber(JsonNode.Parse("""{"t":"topCatch","s":"2026-11-29","n":2,"e":[["69",5],["1",9]]}"""), _agora);
            app.Receber(JsonNode.Parse("""{"t":"ranking","aba":"capturas","semana":"2026-11-29","linhas":[{"nick":"a","valor":30,"level":9}]}"""), _agora);
        }
        return app;
    }

    private static string Tudo(VistaTopCatch v) =>
        string.Join("\n", v.Placar.Concat(v.OndePegar.Linhas.Select(l => l.Hunt)).Append(v.OndePegar.Resumo));

    [Fact]
    public void Placar_mostra_especies_marco_e_posicao()
    {
        var v = VistaTopCatch.Montar(Cenario().Modelo(), _agora);
        var texto = Tudo(v);
        Assert.Contains("2 espécies na semana", texto);
        Assert.Contains("Próximo marco: 10 (faltam 8)", texto);
        Assert.Contains("2º lugar", texto);
    }

    [Fact]
    public void Antes_da_resposta_mostra_carregando()
    {
        var v = VistaTopCatch.Montar(Cenario(comLista: false).Modelo(), _agora);
        Assert.Contains("Carregando do jogo a lista", v.OndePegar.Resumo);
        Assert.Empty(v.OndePegar.Linhas);
    }

    [Fact]
    public void Onde_pegar_lista_as_hunts_com_especie_faltando()
    {
        var v = VistaTopCatch.Montar(Cenario().Modelo(), _agora);
        Assert.Contains(v.OndePegar.Linhas, l => l.Hunt.StartsWith("Oddish", StringComparison.Ordinal));
        Assert.Contains(v.OndePegar.Linhas, l => l.Hunt.StartsWith("Geodude", StringComparison.Ordinal));
    }

    [Fact]
    public void Cacando_devolve_o_alvo_so_indo_ou_cacando()
    {
        var alvo = new AlvoTopCatch("oddish", "Oddish", 5, new[] { 43 });
        ModeloAutomacao Com(FaseCaca f) => new(true, true, null, null, [], null, new StatusCaca(f, alvo, null, 1, []));
        Assert.Equal("Oddish", VistaTopCatch.Cacando(Com(FaseCaca.Indo)));
        Assert.Equal("Oddish", VistaTopCatch.Cacando(Com(FaseCaca.Cacando)));
        Assert.Null(VistaTopCatch.Cacando(Com(FaseCaca.Concluido)));
        Assert.Null(VistaTopCatch.Cacando(null));
    }

    [Fact]
    public void Faixa_mostra_cacando_quando_a_caca_esta_ativa()
    {
        var alvo = new AlvoTopCatch("oddish", "Oddish", 5, new[] { 43 });
        var m = Cenario().Modelo() with { };
        var com = m with { Automacao = new ModeloAutomacao(true, true, null, null, [], null, new StatusCaca(FaseCaca.Cacando, alvo, null, 1, [])) };
        Assert.Contains(VistaSessao.Faixa(com), i => i.Rotulo == "Top Catch" && i.Valor == "caçando Oddish");
        Assert.DoesNotContain(VistaSessao.Faixa(m), i => i.Rotulo == "Top Catch");
    }

    [Fact]
    public void Ligar_caca_desliga_farm()
    {
        var p = PreferenciasAutomacao.Padrao with { Modo = ModoAutomacao.Recomendar, Farm = new PreferenciasFarm(true, "70013", "Bike") };
        var novo = VistaTopCatch.LigarCaca(p, true);
        Assert.True(novo.TopCatch.Ligado);
        Assert.False(novo.Farm.Ligado);
        Assert.True(VistaTopCatch.LigarCaca(p, false).Farm.Ligado);
    }

    [Fact]
    public void Texto_do_premio_junta_boosts_e_bolas()
    {
        var t = VistaTopCatch.TextoPremio(new PremioMarco[] { new PremioBoost(TipoBoostTopCatch.Xp, 0.5), new PremioBoost(TipoBoostTopCatch.Shiny, 2), new PremioBola(25, 3) });
        Assert.Equal("XP Boost Trainer 30min + Shiny Boost 2h + 3 Beast Ball", t);
    }

    [Fact]
    public void Sem_login_avisa()
    {
        var app = new AplicacaoConta(new LogMemoria(), ConfigPainel.Padrao, () => _agora);
        var v = VistaTopCatch.Montar(app.Modelo(), _agora);
        Assert.Equal(new[] { VistaTopCatch.TextoSemLogin }, v.Placar);
    }
}
