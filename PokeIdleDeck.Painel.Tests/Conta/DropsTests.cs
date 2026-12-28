using System.Text.Json.Nodes;
using Microsoft.Data.Sqlite;
using PokeIdleDeck.Painel.Analise;
using PokeIdleDeck.Painel.Automacao;
using PokeIdleDeck.Painel.Apresentacao;
using PokeIdleDeck.Painel.Configuracao;
using PokeIdleDeck.Painel.Conta;
using PokeIdleDeck.Painel.Dominio.Sessao;
using PokeIdleDeck.Painel.Persistencia;
using PokeIdleDeck.Painel.Tests.Dominio;

namespace PokeIdleDeck.Painel.Tests.Conta;

public sealed class DropsTests : IDisposable
{
    private const long Hora = 3_600_000;
    private const long Agora = 1_800_000_000_000;
    private readonly string _pasta = Path.Combine(Path.GetTempPath(), "painel-drops-" + Guid.NewGuid().ToString("N"));
    private readonly LogMemoria _log = new();
    private readonly BancoConta _banco;
    private readonly RepositorioSessoes _repo;

    public DropsTests()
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

    private AplicacaoConta Criar(params Sessao[] salvas)
    {
        foreach (var s in salvas)
            _repo.Salvar(s);
        var app = new AplicacaoConta(_log, ConfigPainel.Padrao with { SessaoMinimaMs = 0 }, () => Agora);
        var (especies, itens) = CatalogoTests.Catalogos();
        app.DefinirCatalogos(especies, itens);
        app.UsarRepositorio(_repo);
        return app;
    }

    private static JsonObject Welcome(Action<JsonObject>? estado = null, Action<JsonObject>? raiz = null)
    {
        var w = Fixture.Json("welcome.json").AsObject();
        estado?.Invoke(w["estado"]!.AsObject());
        raiz?.Invoke(w);
        return w;
    }

    private static JsonObject ComOutland() => Welcome(e => e["level"] = 600, w => w["hunts"]!.AsArray().Add(JsonNode.Parse("""{"slug":"outland-1","nome":"Outland","nivel":150,"area":"outland","especies":[{"pokeId":4,"pontos":1}]}""")));

    private static string Tudo(VistaDrops v) => string.Join('\n', v.Textos());

    [Fact]
    public void Drops_sem_welcome_mostra_vazio()
    {
        var m = Criar().Drops(null);
        Assert.Empty(m.Linhas);
        var v = VistaDrops.Montar(m, PreferenciasAutomacao.Padrao, null, VisaoDrops.Item, null, null);
        Assert.Equal(VistaDrops.TextoSemLogin, v.Vazio);
    }

    [Fact]
    public void Onde_cai_por_item_com_o_tier_da_outland()
    {
        var app = Criar();
        app.Receber(ComOutland(), 0);
        var maximo = app.Drops(null);
        var v = VistaDrops.Montar(maximo, PreferenciasAutomacao.Padrao, maximo.Tier, VisaoDrops.Item, "70013", null);
        Assert.Contains("Meu maior liberado (Outland 2, ×1,1)", v.Tiers[0].Texto);
        Assert.Equal("70013", v.Item);
        var outland = v.Onde.Single(o => o.Nome.StartsWith("Outland nv 150", StringComparison.Ordinal));
        Assert.Contains("Outland", outland.Nome);
        Assert.Equal("0,00044%", outland.Chance);
        var tier140 = app.Drops(140);
        var v140 = VistaDrops.Montar(tier140, PreferenciasAutomacao.Padrao with { OutlandTier = 140 }, maximo.Tier, VisaoDrops.Item, "70013", null);
        Assert.Contains(v140.Onde, o => o.Chance == "0,008%");
    }

    [Fact]
    public void Farmar_item_desliga_topcatch()
    {
        var p = PreferenciasAutomacao.Padrao with { Modo = ModoAutomacao.Recomendar, TopCatch = PreferenciasAutomacao.Padrao.TopCatch with { Ligado = true } };
        var farmando = VistaDrops.Farmar(p, "70013", "Bicycle Fragment");
        Assert.Equal(new PreferenciasFarm(true, "70013", "Bicycle Fragment"), farmando.Farm);
        Assert.False(farmando.TopCatch.Ligado);
        var parado = VistaDrops.PararFarm(farmando);
        Assert.False(parado.Farm.Ligado);
        Assert.Equal("70013", parado.Farm.Item);
    }

