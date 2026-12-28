using System.Text.Json.Nodes;
using Microsoft.Data.Sqlite;
using PokeIdleDeck.Painel.Analise;
using PokeIdleDeck.Painel.Apresentacao;
using PokeIdleDeck.Painel.Automacao;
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
    public void Limite_de_drops_e_pedido_ao_jogo_e_aparece_na_aba()
    {
        var agora = Agora;
        var enviados = new List<string>();
        var app = new AplicacaoConta(_log, ConfigPainel.Padrao with { SessaoMinimaMs = 0 }, () => agora);
        var (especies, itens) = CatalogoTests.Catalogos();
        app.DefinirCatalogos(especies, itens);
        app.UsarRepositorio(_repo);
        app.DefinirPostador((_, c) =>
        {
            enviados.Add(c.T);
            return SituacaoComando.Enviado;
        });
        app.Receber(Welcome(), agora);
        Assert.Contains(VistaEconomia.TextoEsperandoLimites, Tudo(VistaEconomia.Montar(app.Economia())));
        app.Economia();
        Assert.Single(enviados, "wiki.economia");
        app.Receber(JsonNode.Parse("""{"t":"tetosDoDia","faltaMs":14400000,"tetos":[{"itemId":70017,"hoje":1000,"teto":1000},{"itemId":70000,"hoje":50000,"teto":200000}]}"""), agora);
        var t = Tudo(VistaEconomia.Montar(app.Economia()));
        Assert.Contains("Fragmento de ovo shiny acabou por hoje (1.000)", t);
        Assert.Contains("Boss Token 50.000 de 200\u00A0mil · 25%", t);
        Assert.Contains("zera em 4h 00min", t);
        agora += 4 * Hora + 1;
        Assert.Contains(VistaEconomia.TextoEsperandoLimites, Tudo(VistaEconomia.Montar(app.Economia())));
        Assert.Equal(2, enviados.Count(x => x == "wiki.economia"));
    }

    [Fact]
    public void Sem_conexao_nao_pede_o_limite()
    {
        var enviados = 0;
        var app = Criar();
        app.DefinirPostador((_, _) =>
        {
            enviados++;
            return SituacaoComando.Enviado;
        });
        app.DefinirConexao(() => false);
        app.Receber(Welcome(), Agora);
        app.Economia();
        Assert.Equal(0, enviados);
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
    public void As_pedras_avisam_o_bonus_de_loot_que_ja_entra_na_conta()
    {
        var app = Criar();
        app.Receber(Welcome(), 0);
        Assert.DoesNotContain("bônus de loot", Tudo(VistaEconomia.Montar(app.Economia())));
        app.Receber(Welcome(e => e["guildBonusPct"] = 10), 0);
        Assert.Equal(10, app.Economia()!.BonusLootPct);
        Assert.Contains("Já conta o seu bônus de loot de +10%.", Tudo(VistaEconomia.Montar(app.Economia())));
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
