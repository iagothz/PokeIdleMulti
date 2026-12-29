using System.Text.Json.Nodes;
using Microsoft.Data.Sqlite;
using PokeIdleDeck.Painel.Analise;
using PokeIdleDeck.Painel.Automacao;
using PokeIdleDeck.Painel.Configuracao;
using PokeIdleDeck.Painel.Conta;
using PokeIdleDeck.Painel.Persistencia;
using PokeIdleDeck.Painel.Protocolo;
using PokeIdleDeck.Painel.Registro;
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
        app.SalvarPreferenciasAutomacao(PreferenciasAutomacao.Padrao with { MargemPct = 12 });
        app.TiqueAutomacao();
        Assert.Empty(app.Automacao.Modelo().Comandos);
        Assert.Null(app.Modelo().TopCatch);
    }

    [Fact]
    public void Preferencias_vao_para_o_meta_e_voltam_ao_reabrir()
    {
        var app = Criar();
        var p = PreferenciasAutomacao.Padrao with { MargemPct = 12, OutlandTier = 150 };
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
        app.SalvarPreferenciasAutomacao(PreferenciasAutomacao.Padrao with { MargemPct = 12 });
        Assert.Equal(12, app.PreferenciasAutomacao.MargemPct);
        Assert.Null(_banco.LerMeta(PreferenciasAutomacao.ChaveMeta));
    }

    [Fact]
    public void Sem_pagina_ligada_o_pedido_nao_sai()
    {
        var app = Criar();
        app.Receber(Welcome(), _agora);
        Assert.True(app.Automacao.Viajar("geodude"));
        Assert.Equal(SituacaoComando.Recusado, app.Automacao.Modelo().Comandos[0].Situacao);
        Assert.Equal("hunt.select", app.Automacao.Modelo().Comandos[0].T);
    }

    [Fact]
    public void Preferencia_antiga_no_automatico_nao_joga_pela_pessoa()
    {
        _banco.GravarMeta(PreferenciasAutomacao.ChaveMeta, """{"modo":"automatico","ligada":true,"automaticoConfirmado":true,"viagem":true,"melhorAtivo":true,"passe":true,"prey":true,"rotacao":{"ligada":true,"criterio":"nivel","reavaliarMin":1,"margemPct":5},"farm":{"ligado":true,"item":"70013"},"topCatch":{"ligado":true,"limiteMin":20}}""");
        var app = Criar();
        var postados = new List<string>();
        app.DefinirPostador((_, c) => { postados.Add(c.T); return SituacaoComando.Enviado; });
        app.Receber(Welcome(e =>
        {
            e["level"] = 50;
            e["servidorAgora"] = _agora;
            e["huntSlug"] = "oddish";
            e["passe"] = new JsonObject { ["ultimo"] = 0, ["degrau"] = 0 };
            e["topCatch"] = JsonNode.Parse("""{"s":"2026-11-29","n":2,"r":0}""");
            e["automation"] = JsonNode.Parse("""{"prey":{"dia":"2026-11-29","cartelas":[{"lista":[1,43],"bonus":"dano","est":1,"n":[0,0,0]}]}}""");
        }), _agora);
        app.Receber(JsonNode.Parse("""{"t":"topCatch","s":"2026-11-29","n":2,"e":[["69",5],["1",9]]}"""), _agora);
        for (var i = 0; i < 1_800; i++)
        {
            _agora += 1_000;
            app.TiqueAutomacao();
        }
        Assert.All(postados, t => Assert.Contains(t, Comandos.DeLeitura));
        Assert.False(app.Modelo().Automacao!.Passe!.JaPegouHoje);
    }

    [Fact]
    public void Resultado_atrasado_de_antes_da_troca_de_conta_nao_marca_registro_da_conta_nova()
    {
        var app = Criar();
        var ids = new List<int>();
        app.DefinirPostador((id, _) => { ids.Add(id); return SituacaoComando.Enviado; });
        app.Receber(Welcome(), _agora);
        app.Automacao.PedirTopCatch();
        var antigo = ids[^1];
        using var outro = BancoConta.Abrir(_pasta, "Misty");
        app.UsarRepositorio(new RepositorioSessoes(outro, _log));
        app.Receber(Welcome(), _agora);
        app.Automacao.PedirTopCatch();
        Assert.NotEqual(antigo, ids[^1]);
        app.Automacao.AoResultado(antigo, false, MotivoRecusa.Limite);
        Assert.Equal(SituacaoComando.Enviado, app.Automacao.Modelo().Comandos[0].Situacao);
    }

    [Fact]
    public void Modelo_reaproveita_top_catch_e_shinies_enquanto_nada_muda()
    {
        var app = Criar();
        app.Receber(Welcome(e =>
        {
            e["level"] = 50;
            e["topCatch"] = JsonNode.Parse("""{"s":"2026-11-29","n":2,"r":0}""");
        }), _agora);
        var a = app.Modelo();
        var b = app.Modelo();
        Assert.Same(a.TopCatch, b.TopCatch);
        Assert.Same(a.Shinies, b.Shinies);
        app.Receber(JsonNode.Parse("""{"t":"topCatch","s":"2026-11-29","n":3,"e":[["69",5]]}"""), _agora);
        var c = app.Modelo();
        Assert.NotSame(b.TopCatch, c.TopCatch);
        Assert.Equal(3, c.TopCatch!.N);
    }

    [Fact]
    public void Troca_de_nick_na_mesma_semana_nao_herda_a_lista_do_top_catch()
    {
        var app = Criar();
        Action<JsonObject> semana = e =>
        {
            e["level"] = 50;
            e["topCatch"] = JsonNode.Parse("""{"s":"2026-11-29","n":2,"r":0}""");
        };
        app.Receber(Welcome(semana), _agora);
        app.Receber(JsonNode.Parse("""{"t":"topCatch","s":"2026-11-29","n":2,"e":[["69",5],["1",9]]}"""), _agora);
        Assert.True(app.Modelo().TopCatch!.ListaConhecida);
        using var outro = BancoConta.Abrir(_pasta, "Misty");
        app.UsarRepositorio(new RepositorioSessoes(outro, _log));
        app.Receber(Welcome(semana), _agora);
        Assert.False(app.Modelo().TopCatch!.ListaConhecida);
    }

    [Fact]
    public void Recarregar_a_pagina_esquece_a_lista_do_top_catch()
    {
        var app = Criar();
        app.Receber(Welcome(e => e["topCatch"] = JsonNode.Parse("""{"s":"2026-11-29","n":2,"r":0}""")), _agora);
        app.Receber(JsonNode.Parse("""{"t":"topCatch","s":"2026-11-29","n":2,"e":[["69",5]]}"""), _agora);
        app.ReiniciarPagina();
        Assert.False(app.Modelo().TopCatch?.ListaConhecida ?? false);
    }

    [Fact]
    public void Alterar_preferencias_com_outro_nick_e_descartado()
    {
        var app = Criar();
        app.Receber(Welcome(), _agora);
        Assert.False(app.AlterarPreferenciasAutomacao(p => p with { MargemPct = 12 }, "Misty"));
        Assert.Equal(PreferenciasAutomacao.Padrao, app.PreferenciasAutomacao);
        Assert.Null(_banco.LerMeta(PreferenciasAutomacao.ChaveMeta));
        Assert.Contains(_log.Linhas, l => l.Nivel == NivelLog.Warn && l.Msg.Contains("outra conta"));
    }

    [Fact]
    public void Alteracoes_seguidas_se_somam_sobre_as_preferencias_atuais()
    {
        var app = Criar();
        app.Receber(Welcome(), _agora);
        Assert.True(app.AlterarPreferenciasAutomacao(p => p with { OutlandTier = 150 }, "iagoths"));
        Assert.True(app.AlterarPreferenciasAutomacao(p => p with { MargemPct = 12 }, "Iagoths"));
        Assert.Equal(150, app.PreferenciasAutomacao.OutlandTier);
        Assert.Equal(12, app.PreferenciasAutomacao.MargemPct);
    }

    [Fact]
    public void Preferencias_salvas_ficam_iguais_as_que_voltam_do_banco()
    {
        var app = Criar();
        app.SalvarPreferenciasAutomacao(new PreferenciasAutomacao(Criterio.Xp, 7.5, null));
        Assert.Equal(Criar().PreferenciasAutomacao.ParaJson().ToJsonString(), app.PreferenciasAutomacao.ParaJson().ToJsonString());
    }

    [Fact]
    public void Passe_e_prey_usam_o_relogio_do_jogo_e_nao_o_do_computador()
    {
        var app = Criar();
        _agora = DateTimeOffset.Parse("2026-12-12T00:05:00-03:00").ToUnixTimeMilliseconds();
        var servidor = DateTimeOffset.Parse("2026-12-11T17:58:00-03:00").ToUnixTimeMilliseconds();
        var ontem = PokeIdleDeck.Painel.Dominio.PasseBatalha.Dia(servidor);
        app.Receber(Welcome(e =>
        {
            e["servidorAgora"] = servidor;
            e["passe"] = new JsonObject { ["ultimo"] = ontem, ["degrau"] = 4 };
        }), _agora);
        var m = app.Modelo().Automacao!;
        Assert.True(m.Passe!.JaPegouHoje);
        Assert.Equal("2026-12-11", m.Prey!.Dia.Dia);
        _agora += 3 * 60_000;
        Assert.Equal("2026-12-12", app.Modelo().Automacao!.Prey!.Dia.Dia);
    }
}
