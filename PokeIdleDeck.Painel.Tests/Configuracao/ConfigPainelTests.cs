using PokeIdleDeck.Painel.Configuracao;
using PokeIdleDeck.Painel.Registro;
using static PokeIdleDeck.Painel.Tests.Fixture;

namespace PokeIdleDeck.Painel.Tests.Configuracao;

public class ConfigPainelTests
{
    [Fact]
    public void Usa_o_padrao_e_aplica_overrides_validos()
    {
        Assert.Same(ConfigPainel.Padrao, ConfigPainel.Mesclar(null).Config);
        var c = ConfigPainel.Mesclar(J("""{"logLevel":"DEBUG","pausaMaximaMs":30000}""")).Config;
        Assert.Equal((NivelLog.Debug, 30_000L), (c.NivelLog, c.PausaMaximaMs));
    }

    [Fact]
    public void Rejeita_overrides_invalidos_e_nao_deixa_mudar_origem_nem_logs()
    {
        var r = ConfigPainel.Mesclar(J("""{"logLevel":"VERBOSO"}"""));
        Assert.Same(ConfigPainel.Padrao, r.Config);
        Assert.Contains("logLevel", r.Avisos[0]);
        Assert.Single(ConfigPainel.Mesclar(J("[1]")).Avisos);
        Assert.Equal(new Uri("https://pokeidle.io"), ConfigPainel.Mesclar(J("""{"jogo":{"origem":"https://malicioso.example"}}""")).Config.Jogo.Origem);
        Assert.Equal(5_242_880, ConfigPainel.Mesclar(J("""{"logs":{"maxBytesPorSegmento":1}}""")).Config.Logs.MaxBytesPorSegmento);
    }

    [Fact]
    public void Arquivo_ausente_usa_o_padrao_e_arquivo_quebrado_avisa()
    {
        var pasta = Path.Combine(Path.GetTempPath(), "painel-cfg-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(pasta);
        try
        {
            var ausente = ConfigPainel.Carregar(Path.Combine(pasta, "painel.json"));
            Assert.Same(ConfigPainel.Padrao, ausente.Config);
            Assert.Empty(ausente.Avisos);
            var quebrado = Path.Combine(pasta, "quebrado.json");
            File.WriteAllText(quebrado, "{");
            var r = ConfigPainel.Carregar(quebrado);
            Assert.Same(ConfigPainel.Padrao, r.Config);
            Assert.Single(r.Avisos);
        }
        finally
        {
            Directory.Delete(pasta, true);
        }
    }

    [Fact]
    public void O_exemplo_versionado_e_valido_e_igual_ao_padrao()
    {
        var exemplo = Path.Combine(AppContext.BaseDirectory, "painel.example.json");
        var r = ConfigPainel.Carregar(exemplo);
        Assert.Empty(r.Avisos);
        Assert.Equal(ConfigPainel.Padrao.NivelLog, r.Config.NivelLog);
        Assert.Equal(ConfigPainel.Padrao.SessaoMinimaMs, r.Config.SessaoMinimaMs);
    }
}
