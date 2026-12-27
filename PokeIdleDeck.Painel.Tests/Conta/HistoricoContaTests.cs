using System.Text.Json.Nodes;
using Microsoft.Data.Sqlite;
using PokeIdleDeck.Painel.Analise;
using PokeIdleDeck.Painel.Apresentacao;
using PokeIdleDeck.Painel.Configuracao;
using PokeIdleDeck.Painel.Conta;
using PokeIdleDeck.Painel.Dominio.Sessao;
using PokeIdleDeck.Painel.Persistencia;
using PokeIdleDeck.Painel.Tests.Dominio;

namespace PokeIdleDeck.Painel.Tests.Conta;

public sealed class HistoricoContaTests : IDisposable
{
    private const long Hora = 3_600_000;
    private const long Agora = 1_800_000_000_000;
    private readonly string _pasta = Path.Combine(Path.GetTempPath(), "painel-hist-" + Guid.NewGuid().ToString("N"));
    private readonly LogMemoria _log = new();
    private readonly BancoConta _banco;
    private readonly RepositorioSessoes _repo;

    public HistoricoContaTests()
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

    private static Sessao Salva(string slug, long inicio, Action<Sessao>? extra = null)
    {
        var s = Sessao.NovaSessao(slug, slug.ToUpperInvariant(), inicio);
        s.Fim = inicio + 2 * Hora;
        s.MsAtivo = Hora;
        s.XpPokemon = 1000;
        s.Gold = 500;
        s.Abates = 100;
        s.Aberta = false;
        extra?.Invoke(s);
        return s;
    }

    [Fact]
    public void Historico_sem_sessoes_mostra_vazio()
    {
        var app = Criar();
        var v = VistaHistorico.Montar(app.Historico(null, VistaHistorico.Pagina), null, TimeZoneInfo.Utc);
        Assert.Equal(VistaHistorico.TextoSemSessoes, v.Vazio);
    }

    [Fact]
    public void Mostra_as_sessoes_em_paginas_de_50()
    {
        var app = Criar(Enumerable.Range(0, 55).Select(i => Salva("a", Agora - (i + 1) * Hora)).ToArray());
        var v = VistaHistorico.Montar(app.Historico(null, VistaHistorico.Pagina), null, TimeZoneInfo.Utc);
        Assert.Equal(50, v.Linhas.Count);
        Assert.Equal("Mostrar mais (5 restantes)", v.MostrarMais);
        var tudo = VistaHistorico.Montar(app.Historico(null, 2 * VistaHistorico.Pagina), null, TimeZoneInfo.Utc);
        Assert.Equal(55, tudo.Linhas.Count);
        Assert.Null(tudo.MostrarMais);
        Assert.Equal("55 sessões", tudo.Resumo![0].Rotulo);
    }

    [Fact]
    public void Filtra_por_hunt_e_lista_as_hunts_do_filtro()
    {
        var app = Criar(Salva("a", Agora - 3 * Hora), Salva("b", Agora - 2 * Hora, s => s.Desmaios = 2), Salva("a", Agora - Hora));
        var todas = VistaHistorico.Montar(app.Historico(null, 50), null, TimeZoneInfo.Utc);
        Assert.Equal([new OpcaoVista("", "Todas as hunts"), new OpcaoVista("a", "A"), new OpcaoVista("b", "B")], todas.Hunts);
        Assert.Contains("2 desmaios", todas.Linhas[1].Sub);
        var soA = VistaHistorico.Montar(app.Historico("a", 50), null, TimeZoneInfo.Utc);
        Assert.Equal(2, soA.Linhas.Count);
        Assert.All(soA.Linhas, l => Assert.Equal("A", l.Hunt));
        Assert.Equal("2 sessões", soA.Resumo![0].Rotulo);
    }

    [Fact]
    public void Detalhe_da_sessao_aberta()
    {
        var app = Criar(Salva("geodude", Agora - 3 * Hora, s =>
        {
            s.Capturas = 4;
            s.Pokemon = new PokemonDaSessao("9", 1, 200, 203);
            s.Spawns = new() { ["1"] = 290 };
        }));
        var h = app.Historico(null, 50);
        var d = app.DetalheSessao(h.Linhas[0].Id);
        Assert.NotNull(d);
        var v = VistaHistorico.Montar(h, d, TimeZoneInfo.Utc);
        var det = v.Detalhe!;
        Assert.Equal(h.Linhas[0].Id, det.Id);
        Assert.Contains(det.Pares, p => p.Rotulo == "Capturas" && p.Valor == "4");
        Assert.Contains("nv 200 → 203", det.Ativo);
        Assert.Contains(det.Listas, l => l.Titulo == "Apareceram" && l.Itens.Single().StartsWith("290× ", StringComparison.Ordinal));
        Assert.Matches(@"^\d\d/\d\d \d\d:\d\d → \d\d/\d\d \d\d:\d\d · .* ativos · .* parado$", det.Periodo);
        Assert.Null(app.DetalheSessao("nao-existe"));
    }
}
