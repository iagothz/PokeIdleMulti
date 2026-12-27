using PokeIdleDeck.Painel.Registro;

namespace PokeIdleDeck.Painel.Tests.Registro;

public sealed class LogTests : IDisposable
{
    private readonly string _pasta = Path.Combine(Path.GetTempPath(), "painel-log-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_pasta))
            Directory.Delete(_pasta, true);
    }

    private string[] Linhas() => File.ReadAllLines(Path.Combine(_pasta, "painel.log"));

    [Fact]
    public void Filtra_por_nivel_e_propaga_modulo()
    {
        using var raiz = new LogArquivoRotativo(_pasta, NivelLog.Info);
        var log = raiz.ComModulo("app").ComModulo("sessao");
        log.Debug("oculto");
        log.Info("a");
        log.Warn("b", new Dictionary<string, object?> { ["n"] = 1 });
        log.Error("c");
        var linhas = Linhas();
        Assert.Equal(3, linhas.Length);
        Assert.DoesNotContain(linhas, l => l.Contains("oculto"));
        Assert.Contains("\"nivel\":\"WARN\"", linhas[1]);
        Assert.Contains("\"modulo\":\"app.sessao\"", linhas[1]);
        Assert.Contains("\"msg\":\"b\"", linhas[1]);
        Assert.Contains("\"ctx\":{\"n\":1}", linhas[1]);
    }

    [Fact]
    public void Erro_vai_com_a_pilha()
    {
        using var raiz = new LogArquivoRotativo(_pasta, NivelLog.Info);
        Exception capturada;
        try { throw new InvalidOperationException("falhou"); } catch (Exception e) { capturada = e; }
        raiz.ComModulo("m").Error("deu ruim", erro: capturada);
        var linha = Linhas().Single();
        Assert.Contains("falhou", linha);
        Assert.Contains("Erro_vai_com_a_pilha", linha);
    }

    [Fact]
    public void Rotaciona_ao_passar_do_limite_e_mantem_no_maximo_os_segmentos()
    {
        using (var log = new LogArquivoRotativo(_pasta, NivelLog.Debug, maxBytesPorSegmento: 200, maxSegmentos: 3))
            for (var i = 0; i < 50; i++)
                log.ComModulo("m").Info("linha " + i);
        var arquivos = Directory.GetFiles(_pasta).Select(Path.GetFileName).OrderBy(n => n).ToArray();
        Assert.Equal(new[] { "painel.1.log", "painel.2.log", "painel.log" }, arquivos);
        Assert.Contains("linha 49", File.ReadAllText(Path.Combine(_pasta, "painel.log")));
    }

    [Fact]
    public void Contexto_com_chave_sensivel_sai_sem_o_valor()
    {
        using var log = new LogArquivoRotativo(_pasta, NivelLog.Info);
        log.ComModulo("m").Info("x", new Dictionary<string, object?> { ["token"] = "abc", ["nick"] = "x" });
        var linha = Linhas().Single();
        Assert.DoesNotContain("abc", linha);
        Assert.Contains("\"nick\":\"x\"", linha);
    }

    [Fact]
    public void Falha_de_escrita_nao_lanca()
    {
        var arquivoNoLugarDaPasta = Path.Combine(Path.GetTempPath(), "painel-log-arq-" + Guid.NewGuid().ToString("N"));
        File.WriteAllText(arquivoNoLugarDaPasta, "x");
        try
        {
            using var log = new LogArquivoRotativo(arquivoNoLugarDaPasta, NivelLog.Info);
            log.ComModulo("m").Info("nada");
        }
        finally
        {
            File.Delete(arquivoNoLugarDaPasta);
        }
    }
}
