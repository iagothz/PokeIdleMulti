using PokeIdleDeck.Painel.Persistencia;

namespace PokeIdleDeck.Painel.Tests.Persistencia;

public sealed class BancoContaTests : IDisposable
{
    private readonly string _pasta = Path.Combine(Path.GetTempPath(), "painel-db-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_pasta))
            Directory.Delete(_pasta, true);
    }

    [Fact]
    public void Cria_o_esquema_com_as_cinco_tabelas_e_indices()
    {
        using var banco = BancoConta.Abrir(_pasta, "Ash");
        Assert.Equal(1, banco.VersaoEsquema);
        var objetos = banco.ObjetosDoEsquema();
        foreach (var tabela in new[] { "sessoes", "logs", "meta", "anunciosMercado", "vendasMercado" })
            Assert.Contains(("table", tabela), objetos);
        foreach (var indice in new[] { "porHunt", "porInicio", "porSegmento", "porUltimaVez", "porSumiuEm", "porEm", "porEspecie" })
            Assert.Contains(("index", indice), objetos);
    }

    [Fact]
    public void Fechar_o_banco_libera_o_arquivo_na_hora()
    {
        var banco = BancoConta.Abrir(_pasta, "Ash");
        banco.GravarMeta("x", "1");
        banco.Dispose();
        File.Delete(Path.Combine(_pasta, NomeArquivoConta.De("Ash")));
        Assert.Empty(Directory.GetFiles(_pasta));
    }

    [Fact]
    public void Meta_grava_e_le_de_volta_e_sobrescreve()
    {
        using var banco = BancoConta.Abrir(_pasta, "Ash");
        Assert.Null(banco.LerMeta("x"));
        banco.GravarMeta("x", """{"a":1}""");
        Assert.Equal("""{"a":1}""", banco.LerMeta("x"));
        banco.GravarMeta("x", """{"a":2}""");
        Assert.Equal("""{"a":2}""", banco.LerMeta("x"));
    }

    [Fact]
    public void Nicks_diferentes_dao_arquivos_diferentes()
    {
        var nomes = new[] { "Ash", "ash ", "a/sh", "a~002fsh" }.Select(NomeArquivoConta.De).ToList();
        Assert.Equal(4, nomes.Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.All(nomes, n => Assert.EndsWith(".db", n));
    }

    [Theory]
    [InlineData("../x")]
    [InlineData("é")]
    [InlineData("a:b")]
    [InlineData("CON")]
    [InlineData("..")]
    public void Nick_com_barra_ponto_ponto_e_acento_fica_dentro_da_pasta(string nick)
    {
        var caminho = Path.GetFullPath(Path.Combine(_pasta, NomeArquivoConta.De(nick)));
        Assert.Equal(Path.GetFullPath(_pasta), Path.GetDirectoryName(caminho));
        Assert.DoesNotContain(NomeArquivoConta.De(nick).TrimEnd('.', 'b', 'd'), Path.GetInvalidFileNameChars());
        using var banco = BancoConta.Abrir(_pasta, nick);
        Assert.True(File.Exists(caminho));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Nick_vazio_e_recusado(string nick) => Assert.Throws<ArgumentException>(() => NomeArquivoConta.De(nick));

    [Fact]
    public void Reabrir_mantem_os_dados()
    {
        using (var banco = BancoConta.Abrir(_pasta, "Ash"))
            banco.GravarMeta("k", "1");
        using var reaberto = BancoConta.Abrir(_pasta, "Ash");
        Assert.Equal("1", reaberto.LerMeta("k"));
        Assert.Equal("Ash", reaberto.Nick);
    }

    [Fact]
    public void Transacao_confirma_tudo_ou_desfaz_tudo()
    {
        using var banco = BancoConta.Abrir(_pasta, "Ash");
        Assert.Equal(1, banco.EmTransacao(() =>
        {
            banco.GravarMeta("a", "1");
            return banco.Executar("INSERT INTO meta (chave, valor) VALUES ($c, $v);", ("$c", "b"), ("$v", "2"));
        }));
        Assert.Throws<InvalidOperationException>(() => banco.EmTransacao<int>(() =>
        {
            banco.GravarMeta("c", "3");
            throw new InvalidOperationException("falha");
        }));
        Assert.Equal("1", banco.LerMeta("a"));
        Assert.Equal("2", banco.LerMeta("b"));
        Assert.Null(banco.LerMeta("c"));
    }

    [Fact]
    public void Versao_e_objetos_do_esquema_funcionam_dentro_de_uma_transacao()
    {
        using var banco = BancoConta.Abrir(_pasta, "Ash");
        var (versao, objetos) = banco.EmTransacao(() => (banco.VersaoEsquema, banco.ObjetosDoEsquema()));
        Assert.Equal(1, versao);
        Assert.Contains(("table", "meta"), objetos);
    }
}
