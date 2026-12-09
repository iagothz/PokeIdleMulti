using Microsoft.Data.Sqlite;
using PokeIdleDeck.Painel.Dominio.Sessao;
using PokeIdleDeck.Painel.Persistencia;
using PokeIdleDeck.Painel.Registro;
using Modelo = PokeIdleDeck.Painel.Dominio.Sessao.Sessao;

namespace PokeIdleDeck.Painel.Tests.Persistencia;

public sealed class RepositorioSessoesTests : IDisposable
{
    private readonly string _pasta = Path.Combine(Path.GetTempPath(), "painel-rep-" + Guid.NewGuid().ToString("N"));
    private readonly LogMemoria _log = new();
    private readonly BancoConta _banco;
    private readonly RepositorioSessoes _repo;

    public RepositorioSessoesTests()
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

    private static Modelo Sessao(string slug, long inicio, int abates = 3)
    {
        var s = Modelo.NovaSessao(slug, slug.ToUpperInvariant(), inicio);
        s.Abates = abates;
        s.Bolas["1"] = 2;
        s.Aberta = false;
        return s;
    }

    [Fact]
    public void Salva_e_lista_a_mesma_sessao()
    {
        var s = Sessao("bellsprout", 10);
        _repo.Salvar(s);
        var lida = Assert.Single(_repo.Listar());
        Assert.Equal(JsonSessao.Serializar(s), JsonSessao.Serializar(lida));
    }

    [Fact]
    public void Salvar_de_novo_atualiza_sem_duplicar()
    {
        var s = Sessao("bellsprout", 10);
        _repo.Salvar(s);
        s.Abates = 9;
        _repo.Salvar(s);
        Assert.Equal(9, Assert.Single(_repo.Listar()).Abates);
    }

    [Fact]
    public void Lista_em_ordem_de_inicio()
    {
        _repo.Salvar(Sessao("c", 30));
        _repo.Salvar(Sessao("a", 10));
        _repo.Salvar(Sessao("b", 20));
        Assert.Equal(["a", "b", "c"], _repo.Listar().Select(s => s.HuntSlug));
    }

    [Fact]
    public void Linha_com_json_invalido_e_ignorada_com_aviso_e_as_outras_carregam()
    {
        _repo.Salvar(Sessao("a", 10));
        _banco.Executar("INSERT INTO sessoes (id, huntSlug, inicio, json) VALUES ($id, 'x', 5, '{quebrado');", ("$id", "ruim-1"));
        var lista = _repo.Listar();
        Assert.Equal("a", Assert.Single(lista).HuntSlug);
        var aviso = Assert.Single(_log.Linhas, l => l.Nivel == NivelLog.Warn);
        Assert.Equal("ruim-1", aviso.Ctx!["id"]);
    }

    [Fact]
    public void Sessao_da_versao_1_volta_normalizada()
    {
        _banco.Executar(
            "INSERT INTO sessoes (id, huntSlug, inicio, json) VALUES ('v1', 'bellsprout', 0, $json);",
            ("$json", """{"id":"v1","schemaVersion":1,"huntSlug":"bellsprout","huntNome":"Bellsprout","inicio":0,"fim":0,"msAtivo":0,"xpTreinador":0,"xpPokemon":0,"gold":0,"abates":0,"capturas":0,"shiniesVistos":0,"shinies":0,"bolas":{},"pocoes":{},"revives":{},"drops":{},"spawns":{},"aberta":false,"tokens":null,"fases":null}"""));
        var s = Assert.Single(_repo.Listar());
        Assert.Equal(Modelo.VersaoSessao, s.SchemaVersion);
        Assert.Empty(s.Tokens);
        Assert.Equal(Fases.Zeradas, s.Fases);
    }

    [Fact]
    public void Limpar_apaga_tudo()
    {
        _repo.Salvar(Sessao("a", 10));
        _repo.Salvar(Sessao("b", 20));
        _repo.Limpar();
        Assert.Empty(_repo.Listar());
    }
}
