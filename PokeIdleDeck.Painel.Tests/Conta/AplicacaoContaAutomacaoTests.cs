using System.Text.Json.Nodes;
using Microsoft.Data.Sqlite;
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
        app.SalvarPreferenciasAutomacao(PreferenciasAutomacao.Padrao with { Modo = ModoAutomacao.Automatico, BolaSemParar = true });
        app.TiqueAutomacao();
        Assert.Empty(app.Automacao.Modelo().Comandos);
        Assert.Null(app.Modelo().TopCatch);
    }

    [Fact]
    public void Preferencias_vao_para_o_meta_e_voltam_ao_reabrir()
    {
        var app = Criar();
        var p = PreferenciasAutomacao.Padrao with { Modo = ModoAutomacao.Automatico, Rotacao = PreferenciasAutomacao.Padrao.Rotacao with { MargemPct = 12 } };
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
        app.SalvarPreferenciasAutomacao(PreferenciasAutomacao.Padrao with { Modo = ModoAutomacao.Automatico });
        Assert.True(app.PreferenciasAutomacao.Ligada);
        Assert.Null(_banco.LerMeta(PreferenciasAutomacao.ChaveMeta));
    }

    [Fact]
    public void Postador_padrao_simula_tudo()
    {
        var app = Criar();
        app.Receber(Welcome(), _agora);
        app.SalvarPreferenciasAutomacao(PreferenciasAutomacao.Padrao with { Modo = ModoAutomacao.Automatico });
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
            Modo = ModoAutomacao.Automatico,
            Rotacao = new PreferenciasRotacao(true, CriterioRotacao.Nivel, 1, 5),
        });
        app.TiqueAutomacao();
        _agora += 61_000;
        app.TiqueAutomacao();
        Assert.Contains(postados, c => c.T == "hunt.select" && c.ParaJson().Contains("geodude"));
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
    public void Modelo_reaproveita_top_catch_shinies_e_itens_enquanto_nada_muda()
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
        Assert.Same(a.ItensCompraveis, b.ItensCompraveis);
        app.Receber(JsonNode.Parse("""{"t":"topCatch","s":"2026-11-29","n":3,"e":[["69",5]]}"""), _agora);
        var c = app.Modelo();
        Assert.NotSame(b.TopCatch, c.TopCatch);
        Assert.Equal(3, c.TopCatch!.N);
        app.Receber(JsonNode.Parse("""{"t":"estado","estado":{"gold":1}}"""), _agora);
        Assert.NotSame(c.ItensCompraveis, app.Modelo().ItensCompraveis);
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
        Assert.Null(app.AlvosTopCatch(new HashSet<string>()));
    }

    [Fact]
    public void Recarregar_a_pagina_esquece_a_lista_do_top_catch()
    {
        var app = Criar();
        app.Receber(Welcome(e => e["topCatch"] = JsonNode.Parse("""{"s":"2026-11-29","n":2,"r":0}""")), _agora);
        app.Receber(JsonNode.Parse("""{"t":"topCatch","s":"2026-11-29","n":2,"e":[["69",5]]}"""), _agora);
        app.ReiniciarPagina();
        Assert.Null(app.SemanaTopCatch());
    }

    [Fact]
    public void Alterar_preferencias_com_outro_nick_e_descartado()
    {
        var app = Criar();
        app.Receber(Welcome(), _agora);
        Assert.False(app.AlterarPreferenciasAutomacao(p => p with { Modo = ModoAutomacao.Automatico }, "Misty"));
        Assert.False(app.PreferenciasAutomacao.Ligada);
        Assert.Null(_banco.LerMeta(PreferenciasAutomacao.ChaveMeta));
        Assert.Contains(_log.Linhas, l => l.Nivel == NivelLog.Warn && l.Msg.Contains("outra conta"));
    }

    [Fact]
    public void Alteracoes_seguidas_se_somam_sobre_as_preferencias_atuais()
    {
        var app = Criar();
        app.Receber(Welcome(), _agora);
        Assert.True(app.AlterarPreferenciasAutomacao(p => p with { Modo = ModoAutomacao.Automatico }, "iagoths"));
        Assert.True(app.AlterarPreferenciasAutomacao(p => p with { Rotacao = p.Rotacao with { MargemPct = 12 } }, "Iagoths"));
        Assert.True(app.PreferenciasAutomacao.Ligada);
        Assert.Equal(12, app.PreferenciasAutomacao.Rotacao.MargemPct);
    }

    [Fact]
    public void Preferencias_salvas_ficam_iguais_as_que_voltam_do_banco()
    {
        var app = Criar();
        var regra = PreferenciasAutomacao.RegraPadrao(KindCompra.Ball, 1) with { Alvo = 5_000_000 };
        app.SalvarPreferenciasAutomacao(PreferenciasAutomacao.Padrao with { Reposicao = PreferenciasAutomacao.Padrao.Reposicao with { Regras = [regra] } });
        Assert.Equal(Criar().PreferenciasAutomacao.ParaJson().ToJsonString(), app.PreferenciasAutomacao.ParaJson().ToJsonString());
    }

    [Fact]
    public void Pausa_sobrevive_a_troca_de_conta()
    {
        var app = Criar();
        app.Receber(Welcome(), _agora);
        app.PausarAutomacao(_agora + 1000);
        using var outro = BancoConta.Abrir(_pasta, "Misty");
        app.UsarRepositorio(new RepositorioSessoes(outro, _log));
        app.Receber(Welcome(), _agora);
        Assert.Equal(_agora + 1000, app.Automacao.Modelo().PausaAte);
        app.RetomarAutomacao();
        Assert.Null(app.Automacao.Modelo().PausaAte);
    }

    [Fact]
    public void Recuo_volta_para_recomendar_e_mostra_o_aviso_ate_escolher_o_modo_de_novo()
    {
        var app = Criar();
        app.Receber(Welcome(), _agora);
        app.DefinirPostador((_, _) => SituacaoComando.Enviado);
        app.SalvarPreferenciasAutomacao(PreferenciasAutomacao.Padrao with { Modo = ModoAutomacao.Automatico });
        for (var i = 0; i < Guardiao.FalhasParaRecuar; i++)
        {
            app.Automacao.Viajar("h" + i);
            app.Automacao.AoResultado(app.Automacao.Emissor.ProximoId - 1, false, MotivoRecusa.Timeout);
        }
        Assert.Equal(ModoAutomacao.Recomendar, app.PreferenciasAutomacao.Modo);
        Assert.StartsWith("Voltei para Recomendar", app.Modelo().Automacao!.Aviso);
        app.SalvarPreferenciasAutomacao(app.PreferenciasAutomacao with { Modo = ModoAutomacao.Automatico });
        Assert.Null(app.Modelo().Automacao!.Aviso);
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

    [Fact]
    public void Prey_escolhe_da_hunt_atual_no_automatico()
    {
        var app = Criar();
        var postados = new List<string>();
        app.DefinirPostador((_, c) => { postados.Add(c.ParaJson()); return SituacaoComando.Enviado; });
        app.Receber(Welcome(e =>
        {
            e["servidorAgora"] = _agora;
            e["huntSlug"] = "oddish";
            e["automation"] = JsonNode.Parse("""{"prey":{"dia":"2026-11-29","cartelas":[{"lista":[1,43],"bonus":"dano","est":1,"n":[0,0,0]}]}}""");
        }, w => w["hunts"] = JsonNode.Parse("""[{"slug":"oddish","nome":"Oddish","nivel":1,"especies":[{"pokeId":43,"pontos":1}]}]""")), _agora);
        app.SalvarPreferenciasAutomacao(PreferenciasAutomacao.Padrao with { Modo = ModoAutomacao.Automatico, Prey = true });
        app.TiqueAutomacao();
        Assert.Contains("""{"t":"prey.escolher","cartela":0,"dia":"2026-11-29","pk":43}""", postados);
    }

    [Fact]
    public void Sem_o_catalogo_de_especies_o_prey_nao_escolhe_pelo_ranking()
    {
        var app = new AplicacaoConta(_log, ConfigPainel.Padrao with { SessaoMinimaMs = 0 }, () => _agora);
        app.UsarRepositorio(new RepositorioSessoes(_banco, _log));
        var postados = new List<string>();
        app.DefinirPostador((_, c) => { postados.Add(c.T); return SituacaoComando.Enviado; });
        app.Receber(Welcome(e =>
        {
            e["servidorAgora"] = _agora;
            e["huntSlug"] = null;
            e["automation"] = JsonNode.Parse("""{"prey":{"dia":"2026-11-29","cartelas":[{"lista":[1,43],"bonus":"dano","est":1,"n":[0,0,0]}]}}""");
        }, w => w["hunts"] = JsonNode.Parse("""[{"slug":"oddish","nome":"Oddish","nivel":1,"especies":[{"pokeId":43,"pontos":1}]}]""")), _agora);
        app.SalvarPreferenciasAutomacao(PreferenciasAutomacao.Padrao with { Modo = ModoAutomacao.Automatico, Prey = true });
        app.TiqueAutomacao();
        Assert.DoesNotContain("prey.escolher", postados);
        Assert.Equal(PreyAutomatico.MotivoSemRanking, app.Modelo().Automacao!.Prey!.Motivos[0]);
        var (especies, itens) = CatalogoTests.Catalogos();
        app.DefinirCatalogos(especies, itens);
        _agora += 60_000;
        app.TiqueAutomacao();
        Assert.Contains("prey.escolher", postados);
    }
}
