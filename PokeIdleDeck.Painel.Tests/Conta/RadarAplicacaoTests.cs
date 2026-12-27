using System.Text.Json.Nodes;
using Microsoft.Data.Sqlite;
using PokeIdleDeck.Painel.Automacao;
using PokeIdleDeck.Painel.Configuracao;
using PokeIdleDeck.Painel.Conta;
using PokeIdleDeck.Painel.Dominio;
using PokeIdleDeck.Painel.Mercado;
using PokeIdleDeck.Painel.Persistencia;
using PokeIdleDeck.Painel.Protocolo;
using PokeIdleDeck.Painel.Registro;
using PokeIdleDeck.Painel.Tests.Dominio;

namespace PokeIdleDeck.Painel.Tests.Conta;

public sealed class RadarAplicacaoTests : IDisposable
{
    private const long Hora = 3_600_000;
    private readonly string _pasta = Path.Combine(Path.GetTempPath(), "painel-radar-" + Guid.NewGuid().ToString("N"));
    private readonly LogMemoria _log = new();
    private readonly BancoConta _banco;
    private readonly List<Comando> _enviados = [];
    private long _agora = DateTimeOffset.Parse("2026-12-11T15:00:00Z").ToUnixTimeMilliseconds();

    public RadarAplicacaoTests() => _banco = BancoConta.Abrir(_pasta, "Ash");

    public void Dispose()
    {
        _banco.Dispose();
        SqliteConnection.ClearAllPools();
        if (Directory.Exists(_pasta))
            Directory.Delete(_pasta, true);
    }

    private AplicacaoConta Criar()
    {
        var app = new AplicacaoConta(_log, ConfigPainel.Padrao with { SessaoMinimaMs = 0 }, () => _agora);
        app.UsarRepositorio(new RepositorioSessoes(_banco, _log));
        app.DefinirPostador((_, c) =>
        {
            _enviados.Add(c);
            return SituacaoComando.Enviado;
        });
        var w = Fixture.Json("welcome.json").AsObject();
        var estado = w["estado"]!.AsObject();
        estado["servidorAgora"] = _agora;
        estado["gold"] = 5_000_000;
        estado["automation"] = new JsonObject { ["autoLockShiny"] = true };
        estado["items"] = new JsonObject { ["70000"] = 5 };
        app.Receber(w, _agora);
        return app;
    }

    private string Nick(AplicacaoConta app) => app.Estado.Jogador()!.Nick!;

    [Fact]
    public void Auto_venda_so_muda_na_conta_exibida_e_acompanha_o_evento_do_jogo()
    {
        var app = Criar();
        Assert.False(app.Modelo().Automacao!.AutoVenda);
        Assert.False(app.DefinirAutoVenda(true, "outra"));
        Assert.DoesNotContain(_enviados, c => c.T == "shop.autoVendaDepot");
        Assert.True(app.DefinirAutoVenda(true, Nick(app)));
        Assert.Contains(_enviados, c => c.ParaJson() == """{"t":"shop.autoVendaDepot","ativo":true}""");
        app.Receber(JsonNode.Parse("""{"t":"batalha","ev":[{"k":"autoVendaDepot","ativo":true}]}"""), _agora);
        Assert.True(app.Modelo().Automacao!.AutoVenda);
        app.Receber(JsonNode.Parse("""{"t":"estado","estado":{"gold":1}}"""), _agora);
        Assert.True(app.Modelo().Automacao!.AutoVenda);
    }

    [Fact]
    public void Compra_de_anuncio_desconhecido_explica_e_nao_envia_nada()
    {
        var app = Criar();
        Assert.False(app.ComprarAnuncio("7", 10, Nick(app)));
        Assert.DoesNotContain(_enviados, c => c.T.StartsWith("market."));
        Assert.NotNull(app.Mercado!.Compra!.Mensagem);
    }

    [Fact]
    public void Margem_de_compra_acima_do_teto_fica_no_teto() =>
        Assert.Equal(1000, PokeIdleDeck.Painel.Apresentacao.VistaMercado.AplicarCampo(PreferenciasMercado.Padrao, PokeIdleDeck.Painel.Apresentacao.CampoMercado.MargemCompra, "1500").MargemCompraPct);

    [Fact]
    public void Compra_sozinha_exige_modo_ligado_conexao_e_sem_pausa()
    {
        var app = Criar();
        Assert.False(app.Automacao.PodeComprarSozinho());
        app.SalvarPreferenciasAutomacao(PreferenciasAutomacao.Padrao with { Modo = ModoAutomacao.Automatico, AutomaticoConfirmado = true });
        Assert.True(app.Automacao.PodeComprarSozinho());
        app.PausarAutomacao(_agora + Hora);
        Assert.False(app.Automacao.PodeComprarSozinho());
        app.RetomarAutomacao();
        app.DefinirConexao(() => false);
        Assert.False(app.Automacao.PodeComprarSozinho());
    }

    [Fact]
    public void Preferencias_novas_nascem_desligadas_e_sao_regravadas()
    {
        Assert.False(PreferenciasMercado.Padrao.CompraAutomatica);
        var app = Criar();
        app.SalvarPreferenciasMercado(PreferenciasMercado.Padrao with { CompraAutomatica = true, PrecoMaxCompra = 10, GastoMaxDia = 20, ReservaGold = 0, MargemCompraPct = 40 });
        var lida = Criar().Mercado!.Prefs;
        Assert.Equal((true, 10L, 20L, 0L, 40d), (lida.CompraAutomatica, lida.PrecoMaxCompra, lida.GastoMaxDia, lida.ReservaGold, lida.MargemCompraPct));
    }
}
