using PokeIdleDeck.Painel.Persistencia;

namespace PokeIdleDeck.Painel.Tests.Persistencia;

public sealed class GravadorBackupTests : IDisposable
{
    private readonly string _raiz = Path.Combine(Path.GetTempPath(), "painel-backup-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_raiz))
            Directory.Delete(_raiz, true);
    }

    [Fact]
    public void Grava_as_partes_na_pasta_da_conta_e_sobrescreve()
    {
        var g = new GravadorBackup(_raiz);
        g.Gravar("Ash", ["{\"a\":1}", "{\"b\":2}"]);
        var arquivos = g.Gravar("Ash", ["{\"a\":3}", "{\"b\":4}"]);
        Assert.Equal([@"pokeidle-helper\Ash\pokeidle-helper-backup.json", @"pokeidle-helper\Ash\pokeidle-helper-backup-parte-2.json"], arquivos);
        Assert.Equal("{\"a\":3}", File.ReadAllText(Path.Combine(_raiz, arquivos[0])));
        Assert.Equal("{\"b\":4}", File.ReadAllText(Path.Combine(_raiz, arquivos[1])));
        Assert.Empty(Directory.GetFiles(Path.Combine(_raiz, "pokeidle-helper", "Ash"), "*.tmp"));
    }

    [Fact]
    public void Raiz_impossivel_lanca_IOException_ou_acesso_negado()
    {
        File.WriteAllText(_raiz + ".arquivo", "x");
        try
        {
            var g = new GravadorBackup(_raiz + ".arquivo");
            Assert.ThrowsAny<IOException>(() => g.Gravar("Ash", ["{}"]));
        }
        finally
        {
            File.Delete(_raiz + ".arquivo");
        }
    }
}
