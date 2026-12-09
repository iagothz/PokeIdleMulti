using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Data.Sqlite;
using PokeIdleDeck.Painel.Configuracao;
using PokeIdleDeck.Painel.Conta;
using PokeIdleDeck.Painel.Dominio;
using PokeIdleDeck.Painel.Dominio.Sessao;
using PokeIdleDeck.Painel.Importacao;
using PokeIdleDeck.Painel.Persistencia;
using PokeIdleDeck.Painel.Tests.Dominio;

namespace PokeIdleDeck.Painel.Tests.Conta;

public sealed class ImportacaoExtensaoContaTests : IDisposable
{
    private const long Agora = 1_800_000_000_000;
    private readonly string _pasta = Path.Combine(Path.GetTempPath(), "painel-imp-" + Guid.NewGuid().ToString("N"));
    private readonly LogMemoria _log = new();
    private readonly BancoConta _banco;
    private readonly RepositorioSessoes _repo;

    public ImportacaoExtensaoContaTests()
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

    private static Sessao Nova(string id, long msAtivo)
    {
        var s = Sessao.NovaSessao("bellsprout", "Bellsprout", 1_000);
        s.Id = id;
        s.MsAtivo = msAtivo;
        s.Aberta = false;
        return s;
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

    private static JsonObject Registro(JsonNode chave, JsonNode valor) => new() { ["chave"] = chave, ["valor"] = valor };

    private static JsonArray Sessoes(params Sessao[] s) =>
        new(s.Select(x => (JsonNode)Registro(x.Id, JsonNode.Parse(JsonSessao.Serializar(x))!)).ToArray());

    private static JsonObject Anuncio(string id) => new()
    {
        ["especieId"] = 212,
        ["nome"] = "Scizor",
        ["forma"] = "",
        ["nivel"] = 411,
        ["nota"] = 3.7,
        ["ivTotal"] = 120,
        ["qualidade"] = 1.8,
        ["shiny"] = false,
        ["p5"] = false,
        ["refino"] = 2,
        ["lendario"] = false,
        ["mitico"] = false,
        ["id"] = id,
        ["preco"] = 37_000_000,
        ["moeda"] = "ouro",
        ["qtd"] = 1,
        ["retidoAte"] = null,
        ["expiraEm"] = null,
        ["meu"] = false,
        ["vistoEm"] = 5,
        ["primeiraVez"] = 5,
        ["ultimaVez"] = Agora - 1000,
        ["faltas"] = 0,
        ["primeiraFaltaEm"] = null,
        ["sumiuEm"] = null,
    };

    private static JsonObject Venda(string chave) => new()
    {
        ["especieId"] = 212,
        ["nome"] = "Scizor",
        ["forma"] = "",
        ["nivel"] = 411,
        ["nota"] = 3.7,
        ["ivTotal"] = 120,
        ["qualidade"] = 1.8,
        ["shiny"] = false,
        ["p5"] = false,
        ["refino"] = 2,
        ["lendario"] = false,
        ["mitico"] = false,
        ["chave"] = chave,
        ["pokemonId"] = "9",
        ["preco"] = 40_000_000,
        ["moeda"] = "ouro",
        ["em"] = Agora - 5000,
    };

    private void ImportarTudo(AplicacaoConta app)
    {
        app.IniciarImportacao();
        app.ImportarLote("sessoes", Sessoes(Nova("a", 500), Nova("b", 200), Nova("c", 700)));
        app.ImportarLote("logs", new JsonArray(Registro(1, new JsonObject { ["id"] = 1, ["segmento"] = 3, ["nivel"] = "info", ["msg"] = "x" })));
        app.ImportarLote("meta", new JsonArray(Registro("pokeidleHelper.mercado", new JsonObject { ["margemMinimaPct"] = 99 }), Registro("ultimoCatalogo", 42)));
        app.ImportarLote("anunciosMercado", new JsonArray(Registro("A1", Anuncio("A1"))));
        app.ImportarLote("vendasMercado", new JsonArray(Registro("V1", Venda("V1"))));
    }

    [Fact]
    public void Importa_e_mescla_sem_sobrescrever_o_nativo_e_marca_a_conta()
    {
        _banco.GravarMeta("pokeidleHelper.mercado", "{\"margemMinimaPct\":20}");
        var app = Criar(Nova("a", 100), Nova("b", 900));
        Assert.False(app.Importacao.Feita);
        ImportarTudo(app);
        Assert.True(app.ConcluirImportacao());
        Assert.Equal([("a", 500L), ("b", 900L), ("c", 700L)], _repo.Listar().Select(s => (s.Id, s.MsAtivo)).OrderBy(t => t.Id));
        Assert.Equal(3, app.Historico(null, 50).Linhas.Count);
        Assert.Equal("{\"margemMinimaPct\":20}", _banco.LerMeta("pokeidleHelper.mercado"));
        Assert.Equal("42", _banco.LerMeta("ultimoCatalogo"));
        Assert.Equal(1, app.Mercado!.Totais.AnunciosAtivos);
        Assert.Equal(1, app.Mercado.Totais.Vendas);
        var estado = app.Importacao;
        Assert.True(estado.Feita);
        Assert.Equal(new Dictionary<string, int> { ["sessoes"] = 3, ["logs"] = 1, ["meta"] = 2, ["anunciosMercado"] = 1, ["vendasMercado"] = 1 }, estado.Contagens);
        Assert.True(Criar().Importacao.Feita);
    }

    [Fact]
    public void Registro_invalido_e_contado_e_nao_bloqueia()
    {
        var app = Criar();
        app.IniciarImportacao();
        app.ImportarLote("sessoes", new JsonArray(Registro("x", new JsonObject { ["id"] = "" }), Registro("ok", JsonNode.Parse(JsonSessao.Serializar(Nova("ok", 1)))!)));
        app.ImportarLote("anunciosMercado", new JsonArray(Registro("q", "lixo")));
        Assert.True(app.ConcluirImportacao());
        Assert.Equal(2, app.Importacao.Invalidos);
        Assert.Contains("2 registros ilegíveis ignorados", app.Importacao.Mensagem);
    }

    [Fact]
    public void Chave_que_nao_chegou_ao_banco_nao_marca_a_conta()
    {
        var app = Criar();
        app.IniciarImportacao();
        app.ImportarLote("vendasMercado", new JsonArray(Registro("V1", Venda("V1"))));
        _banco.Executar("DELETE FROM vendasMercado;");
        Assert.False(app.ConcluirImportacao());
        Assert.False(app.Importacao.Feita);
        Assert.Null(_banco.LerMeta(AplicacaoConta.ChaveImportacao));
    }

    [Fact]
    public void Sem_dados_da_extensao_marca_com_zero()
    {
        var app = Criar();
        app.IniciarImportacao();
        Assert.True(app.ConcluirImportacao());
        Assert.True(app.Importacao.Feita);
        Assert.All(app.Importacao.Contagens!.Values, v => Assert.Equal(0, v));
    }

    [Fact]
    public void Scripts_nunca_criam_o_banco_da_extensao()
    {
        Assert.Contains("indexedDB.databases", ImportacaoExtensao.ScriptExiste);
        var s = ImportacaoExtensao.ScriptPagina("logs", JsonValue.Create(41), 500);
        Assert.Contains("onupgradeneeded", s);
        Assert.Contains("abort()", s);
        Assert.Contains("\"logs\"", s);
        Assert.Contains("lowerBound(41, true)", s);
        Assert.Contains("lowerBound(\"a\\u0027b\", true)", ImportacaoExtensao.ScriptPagina("meta", JsonValue.Create("a'b"), 10));
        Assert.Contains("const faixa = null", ImportacaoExtensao.ScriptPagina("meta", null, 10));
        Assert.Throws<ArgumentException>(() => ImportacaoExtensao.ScriptPagina("outra", null, 10));
        Assert.Equal(["sessoes", "logs", "meta", "anunciosMercado", "vendasMercado"], ImportacaoExtensao.Lojas);
    }
}
