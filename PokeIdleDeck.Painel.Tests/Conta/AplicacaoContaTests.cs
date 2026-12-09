using System.Text.Json.Nodes;
using Microsoft.Data.Sqlite;
using PokeIdleDeck.Painel.Configuracao;
using PokeIdleDeck.Painel.Conta;
using PokeIdleDeck.Painel.Dominio;
using PokeIdleDeck.Painel.Dominio.Sessao;
using PokeIdleDeck.Painel.Persistencia;
using PokeIdleDeck.Painel.Tests.Dominio;
using Modelo = PokeIdleDeck.Painel.Dominio.Sessao.Sessao;

namespace PokeIdleDeck.Painel.Tests.Conta;

public sealed class AplicacaoContaTests : IDisposable
{
    private const long T0 = 1795730000000;
    private readonly string _pasta = Path.Combine(Path.GetTempPath(), "painel-apl-" + Guid.NewGuid().ToString("N"));
    private readonly LogMemoria _log = new();
    private readonly BancoConta _banco;
    private readonly RepositorioSessoes _repo;
    private long _agora = T0;

    public AplicacaoContaTests()
    {
        _banco = BancoConta.Abrir(_pasta, "Ash");
        _repo = new RepositorioSessoes(_banco, _log);
    }

    public void Dispose()
    {
        _banco.Dispose();
        SqliteConnection.ClearAllPools();
        if (Directory.Exists(_pasta))
            Directory.Delete(_pasta, true);
    }

    private AplicacaoConta Criar(bool comCatalogo = true, bool comRepositorio = true)
    {
        var app = new AplicacaoConta(_log, ConfigPainel.Padrao with { SessaoMinimaMs = 0 }, () => _agora);
        if (comCatalogo)
        {
            var (especies, itens) = CatalogoTests.Catalogos();
            app.DefinirCatalogos(especies, itens);
        }
        if (comRepositorio)
            app.UsarRepositorio(_repo);
        return app;
    }

    private void ReproduzirFixture(AplicacaoConta app, Action<JsonObject>? ajustarWelcome = null)
    {
        var welcome = Fixture.Json("welcome.json").AsObject();
        ajustarWelcome?.Invoke(welcome);
        app.Receber(welcome, T0);
        foreach (var b in Fixture.Json("batalha-bellsprout.json").AsArray())
        {
            var em = T0 + b!["em"]!.GetValue<long>();
            app.Receber(new JsonObject { ["t"] = b["t"]!.DeepClone(), ["ev"] = b["ev"]!.DeepClone() }, em);
            _agora = em;
        }
    }

    private static void ConferirComExtensao(ModeloSessao s, JsonNode esperado)
    {
        var e = esperado["sessao"]!;
        Assert.Equal(e["huntSlug"]!.GetValue<string>(), s.HuntSlug);
        Assert.Equal(e["abates"]!.GetValue<int>(), s.Abates);
        Assert.Equal(e["capturas"]!.GetValue<int>(), s.Capturas);
        Assert.Equal(e["desmaios"]!.GetValue<int>(), s.Desmaios);
        Assert.Equal(e["golpesDados"]!.GetValue<int>(), s.GolpesDados);
        Assert.Equal(e["danoCausado"]!.GetValue<double>(), s.DanoCausado);
        var t = e["taxas"]!;
        Assert.Equal(t["msAtivo"]!.GetValue<long>(), s.Taxas.MsAtivo);
        Assert.Equal(t["xpPokemonH"]!.GetValue<double>(), s.Taxas.XpPokemonH, 9);
        Assert.Equal(t["goldH"]!.GetValue<double>(), s.Taxas.GoldH, 9);
        Assert.Equal(t["custoH"]!.GetValue<double>(), s.Taxas.CustoH, 9);
        Assert.Equal(t["lucroRealH"]!.GetValue<double>(), s.Taxas.LucroRealH, 9);
        Assert.Equal(t["custoPorAbate"]!.GetValue<double>(), s.Taxas.CustoPorAbate, 9);
        Assert.Equal(
            e["consumidos"]!.AsArray().Select(c => (c!["nome"]!.GetValue<string>(), c["qtd"]!.GetValue<int>(), c["custo"]!.GetValue<double>())),
            s.Consumidos.Select(c => (c.Nome, c.Qtd, c.Custo)));
        Assert.Equal(
            e["drops"]!.AsArray().Select(d => (d!["nome"]!.GetValue<string>(), d["qtd"]!.GetValue<long>(), d["aCadaAbates"]?.GetValue<double>())),
            s.Drops.Select(d => (d.Nome, d.Qtd, d.ACadaAbates)));
        Assert.Equal(
            e["autonomia"]!["linhas"]!.AsArray().Select(l => (l!["id"]!.GetValue<string>(), l["nome"]!.GetValue<string>(), l["usados"]!.GetValue<int>(), l["estoque"]!.GetValue<long>())),
            s.Autonomia.Linhas.Select(l => (l.Id, l.Nome, l.Usados, l.Estoque)));
        Assert.Equal(e["autonomia"]!["totais"]!.AsArray().Count, s.Autonomia.Totais.Count);
        Assert.Equal(e["tipo"]!["ofensiva"]?.GetValue<double>(), s.Tipo?.Ofensiva);
        Assert.Equal(e["tipo"]!["especiesConhecidas"]!.GetValue<int>(), s.Tipo?.EspeciesConhecidas);
    }

