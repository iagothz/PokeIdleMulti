using System.Text.Json.Nodes;
using Microsoft.Data.Sqlite;
using PokeIdleDeck.Painel.Analise;
using PokeIdleDeck.Painel.Apresentacao;
using PokeIdleDeck.Painel.Configuracao;
using PokeIdleDeck.Painel.Conta;
using PokeIdleDeck.Painel.Dominio.Sessao;
using PokeIdleDeck.Painel.Persistencia;
using PokeIdleDeck.Painel.Tests.Dominio;

namespace PokeIdleDeck.Painel.Tests.Conta;

public sealed class BestiarioContaTests : IDisposable
{
    private const long Hora = 3_600_000;
    private const long Agora = 1_800_000_000_000;
    private readonly string _pasta = Path.Combine(Path.GetTempPath(), "painel-best-" + Guid.NewGuid().ToString("N"));
    private readonly LogMemoria _log = new();
    private readonly BancoConta _banco;
    private readonly RepositorioSessoes _repo;

    public BestiarioContaTests()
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

    [Fact]
    public void Bestiario_sem_welcome_mostra_vazio()
    {
        var app = Criar();
        Assert.Null(app.Bestiario());
        Assert.Equal(VistaBestiario.TextoSemLogin, VistaBestiario.Montar(null, VistaBestiario.Todos, id => "").Vazio);
    }

    [Fact]
    public void Texto_do_bp_em_percentual_com_duas_casas()
    {
        Assert.Equal("+0,05%", VistaBestiario.TextoBp(5));
        Assert.Equal("+0,50%", VistaBestiario.TextoBp(50));
    }

    [Fact]
    public void Bonus_por_elemento_e_especies_mais_perto_do_degrau()
    {
        var app = Criar();
        app.Receber(Welcome(e => e["pokedex"] = JsonNode.Parse("""{"74":{"k":30000},"69":{"k":24000}}""")), 0);
        var v = VistaBestiario.Montar(app.Bestiario(), VistaBestiario.Todos, app.NomeEspecie);
        Assert.Null(v.Vazio);
        var rocha = v.Tipos.Single(t => t.Tipo == "ROCK");
        Assert.Equal(("+0,05%", "1 / 1"), (rocha.Bonus, rocha.Especies));
        var primeiro = v.Proximos.First(l => l.Ritmo == "sem sessão");
        Assert.Equal(("Bellsprout", "24.000", $"25{Formatar.Espaco}mil → +0,05%", "1.000"), (primeiro.Especie, primeiro.Abates, primeiro.Proximo, primeiro.Faltam));
        Assert.Contains($"25{Formatar.Espaco}mil abates (+0,05%)", v.Explicacao);
    }

    [Fact]
    public void Filtro_por_elemento_limita_os_proximos()
    {
        var app = Criar();
        app.Receber(Welcome(e => e["pokedex"] = JsonNode.Parse("""{"74":{"k":30000},"69":{"k":24000}}""")), 0);
        var b = app.Bestiario();
        var v = VistaBestiario.Montar(b, "DRAGON", app.NomeEspecie);
        Assert.Empty(v.Proximos);
        Assert.Equal(VistaBestiario.NenhumProximo, v.SemProximos);
        Assert.All(VistaBestiario.Montar(b, "GRASS", app.NomeEspecie).Proximos, l => Assert.Contains("GRASS", l.Tipos));
    }
}
