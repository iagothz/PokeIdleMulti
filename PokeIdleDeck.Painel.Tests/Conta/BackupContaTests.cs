using System.Text.Json.Nodes;
using Microsoft.Data.Sqlite;
using PokeIdleDeck.Painel.Configuracao;
using PokeIdleDeck.Painel.Conta;
using PokeIdleDeck.Painel.Dominio.Sessao;
using PokeIdleDeck.Painel.Persistencia;
using PokeIdleDeck.Painel.Registro;
using PokeIdleDeck.Painel.Tests.Dominio;

namespace PokeIdleDeck.Painel.Tests.Conta;

public sealed class BackupContaTests : IDisposable
{
    private const long Agora = 1_800_000_000_000;
    private readonly string _pasta = Path.Combine(Path.GetTempPath(), "painel-bkp-" + Guid.NewGuid().ToString("N"));
    private readonly LogMemoria _log = new();
    private readonly BancoConta _banco;
    private readonly RepositorioSessoes _repo;

    public BackupContaTests()
    {
        _banco = BancoConta.Abrir(Path.Combine(_pasta, "bancos"), "Ash.K");
        _repo = new RepositorioSessoes(_banco, _log);
    }

    public void Dispose()
    {
        _banco.Dispose();
        SqliteConnection.ClearAllPools();
        if (Directory.Exists(_pasta))
            Directory.Delete(_pasta, true);
    }

    private static Sessao Nova(string id, long msAtivo = 600_000)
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

    [Fact]
    public void Backup_grava_todas_as_sessoes_na_pasta_da_conta()
    {
        var app = Criar(Nova("a"), Nova("b"));
        var r = app.FazerBackup(new GravadorBackup(_pasta, "Downloads"), "1.2.3");
        Assert.True(r.Ok);
        var arquivo = Assert.Single(r.Arquivos);
        Assert.Equal(@"pokeidle-helper\Ash_K\pokeidle-helper-backup.json", arquivo);
        var json = JsonNode.Parse(File.ReadAllText(Path.Combine(_pasta, arquivo)))!;
        Assert.Equal(("pokeidle-helper-backup", "1.2.3", Agora), ((string)json["formato"]!, (string)json["versao"]!, (long)json["geradoEm"]!));
        Assert.Equal(["a", "b"], json["sessoes"]!.AsArray().Select(s => (string)s!["id"]!).Order());
        Assert.Equal($@"Backup gravado em Downloads\{arquivo}", app.Backup.Mensagem);
    }

    [Fact]
    public void Falha_ao_gravar_vira_mensagem_sem_excecao()
    {
        var app = Criar(Nova("a"));
        var bloqueio = Path.Combine(_pasta, "bloqueio");
        Directory.CreateDirectory(_pasta);
        File.WriteAllText(bloqueio, "x");
        var r = app.FazerBackup(new GravadorBackup(bloqueio), "1");
        Assert.False(r.Ok);
        Assert.StartsWith("Não foi possível gravar o backup: ", app.Backup.Mensagem);
        var linha = Assert.Single(_log.Linhas, e => e.Nivel == NivelLog.Error && e.Msg.Contains("backup", StringComparison.OrdinalIgnoreCase));
        Assert.Equal("IOException", linha.Ctx?["tipo"]);
        Assert.DoesNotContain("Ash", string.Join(" ", linha.Ctx!.Values));
    }

    [Fact]
    public void Sem_banco_nao_grava()
    {
        var app = new AplicacaoConta(_log, ConfigPainel.Padrao, () => Agora);
        Assert.False(app.FazerBackup(new GravadorBackup(_pasta), "1").Ok);
    }

    [Fact]
    public void Importar_backup_soma_os_arquivos_e_grava_so_as_boas()
    {
        var app = Criar(Nova("a", 100), Nova("b", 900));
        var bom = new JsonObject { ["sessoes"] = new JsonArray(JsonNode.Parse(JsonSessao.Serializar(Nova("a", 500))), JsonNode.Parse(JsonSessao.Serializar(Nova("b", 200))), new JsonObject { ["id"] = "" }) }.ToJsonString();
        var outro = new JsonArray(JsonNode.Parse(JsonSessao.Serializar(Nova("c")))).ToJsonString();
        var r = app.ImportarBackup([bom, outro, "{lixo", "{\"x\":1}"]);
        Assert.Equal(new ResumoImportacaoBackup(true, 1, 1, 1, 3), r);
        Assert.Equal("Importado: 1 novas · 1 atualizada · 1 já existiam · 3 inválidas ignoradas.", app.Backup.Mensagem);
        Assert.Equal([("a", 500L), ("b", 900L), ("c", 600_000L)], _repo.Listar().Select(s => (s.Id, s.MsAtivo)).OrderBy(t => t.Id));
        Assert.Equal(3, app.Historico(null, 50).Linhas.Count);
        Assert.False(app.ImportarBackup(["{\"x\":1}"]).FormatoValido);
        Assert.Equal("Arquivo não reconhecido como backup do helper.", app.Backup.Mensagem);
    }

    [Fact]
    public void Limpar_historico_apaga_do_banco_e_da_memoria()
    {
        var app = Criar(Nova("a"), Nova("b"));
        app.LimparHistorico();
        Assert.Empty(_repo.Listar());
        Assert.Empty(app.Historico(null, 50).Linhas);
    }

    [Fact]
    public void Backup_automatico_ligado_por_padrao_e_persistido()
    {
        var app = Criar();
        Assert.True(app.Backup.Automatico);
        app.DefinirBackupAutomatico(false);
        Assert.False(app.Backup.Automatico);
        Assert.False(Criar().Backup.Automatico);
    }

    [Fact]
    public void Mensagem_do_backup_mostra_a_pasta_de_verdade()
    {
        var app = Criar(Nova("a"));
        var arquivo = Assert.Single(app.FazerBackup(new GravadorBackup(_pasta), "1").Arquivos);
        Assert.Equal($@"Backup gravado em {_pasta}\{arquivo}", app.Backup.Mensagem);
    }

    [Fact]
    public void Rotulo_da_raiz_so_diz_downloads_quando_e_a_pasta_padrao()
    {
        Assert.Equal("Downloads", GravadorBackup.RotuloDa(@"C:\Users\a\Downloads\", @"C:\Users\a\downloads"));
        Assert.Equal(@"D:\Baixados", GravadorBackup.RotuloDa(@"D:\Baixados", @"C:\Users\a\Downloads"));
    }

    [Fact]
    public void Backup_automatico_espera_a_importacao_da_extensao()
    {
        var app = Criar(Nova("a"));
        Assert.False(app.BackupAutomaticoPronto);
        app.IniciarImportacao();
        Assert.True(app.ConcluirImportacao());
        Assert.True(app.BackupAutomaticoPronto);
        app.DefinirBackupAutomatico(false);
        Assert.False(app.BackupAutomaticoPronto);
    }
}