    [Fact]
    public void Batalha_da_fixture_gera_modelo_com_abates_xp_e_lucro()
    {
        var app = Criar();
        ReproduzirFixture(app);
        var m = app.Modelo();
        var esperado = Fixture.Json("aplicacao-extensao-com-catalogo.json");
        Assert.Equal(esperado["agora"]!.GetValue<long>(), _agora);
        ConferirComExtensao(m.Sessao!, esperado);
        Assert.Equal(new ModeloFarm(null, 1, 0, 0, 0), m.Farm);
        Assert.Null(m.Sazonal);
    }

    [Fact]
    public void Sem_catalogo_os_nomes_vem_do_jogo_ou_viram_Item_id_e_o_preco_e_zero()
    {
        var app = Criar(comCatalogo: false);
        ReproduzirFixture(app);
        ConferirComExtensao(app.Modelo().Sessao!, Fixture.Json("aplicacao-extensao-sem-catalogo.json"));

        var outra = new AplicacaoConta(_log, ConfigPainel.Padrao with { SessaoMinimaMs = 0 }, () => _agora);
        ReproduzirFixture(outra, w => w["itensNossos"] = Fixture.J("""[{"id":11,"name":"Poção do jogo","category":"potion","npcPrice":7}]"""));
        var pocao = outra.Modelo().Sessao!.Consumidos[0];
        Assert.Equal(("Poção do jogo", 1, 7d), (pocao.Nome, pocao.Qtd, pocao.Custo));
    }

    [Fact]
    public void Catalogo_que_chega_depois_entra_no_proximo_modelo()
    {
        var app = Criar(comCatalogo: false);
        ReproduzirFixture(app);
        Assert.Equal("Item 11", app.Modelo().Sessao!.Consumidos[0].Nome);
        var (especies, itens) = CatalogoTests.Catalogos();
        app.DefinirCatalogos(especies, itens);
        ConferirComExtensao(app.Modelo().Sessao!, Fixture.Json("aplicacao-extensao-com-catalogo.json"));
    }

    [Fact]
    public void Ir_ao_centro_encerra_a_sessao_e_salva_no_repositorio()
    {
        var app = Criar();
        ReproduzirFixture(app);
        Assert.DoesNotContain(_repo.Listar(), s => !s.Aberta);
        app.Receber(Fixture.J("""{"t":"estado","estado":{"noCentro":true}}"""), _agora + 1000);
        var salva = Assert.Single(_repo.Listar());
        Assert.Equal(("bellsprout", false, 3), (salva.HuntSlug, salva.Aberta, salva.Abates));
        Assert.Null(app.Modelo().Sessao);
        Assert.Equal(1, app.Modelo().SessoesSalvas);
    }

    [Fact]
    public void Grava_o_dia_de_hoje_nas_sessoes_salvas_de_hoje_sem_registro_so_uma_vez()
    {
        const long Fim = 10 * 86_400_000L;
        var deHoje = Modelo.NovaSessao("bellsprout", "Bellsprout", Fim - 5_000);
        deHoje.Aberta = false;
        var deOntem = Modelo.NovaSessao("oddish", "Oddish", Fim - 2 * 86_400_000L);
        deOntem.Aberta = false;
        _repo.Salvar(deHoje);
        _repo.Salvar(deOntem);
        var app = Criar();
        app.Receber(Fixture.J("{\"t\":\"welcome\",\"estado\":{\"nick\":\"x\",\"level\":209,\"diaSazonal\":{\"tipo\":\"FIRE\",\"fim\":" + Fim + "},\"loja\":{\"medianaServidor\":1296}}}"), 0);
        app.Receber(Fixture.J("""{"t":"estado","estado":{"gold":1}}"""), 0);
        var porSlug = _repo.Listar().ToDictionary(s => s.HuntSlug);
        Assert.Equal(new SazonalDaSessao("FIRE", true), porSlug["bellsprout"].Sazonal);
        Assert.Null(porSlug["oddish"].Sazonal);
        var gravacoes = _log.Linhas.Count(l => l.Msg == "Dia sazonal gravado na sessão");
        Assert.Equal(1, gravacoes);
    }

