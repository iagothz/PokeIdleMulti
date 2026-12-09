using System.Text.Json.Nodes;
using Microsoft.Data.Sqlite;
using PokeIdleDeck.Painel.Automacao;
using PokeIdleDeck.Painel.Configuracao;
using PokeIdleDeck.Painel.Conta;
using PokeIdleDeck.Painel.Persistencia;
using PokeIdleDeck.Painel.Protocolo;
using PokeIdleDeck.Painel.Tests.Dominio;

namespace PokeIdleDeck.Painel.Tests.Conta;

public sealed class AplicacaoContaAutomacaoTests : IDisposable
{
    private readonly string _pasta = Path.Combine(Path.GetTempPath(), "painel-auto-" + Guid.NewGuid().ToString("N"));
    private readonly LogMemoria _log = new();
    private readonly BancoConta _banco;
    private long _agora = DateTimeOffset.Parse("2026-11-29T15:00:00Z").ToUnixTimeMilliseconds();

    public AplicacaoContaAutomacaoTests()
    {
        _banco = BancoConta.Abrir(_pasta, "Ash");
    }

    public void Dispose()
    {
        _banco.Dispose();
        SqliteConnection.ClearAllPools();
        if (Directory.Exists(_pasta))
            Directory.Delete(_pasta, true);
    }

    private AplicacaoConta Criar(bool comRepositorio = true)
    {
        var app = new AplicacaoConta(_log, ConfigPainel.Padrao with { SessaoMinimaMs = 0 }, () => _agora);
        var (especies, itens) = CatalogoTests.Catalogos();
        app.DefinirCatalogos(especies, itens);
        if (comRepositorio)
            app.UsarRepositorio(new RepositorioSessoes(_banco, _log));
        return app;
    }

    private static JsonObject Welcome(Action<JsonObject>? estado = null, Action<JsonObject>? raiz = null)
    {
        var w = Fixture.Json("welcome.json").AsObject();
        estado?.Invoke(w["estado"]!.AsObject());
        raiz?.Invoke(w);
        return w;
    }

    [Fact]
    public void Monta_o_mapa_com_o_tier_escolhido_e_acha_a_hunt_para_farmar_um_item()
    {
        var app = Criar();
        app.Receber(Welcome(e => e["level"] = 600, w => w["hunts"]!.AsArray().Add(JsonNode.Parse(
            """{"slug":"outland-1","nome":"Outland","nivel":150,"area":"outland","especies":[{"pokeId":4,"pontos":1}]}"""))), _agora);
        Assert.Equal(new DestinoFarm("outland-1", 102), app.DestinoFarm("70013", null));
        Assert.Null(app.DestinoFarm("70013", 140));
    }

    [Fact]
    public void TopCatch_vem_das_mensagens_topCatch_ranking_e_batalha()
    {
        var app = Criar();
        app.Receber(Welcome(e =>
        {
            e["level"] = 50;
            e["topCatch"] = JsonNode.Parse("""{"s":"2026-11-29","n":2,"r":0}""");
        }), _agora);
        var antes = app.Modelo().TopCatch!;
        Assert.Equal(2, antes.N);
        Assert.False(antes.ListaConhecida);
        app.Receber(JsonNode.Parse("""{"t":"topCatch","s":"2026-11-29","n":2,"e":[["69",5],["1",9]]}"""), _agora);
        app.Receber(JsonNode.Parse("""{"t":"ranking","aba":"capturas","semana":"2026-11-29","linhas":[{"nick":"a","valor":30,"level":9}]}"""), _agora);
        var m = app.Modelo().TopCatch!;
        Assert.True(m.ListaConhecida);
        Assert.Equal(2, m.Posicao!.Pos);
        Assert.Equal(new[] { "oddish", "geodude" }, m.Alvos.Select(a => a.Alvo.Slug));
        Assert.Equal("Oddish", m.Alvos[0].Nomes[0]);
        Assert.Equal(10, m.Proximo!.Marco);
        Assert.Equal(8, m.Proximo.Faltam);
        app.Receber(JsonNode.Parse("""{"t":"batalha","ev":[{"k":"topCatchNova","s":"2026-11-29","chave":43,"n":3}]}"""), _agora);
        var depois = app.Modelo().TopCatch!;
        Assert.Equal(3, depois.N);
        Assert.Equal(new[] { "geodude" }, depois.Alvos.Select(a => a.Alvo.Slug));
    }

    [Fact]
    public void Sem_jogador_nao_decide_nem_grava()
    {
        var app = Criar();
        app.SalvarPreferenciasAutomacao(PreferenciasAutomacao.Padrao with { Ligada = true, BolaSemParar = true });
        app.TiqueAutomacao();
        Assert.Empty(app.Automacao.Modelo().Comandos);
        Assert.Null(app.Modelo().TopCatch);
    }

    [Fact]
    public void Preferencias_vao_para_o_meta_e_voltam_ao_reabrir()
    {
        var app = Criar();
        var p = PreferenciasAutomacao.Padrao with { Ligada = true, Rotacao = PreferenciasAutomacao.Padrao.Rotacao with { MargemPct = 12 } };
        app.SalvarPreferenciasAutomacao(p);
        Assert.Equal(p.ParaJson().ToJsonString(), _banco.LerMeta(PreferenciasAutomacao.ChaveMeta));
        var outra = Criar();
        Assert.Equal(p.ParaJson().ToJsonString(), outra.PreferenciasAutomacao.ParaJson().ToJsonString());
    }

    [Fact]
    public void Json_invalido_no_meta_vira_padrao_ao_abrir()
    {
        _banco.GravarMeta(PreferenciasAutomacao.ChaveMeta, "{quebrado");
        var app = Criar();
        Assert.Equal(PreferenciasAutomacao.Padrao.ParaJson().ToJsonString(), app.PreferenciasAutomacao.ParaJson().ToJsonString());
    }

    [Fact]
    public void Salvar_sem_nick_nao_grava()
    {
        var app = Criar(comRepositorio: false);
        app.SalvarPreferenciasAutomacao(PreferenciasAutomacao.Padrao with { Ligada = true });
        Assert.True(app.PreferenciasAutomacao.Ligada);
        Assert.Null(_banco.LerMeta(PreferenciasAutomacao.ChaveMeta));
    }

    [Fact]
    public void Postador_padrao_simula_tudo()
    {
        var app = Criar();
        app.Receber(Welcome(), _agora);
        app.SalvarPreferenciasAutomacao(PreferenciasAutomacao.Padrao with { Ligada = true });
        Assert.True(app.Automacao.Viajar("geodude"));
        Assert.Equal(SituacaoComando.Simulado, app.Automacao.Modelo().Comandos[0].Situacao);
        Assert.Equal("hunt.select", app.Automacao.Modelo().Comandos[0].T);
    }

    [Fact]
    public void Ranking_da_automacao_vira_candidatas_de_rotacao()
    {
        var app = Criar();
        var postados = new List<Comando>();
        app.DefinirPostador((_, c) => { postados.Add(c); return SituacaoComando.Simulado; });
        app.Receber(Welcome(e =>
        {
            e["level"] = 50;
            e["huntSlug"] = "fora-do-ranking";
        }), _agora);
        app.SalvarPreferenciasAutomacao(PreferenciasAutomacao.Padrao with
        {
            Ligada = true,
            Rotacao = new PreferenciasRotacao(true, CriterioRotacao.Nivel, 1, 5),
        });
        app.TiqueAutomacao();
        _agora += 61_000;
        app.TiqueAutomacao();
        Assert.Contains(postados, c => c.T == "hunt.select" && c.ParaJson().Contains("geodude"));
    }
}