    [Fact]
    public void Farmando_mostra_aviso_e_botao_de_parar()
    {
        var app = Criar();
        app.Receber(ComOutland(), 0);
        var m = app.Drops(null);
        var p = VistaDrops.Farmar(PreferenciasAutomacao.Padrao with { Modo = ModoAutomacao.Recomendar }, "70013", "Bicycle Fragment");
        var v = VistaDrops.Montar(m, p, m.Tier, VisaoDrops.Item, "70013", null);
        Assert.Equal("Parar de farmar", v.BotaoFarm);
        Assert.StartsWith("Farmando Bicycle Fragment", v.AvisoFarm);
        Assert.Null(v.AvisoDesligada);
        var desligada = VistaDrops.Montar(m, PreferenciasAutomacao.Padrao, m.Tier, VisaoDrops.Item, "70013", null);
        Assert.Equal("Farmar este item", desligada.BotaoFarm);
        Assert.False(desligada.FarmHabilitado);
        Assert.NotNull(desligada.AvisoDesligada);
    }

    [Fact]
    public void Visao_por_hunt_lista_os_drops_da_hunt()
    {
        var app = Criar();
        app.Receber(ComOutland(), 0);
        var m = app.Drops(null);
        var v = VistaDrops.Montar(m, PreferenciasAutomacao.Padrao, m.Tier, VisaoDrops.Hunt, null, "outland-1");
        Assert.Equal("outland-1", v.Hunt);
        Assert.Contains(v.DropsHunt, d => d.Nome.Contains("Boss Token", StringComparison.Ordinal));
        Assert.Contains("Boss Token", Tudo(v));
    }

    [Theory]
    [InlineData(VisaoDrops.Item)]
    [InlineData(VisaoDrops.Hunt)]
    public void Avisa_o_bonus_de_loot_que_ja_entra_nas_pedras(VisaoDrops visao)
    {
        var app = Criar();
        string Dica()
        {
            var m = app.Drops(null);
            return VistaDrops.Montar(m, PreferenciasAutomacao.Padrao, m.Tier, visao, null, null).DicaTier!;
        }
        app.Receber(Welcome(), 0);
        Assert.DoesNotContain("bônus de loot", Dica());
        app.Receber(Welcome(e => e["guildBonusPct"] = 10), 0);
        Assert.EndsWith("As pedras já contam o seu bônus de loot de +10%.", Dica());
    }

    [Fact]
    public void Multiplicador_do_tier_mostra_ate_tres_casas()
    {
        Assert.Equal("×1,125", VistaDrops.RotuloMult(1.125));
        Assert.Equal("×1,1", VistaDrops.RotuloMult(1.1));
        Assert.Equal("×2", VistaDrops.RotuloMult(2));
    }

    [Fact]
    public void Outland_com_varias_hunts_vem_recolhida_e_abre_no_grupo()
    {
        var app = Criar();
        app.Receber(Welcome(e => e["level"] = 600, w =>
        {
            w["hunts"]!.AsArray().Add(JsonNode.Parse("""{"slug":"outland-1","nome":"Outland","nivel":150,"area":"outland","especies":[{"pokeId":4,"pontos":1}]}"""));
            w["hunts"]!.AsArray().Add(JsonNode.Parse("""{"slug":"outland-2","nome":"Outland B","nivel":160,"area":"outland","especies":[{"pokeId":4,"pontos":1}]}"""));
        }), 0);
        var m = app.Drops(null);
        var fechada = VistaDrops.Montar(m, PreferenciasAutomacao.Padrao, m.Tier, VisaoDrops.Item, "70013", null);
        Assert.Single(fechada.Onde, o => o.Grupo);
        Assert.StartsWith("▸ Outland (2 hunts)", fechada.Onde.Single(o => o.Grupo).Nome);
        Assert.DoesNotContain(fechada.Onde, o => !o.Grupo && o.Nome.StartsWith("Outland", StringComparison.Ordinal));
        var aberta = VistaDrops.Montar(m, PreferenciasAutomacao.Padrao, m.Tier, VisaoDrops.Item, "70013", null, outlandAberta: true);
        Assert.StartsWith("▾ Outland (2 hunts)", aberta.Onde.Single(o => o.Grupo).Nome);
        Assert.Equal(2, aberta.Onde.Count(o => !o.Grupo && o.Nome.StartsWith("Outland", StringComparison.Ordinal)));
    }

