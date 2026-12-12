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
}
