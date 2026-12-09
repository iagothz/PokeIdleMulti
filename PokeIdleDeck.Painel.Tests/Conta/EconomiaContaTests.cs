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

public sealed class EconomiaContaTests : IDisposable
{
    private const long Hora = 3_600_000;
    private const long Agora = 1_800_000_000_000;
    private readonly string _pasta = Path.Combine(Path.GetTempPath(), "painel-eco-" + Guid.NewGuid().ToString("N"));
    private readonly LogMemoria _log = new();
    private readonly BancoConta _banco;
    private readonly RepositorioSessoes _repo;

    public EconomiaContaTests()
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

    private static JsonNode Estado(string json) => JsonNode.Parse($$"""{"t":"estado","estado":{{json}}}""")!;

    private static string Tudo(VistaEconomia v) => string.Join(Environment.NewLine, v.Textos());

    private static Sessao SessaoComAutocatch()
    {
        var s = Sessao.NovaSessao("bellsprout", "Bellsprout", 0);
        s.Id = "autocatch";
        s.MsAtivo = 600_000;
        s.Abates = 200;
        s.Aberta = false;
        s.Bolas = new() { ["1"] = 100 };
        s.Capturas = 4;
        s.VendasAuto = 3_600;
        s.Consumo = new long[] { 1, 2, 3, 4 }.Select(t => new ConsumoRegistrado(t, "captura", Sp: 69, V: 900)).ToList();
        return s;
    }

    [Fact]
    public void Economia_sem_welcome_mostra_vazio()
    {
        var app = Criar();
        Assert.Null(app.Economia());
        Assert.Equal(VistaEconomia.TextoSemHunt, VistaEconomia.Montar(null).Vazio);
    }

    [Fact]
    public void Captura_por_bola_melhor_bola_shiny_e_pedras()
    {
        var app = Criar();
        app.Receber(Welcome(e => e["balls"] = JsonNode.Parse("""{"1":30}""")), 0);
        app.Receber(Estado("""{"huntSlug":"geodude"}"""), 1000);
        var v = VistaEconomia.Montar(app.Economia());
        var t = Tudo(v);
        Assert.Contains("Economia em Geodude", t);
        Assert.Matches("Geodude.*melhor: Poke Ball", t);
        Assert.Matches(@"1 shiny a cada\s*2\.000 arremessos", t);
        Assert.Contains("Rock Stone", t);
    }

    [Fact]
    public void Veredito_do_autocatch_com_gold_liquido_e_xp_por_hora()
    {
        var app = Criar(SessaoComAutocatch());
        app.Receber(Welcome(), 0);
        var t = Tudo(VistaEconomia.Montar(app.Economia()));
        Assert.Contains("Vale ligar o autocatch e vender?", t);
        Assert.Matches(@"Gold líquido:\s*[+−-]?[\d.,]+", t);
        Assert.Matches(@"medido \(4 capturas em 100 bolas\)", t);
        Assert.Contains("média de 4 vendas automáticas", t);
        Assert.Contains("atrasa os abates", t);
        Assert.Contains("Chance real de captura nesta hunt", t);
        Assert.Matches(@"4\s*/\s*100", t);
        Assert.Matches(@"4 capturas contra [\d,]+ esperadas", t);
    }

    [Fact]
    public void Taxa_nao_finita_vira_traco()
    {
        Assert.Equal(Formatar.Vazio, VistaEconomia.Pct(double.NaN));
        Assert.Equal(Formatar.Vazio, VistaEconomia.Pct(double.PositiveInfinity));
        Assert.Equal("sem ritmo", VistaEconomia.Tempo(null));
    }
}