    private static JsonNode Limites(long bicicleta, long token) => JsonNode.Parse(
        $$"""{"t":"tetosDoDia","faltaMs":21600000,"tetos":[{"itemId":70013,"hoje":{{bicicleta}},"teto":5000},{"itemId":70000,"hoje":{{token}},"teto":200000}]}""")!;

    private static VistaDrops PorItem(AplicacaoConta app, string item) =>
        VistaDrops.Montar(app.Drops(null), PreferenciasAutomacao.Padrao, null, VisaoDrops.Item, item, null);

    [Fact]
    public void Por_item_a_nota_diz_quanto_do_limite_ja_caiu_e_se_ele_acaba_hoje()
    {
        var app = Criar();
        app.Receber(ComOutland(), 0);
        Assert.Equal(VistaDrops.TextoEsperandoLimite, PorItem(app, "70013").NotaLimite);
        app.Receber(Limites(2500, 180_000), Agora);
        var folga = PorItem(app, "70013");
        Assert.Equal("Limite do servidor: caíram 2.500 de 5.000 hoje. Nesse ritmo não acaba antes de zerar, em 6h 00min.", folga.NotaLimite);
        Assert.False(folga.LimiteEsgotado);
        Assert.Contains(folga.NotaLimite!, Tudo(folga));
        Assert.Contains("O por hora já desconta isso: conta só 83% do dia.", PorItem(app, "70000").NotaLimite);
    }

    [Fact]
    public void Por_item_esgotado_avisa_quando_volta_a_cair()
    {
        var app = Criar();
        app.Receber(ComOutland(), 0);
        app.Receber(Limites(5000, 0), Agora);
        var v = PorItem(app, "70013");
        Assert.True(v.LimiteEsgotado);
        Assert.StartsWith("O limite do servidor acabou por hoje (5.000): só volta a cair em 6h 00min.", v.NotaLimite);
    }

    [Fact]
    public void Item_sem_limite_diario_nao_mostra_nota()
    {
        var app = Criar();
        app.Receber(ComOutland(), 0);
        Assert.Null(PorItem(app, "70018").NotaLimite);
        app.Receber(Limites(5000, 0), Agora);
        Assert.Null(PorItem(app, "70018").NotaLimite);
    }

    [Fact]
    public void Por_hunt_marca_o_drop_que_acabou_por_hoje()
    {
        var app = Criar();
        app.Receber(ComOutland(), 0);
        app.Receber(Limites(5000, 0), Agora);
        var v = VistaDrops.Montar(app.Drops(null), PreferenciasAutomacao.Padrao, null, VisaoDrops.Hunt, null, "outland-1");
        Assert.EndsWith("acabou por hoje", v.DropsHunt.Single(d => d.Esgotado).Nome);
        Assert.Contains("O por hora já conta o limite diário do servidor, que zera em 6h 00min.", v.ResumoHunt);
        Assert.EndsWith("Acabou por hoje: Bicycle Fragment.", v.ResumoHunt);
    }

    [Fact]
    public void So_a_aba_pede_o_limite_ao_jogo_e_a_automacao_nao()
    {
        var enviados = new List<string>();
        var app = Criar();
        app.DefinirPostador((_, c) =>
        {
            enviados.Add(c.T);
            return SituacaoComando.Enviado;
        });
        app.Drops(null);
        Assert.Empty(enviados);
        app.Receber(ComOutland(), 0);
        app.DestinoFarm("70013", null);
        Assert.Empty(enviados);
        app.Drops(null);
        app.Drops(null);
        Assert.Single(enviados, "wiki.economia");
    }
}
