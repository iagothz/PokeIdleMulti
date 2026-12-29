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
    public void Preferencia_antiga_com_compra_automatica_nao_compra_nada_e_perde_as_chaves()
    {
        const string Antiga = """{"margemMinimaPct":25,"compraAutomatica":true,"margemCompraPct":30,"precoMaxCompra":9000000,"gastoMaxDia":9000000,"reservaGold":0}""";
        _banco.GravarMeta(PreferenciasMercado.Chave, Antiga);
        var app = Criar();
        Assert.Equal(25, app.Mercado!.Prefs.MargemMinimaPct);
        for (var i = 0; i < 120; i++)
        {
            _agora += 1_000;
            app.TiqueAutomacao();
            app.TiqueMercado();
        }
        Assert.DoesNotContain(_enviados, c => c.T is "market.comprar" or "market.anuncio");
        app.SalvarPreferenciasMercado(app.Mercado.Prefs with { MargemMinimaPct = 26 });
        Assert.DoesNotContain("ompra", _banco.LerMeta(PreferenciasMercado.Chave));
    }
}