    [Fact]
    public void Normaliza_sessoes_salvas_por_versoes_anteriores()
    {
        _banco.Executar(
            "INSERT INTO sessoes (id, huntSlug, inicio, json) VALUES ('v1', 'bellsprout', 0, $json);",
            ("$json", """{"id":"v1","schemaVersion":1,"huntSlug":"bellsprout","huntNome":"Bellsprout","inicio":0,"fim":0,"msAtivo":0,"xpTreinador":0,"xpPokemon":0,"gold":0,"abates":0,"capturas":0,"shiniesVistos":0,"shinies":0,"bolas":{},"pocoes":{},"revives":{},"drops":{},"spawns":{},"aberta":false}"""));
        var app = Criar();
        var s = Assert.Single(app.Sessoes);
        Assert.Equal((Modelo.VersaoSessao, 0, 0), (s.SchemaVersion, s.Tokens.Count, s.GolpesRecebidos));
        Assert.Equal(1, app.Modelo().SessoesSalvas);
    }

    [Fact]
    public void Mostra_a_bike_os_postos_e_a_previsao_de_quem_recebe_XP_Share()
    {
        var app = Criar();
        var welcome = Fixture.Json("welcome.json").AsObject();
        var estado = welcome["estado"]!.AsObject();
        estado["pokemons"]!.AsArray().Add(Fixture.J("""{"id":3,"level":10,"xp":0,"xpNivel":0,"xpProximo":1000,"heldItemId":70050}"""));
        estado["casa"] = Fixture.J("""{"lista":[{"id":1,"rar":"rara","postos":[2]}]}""");
        estado["bicicleta"] = Fixture.J("""{"equipadaRar":"rara"}""");
        app.Receber(welcome, T0);
        var farm = app.Modelo().Farm!;
        Assert.Equal(new ModeloFarm(Raridade.Rara, 2.6, 1, 1, 0.8), farm with { PctXpShare = Math.Round(farm.PctXpShare, 10) });
    }

    [Fact]
    public void Meta_salva_vale_se_maior_que_o_nivel_senao_proximo_nivel()
    {
        var app = Criar();
        app.Receber(Fixture.Json("welcome.json"), T0);
        Assert.Equal((5, false), (app.Modelo().Meta!.Nivel, app.Modelo().Meta!.Definida));
        app.DefinirMetaTreinador(10);
        Assert.Equal((10, true), (app.Modelo().Meta!.Nivel, app.Modelo().Meta!.Definida));
        Assert.Equal("""{"Treinador":10}""", _banco.LerMeta("painel.metas"));
        var reaberta = Criar();
        reaberta.Receber(Fixture.Json("welcome.json"), T0);
        Assert.Equal((10, true), (reaberta.Modelo().Meta!.Nivel, reaberta.Modelo().Meta!.Definida));
        app.DefinirMetaTreinador(3);
        Assert.Equal((5, false), (app.Modelo().Meta!.Nivel, app.Modelo().Meta!.Definida));
        app.DefinirMetaTreinador(null);
        Assert.Equal("{}", _banco.LerMeta("painel.metas"));
    }

    [Fact]
    public void Resumo_mede_ate_2_minutos_ativos()
    {
        var app = Criar();
        Assert.Equal(new ResumoFaixa(false, null, null, null, null), app.Modelo().Resumo);
        ReproduzirFixture(app);
        var antes = app.Modelo().Resumo;
        Assert.True(antes.Medindo);
        foreach (var dt in new[] { 20_000L, 40_000L })
        {
            _agora += dt / 2;
            app.Receber(Fixture.J("""{"t":"batalha","ev":[{"k":"morte","quem":"selvagem","xp":5,"ouro":10}]}"""), _agora);
        }
        _agora += 20_000;
        var depois = app.Modelo();
        Assert.True(depois.Sessao!.Taxas.MsAtivo >= 120_000);
        Assert.False(depois.Resumo.Medindo);
        Assert.Equal(depois.Sessao.Taxas.XpPokemonH, depois.Resumo.XpPokemonH);
        Assert.Equal(depois.Sessao.Taxas.LucroRealH, depois.Resumo.LucroRealH);
    }

    [Fact]
    public void Eta_da_meta_so_usa_o_ritmo_da_sessao_depois_de_5_minutos_ativos()
    {
        var app = Criar();
        ReproduzirFixture(app);
        var cedo = app.Modelo();
        Assert.True(cedo.Sessao!.Taxas.MsAtivo < 300_000);
        Assert.Null(cedo.Meta!.MsAte);
        while (app.Modelo().Sessao!.Taxas.MsAtivo < 300_000)
        {
            _agora += 20_000;
            app.Receber(Fixture.J("""{"t":"batalha","ev":[{"k":"morte","quem":"selvagem","xp":5,"ouro":10}]}"""), _agora);
        }
        Assert.NotNull(app.Modelo().Meta!.MsAte);
    }
}
