using System.Text.Json.Nodes;
using Microsoft.Data.Sqlite;
using PokeIdleDeck.Painel.Analise;
using PokeIdleDeck.Painel.Apresentacao;
using PokeIdleDeck.Painel.Automacao;
using PokeIdleDeck.Painel.Configuracao;
using PokeIdleDeck.Painel.Dominio;
using PokeIdleDeck.Painel.Mercado;
using PokeIdleDeck.Painel.Protocolo;
using PokeIdleDeck.Painel.Conta;
using PokeIdleDeck.Painel.Dominio.Sessao;
using PokeIdleDeck.Painel.Persistencia;
using PokeIdleDeck.Painel.Tests.Dominio;

namespace PokeIdleDeck.Painel.Tests.Conta;

public sealed class MercadoAplicacaoTests : IDisposable
{
    private const long Hora = 3_600_000;
    private const long Agora = 1_800_000_000_000;
    private readonly string _pasta = Path.Combine(Path.GetTempPath(), "painel-merc-" + Guid.NewGuid().ToString("N"));
    private readonly LogMemoria _log = new();
    private readonly BancoConta _banco;
    private readonly RepositorioSessoes _repo;

    public MercadoAplicacaoTests()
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

    private readonly List<Comando> _enviados = new();

    private AplicacaoConta ComPostador()
    {
        var app = Criar();
        app.DefinirPostador((_, c) =>
        {
            _enviados.Add(c);
            return SituacaoComando.Enviado;
        });
        return app;
    }

    [Fact]
    public void Sem_banco_o_mercado_fica_indisponivel()
    {
        var app = new AplicacaoConta(_log, ConfigPainel.Padrao, () => Agora);
        Assert.Null(app.Mercado);
        Assert.False(app.VarrerMercado(null));
    }

    [Fact]
    public void Varrer_manda_market_listar_e_a_resposta_e_gravada_no_banco_da_conta()
    {
        var app = ComPostador();
        app.Receber(Welcome(), Agora);
        Assert.True(app.VarrerMercado("Iagoths"));
        app.TiqueMercado();
        Assert.Contains(_enviados, c => c.T is "market.listar" or "market.historicoGlobal");
        app.Receber(Fixture.Json("mercado-vitrine.json"), Agora);
        app.PararMercado("Iagoths");
        app.TiqueMercado();
        var m = app.Mercado!;
        Assert.Equal(FaseVarredura.Parada, m.Progresso.Fase);
        Assert.NotEmpty(new RepositorioMercado(_banco, _log).AnunciosAtivos());
    }

    [Fact]
    public void Preferencias_do_mercado_ficam_no_meta_da_conta()
    {
        var app = Criar();
        app.SalvarPreferenciasMercado(PreferenciasMercado.Padrao with { MargemMinimaPct = 25, DiasAnuncio = 45 });
        Assert.Equal(25, app.Mercado!.Prefs.MargemMinimaPct);
        Assert.Equal(PreferenciasMercado.DiasAnuncioMax, app.Mercado.Prefs.DiasAnuncio);
        var outra = Criar();
        Assert.Equal(25, outra.Mercado!.Prefs.MargemMinimaPct);
    }

    [Fact]
    public void Recusa_do_comando_chega_a_varredura()
    {
        var app = ComPostador();
        app.Receber(Welcome(), Agora);
        app.VarrerMercado("Iagoths");
        app.TiqueMercado();
        app.AoResultadoComandoMercado(_enviados[^1].T, false, MotivoRecusa.SemConexao);
        Assert.True(app.Mercado!.Progresso.Pausada || app.Mercado.Progresso.Fase != FaseVarredura.Parada);
    }

    [Fact]
    public void Alterar_preferencias_de_outra_conta_e_descartado()
    {
        var app = Criar();
        app.Receber(Welcome(), Agora);
        Assert.False(app.AlterarPreferenciasMercado(p => p with { MargemMinimaPct = 40 }, "OutroNick"));
        Assert.Equal(PreferenciasMercado.Padrao.MargemMinimaPct, app.Mercado!.Prefs.MargemMinimaPct);
        Assert.True(app.AlterarPreferenciasMercado(p => p with { MargemMinimaPct = 40 }, app.Estado.Jogador()!.Nick));
        Assert.Equal(40, app.Mercado.Prefs.MargemMinimaPct);
    }

    [Fact]
    public void Varredura_pausa_quando_a_pagina_recarrega_e_ainda_nao_falou()
    {
        var app = ComPostador();
        app.Receber(Welcome(), Agora);
        Assert.True(app.VarrerMercado("Iagoths"));
        app.ReiniciarPagina();
        app.TiqueMercado();
        Assert.True(app.Mercado!.Progresso.Pausada);
    }

    [Fact]
    public void Varrer_e_parar_de_outra_conta_sao_descartados()
    {
        var app = ComPostador();
        app.Receber(Welcome(), Agora);
        Assert.False(app.VarrerMercado("OutroNick"));
        Assert.Equal(FaseVarredura.Parada, app.Mercado!.Progresso.Fase);
        Assert.True(app.VarrerMercado("iagoths"));
        Assert.False(app.PararMercado("OutroNick"));
        app.TiqueMercado();
        Assert.NotEqual(FaseVarredura.Parada, app.Mercado.Progresso.Fase);
    }

    [Fact]
    public void Falha_ao_gravar_as_preferencias_do_mercado_aparece_na_aba()
    {
        var app = Criar();
        app.Receber(Welcome(), Agora);
        _banco.Dispose();
        app.SalvarPreferenciasMercado(PreferenciasMercado.Padrao with { MargemMinimaPct = 25 });
        Assert.Equal(AplicacaoConta.AvisoPrefsMercado, app.Mercado!.Aviso);
    }
}
