using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text.Json.Nodes;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Time.Testing;
using PokeIdleDeck.Painel.Automacao;
using PokeIdleDeck.Painel.Configuracao;
using PokeIdleDeck.Painel.Conta;
using PokeIdleDeck.Painel.Persistencia;
using PokeIdleDeck.Painel.Protocolo;

namespace PokeIdleDeck.Painel.Tests.Conta;

public sealed class ServicoContaAutomacaoTests : IAsyncDisposable
{
    private readonly string _pasta = Path.Combine(Path.GetTempPath(), "painel-sca-" + Guid.NewGuid().ToString("N"));
    private readonly FakeTimeProvider _relogio = new(DateTimeOffset.Parse("2026-12-08T12:00:00Z"));
    private readonly LogMemoria _log = new();
    private readonly ConcurrentQueue<string> _postados = new();
    private readonly List<ServicoConta> _servicos = new();

    private ServicoConta Novo()
    {
        var s = new ServicoConta(0, _pasta, _log, json =>
        {
            _postados.Enqueue(json);
            return Task.CompletedTask;
        }, ConfigPainel.Padrao with { SessaoMinimaMs = 0 }, _relogio);
        _servicos.Add(s);
        return s;
    }

    public async ValueTask DisposeAsync()
    {
        foreach (var s in _servicos)
            await s.DisposeAsync();
        SqliteConnection.ClearAllPools();
        if (Directory.Exists(_pasta))
            Directory.Delete(_pasta, true);
    }

    private static string Envelope(JsonNode msg) =>
        "painel:" + new JsonObject { ["tipo"] = "mensagem", ["recebidoEm"] = 1, ["dados"] = msg }.ToJsonString();

    private static string Welcome(string nick) =>
        Envelope(new JsonObject
        {
            ["t"] = "welcome",
            ["hunts"] = new JsonArray(
                new JsonObject { ["slug"] = "bellsprout", ["nome"] = "Bellsprout", ["nivel"] = 1, ["especies"] = new JsonArray() },
                new JsonObject { ["slug"] = "geodude", ["nome"] = "Geodude", ["nivel"] = 10, ["especies"] = new JsonArray() }),
            ["catalogoBolas"] = new JsonArray(new JsonObject { ["id"] = 1, ["name"] = "Poke Ball", ["priceGold"] = 10, ["catchRate"] = 1 }),
            ["estado"] = new JsonObject
            {
                ["cheio"] = true,
                ["nick"] = nick,
                ["level"] = 12,
                ["gold"] = 3400,
                ["huntSlug"] = "bellsprout",
                ["bolas"] = new JsonObject { ["1"] = 0 },
                ["topCatch"] = new JsonObject { ["s"] = "2026-12-06", ["n"] = 1, ["r"] = 0 },
            },
        });

    private static async Task Esperar(Func<bool> condicao, int ms = 3000)
    {
        var sw = Stopwatch.StartNew();
        while (!condicao())
        {
            if (sw.ElapsedMilliseconds > ms)
                throw new TimeoutException("condição não atendida");
            await Task.Delay(10);
        }
    }

    private async Task Tiques(int n)
    {
        for (var i = 0; i < n; i++)
        {
            _relogio.Advance(TimeSpan.FromSeconds(1));
            await Task.Delay(30);
        }
    }

    private static readonly PreferenciasAutomacao Tudo = PreferenciasAutomacao.Padrao with
    {
        Modo = ModoAutomacao.Automatico,
        BolaSemParar = true,
        Rotacao = new PreferenciasRotacao(true, CriterioRotacao.Nivel, 1, 5),
        Reposicao = new PreferenciasReposicao(true, 0, new[] { PreferenciasAutomacao.RegraPadrao(KindCompra.Ball, 1) }),
        TopCatch = new PreferenciasTopCatch(true, 20),
    };

    private static string Conexao(bool aberta) =>
        "painel:" + new JsonObject { ["tipo"] = "conexao", ["recebidoEm"] = 1, ["dados"] = new JsonObject { ["aberta"] = aberta } }.ToJsonString();

    private IEnumerable<string> TiposPostados() => _postados.Select(f => JsonNode.Parse(f)!["comando"]!["t"]!.GetValue<string>());

    [Fact]
    public async Task Recomendar_nunca_posta_comando_de_acao()
    {
        var s = Novo();
        s.ReceberDaPagina(Welcome("Ana"));
        s.ReceberDaPagina(Conexao(true));
        await Esperar(() => s.Atual.Nick == "Ana");
        s.SalvarPreferenciasAutomacao(Tudo with { Modo = ModoAutomacao.Recomendar });
        s.ReceberDaPagina(Envelope(JsonNode.Parse("""{"t":"batalha","ev":[{"k":"morte","quem":"selvagem","slot":7,"nome":"Bellsprout"}]}""")!));
        s.PedirTopCatch(true);
        await Tiques(5);
        await Esperar(() => s.Atual.Modelo?.Automacao?.Comandos.Any(c => c.Situacao == SituacaoComando.Simulado) == true);
        await Esperar(() => !_postados.IsEmpty);
        foreach (var frame in _postados)
        {
            var t = JsonNode.Parse(frame)!["comando"]!["t"]!.GetValue<string>();
            Assert.Contains(t, Comandos.DeLeitura);
        }
    }

    [Fact]
    public async Task Preferencias_gravadas_por_nick_no_meta()
    {
        var p = Tudo with { Rotacao = Tudo.Rotacao with { MargemPct = 12 } };
        var s = Novo();
        s.ReceberDaPagina(Welcome("Ana"));
        await Esperar(() => s.Atual.Nick == "Ana");
        s.SalvarPreferenciasAutomacao(p);
        await Esperar(() => s.Atual.Modelo?.PreferenciasAutomacao?.Rotacao.MargemPct == 12);
        await s.DisposeAsync();
        SqliteConnection.ClearAllPools();
        var reaberta = Novo();
        reaberta.ReceberDaPagina(Welcome("Ana"));
        await Esperar(() => reaberta.Atual.Modelo?.PreferenciasAutomacao?.Rotacao.MargemPct == 12);
        Assert.Equal(p.ParaJson().ToJsonString(), reaberta.Atual.Modelo!.PreferenciasAutomacao!.ParaJson().ToJsonString());
    }

    [Fact]
    public async Task Troca_de_nick_recarrega_preferencias_e_reinicia_automacao()
    {
        var s = Novo();
        s.ReceberDaPagina(Welcome("Ana"));
        await Esperar(() => s.Atual.Nick == "Ana");
        s.SalvarPreferenciasAutomacao(PreferenciasAutomacao.Padrao with { Modo = ModoAutomacao.Automatico });
        s.Viajar("geodude");
        await Esperar(() => s.Atual.Modelo?.Automacao?.Viagem is not null);
        s.ReceberDaPagina(Welcome("Bia"));
        await Esperar(() => s.Atual.Nick == "Bia" && s.Atual.Modelo?.Automacao?.Ligada == false);
        var m = s.Atual.Modelo!.Automacao!;
        Assert.False(m.Ligada);
        Assert.Empty(m.Comandos);
        Assert.Null(m.Viagem);
    }

    [Fact]
    public async Task Salvar_sem_nick_nao_grava()
    {
        var s = Novo();
        s.SalvarPreferenciasAutomacao(PreferenciasAutomacao.Padrao with { Modo = ModoAutomacao.Automatico });
        await Tiques(2);
        Assert.False(Directory.Exists(_pasta) && Directory.EnumerateFiles(_pasta, "*.db").Any());
        s.ReceberDaPagina(Welcome("Ana"));
        await Esperar(() => s.Atual.Nick == "Ana");
        await Esperar(() => s.Atual.Modelo?.PreferenciasAutomacao?.Ligada == false);
        Assert.False(s.Atual.Modelo!.Automacao!.Ligada);
    }

    [Fact]
    public async Task Confirmacao_de_leitura_publica_o_modelo_sem_esperar_o_tique()
    {
        var s = Novo();
        s.ReceberDaPagina(Welcome("Ana"));
        await Esperar(() => s.Atual.Nick == "Ana");
        s.PedirTopCatch(false);
        await Esperar(() => !_postados.IsEmpty);
        _postados.TryDequeue(out var frame);
        var id = JsonNode.Parse(frame!)!["id"]!.GetValue<int>();
        s.ReceberDaPagina("painel:" + new JsonObject
        {
            ["tipo"] = "resultadoComando",
            ["recebidoEm"] = 1,
            ["dados"] = new JsonObject { ["id"] = id, ["t"] = "topcatch.pedir", ["enviado"] = true },
        }.ToJsonString());
        await Esperar(() => s.Atual.Modelo?.Automacao?.Comandos.FirstOrDefault()?.Situacao == SituacaoComando.Confirmado);
    }

    [Fact]
    public async Task Conexao_da_pagina_libera_e_bloqueia_a_automacao()
    {
        var s = Novo();
        s.ReceberDaPagina(Welcome("Ana"));
        s.ReceberDaPagina(Conexao(true));
        await Esperar(() => s.Atual.Nick == "Ana");
        s.SalvarPreferenciasAutomacao(PreferenciasAutomacao.Padrao with { Modo = ModoAutomacao.Automatico, Reposicao = Tudo.Reposicao });
        await Tiques(3);
        await Esperar(() => TiposPostados().Contains("shop.buy"));
        while (_postados.TryDequeue(out _))
        {
        }
        s.ReceberDaPagina(Conexao(false));
        await Tiques(32);
        await Esperar(() => s.Atual.Modelo?.Automacao?.Comandos.Any(c => c.Situacao == SituacaoComando.Segurado && c.Motivo == "sem conexão") == true);
        Assert.DoesNotContain("shop.buy", TiposPostados());
    }

    [Fact]
    public async Task EnviarLeituraAsync_recusa_escrita_como_invalido()
    {
        var s = Novo();
        var r = await s.EnviarLeituraAsync(Comando.HuntSelect("geodude"));
        Assert.False(r.Enviado);
        Assert.Equal(MotivoRecusa.Invalido, r.Motivo);
        Assert.Empty(_postados);
    }

    [Fact]
    public async Task Pausa_do_servico_segura_a_automacao()
    {
        var s = Novo();
        s.ReceberDaPagina(Welcome("Ana"));
        s.ReceberDaPagina(Conexao(true));
        await Esperar(() => s.Atual.Nick == "Ana");
        s.SalvarPreferenciasAutomacao(PreferenciasAutomacao.Padrao with { Modo = ModoAutomacao.Automatico, Reposicao = Tudo.Reposicao });
        s.PausarAutomacao(_relogio.GetUtcNow().AddMinutes(30));
        await Tiques(3);
        await Esperar(() => s.Atual.Modelo?.Automacao?.PausaAte is not null);
        await Esperar(() => s.Atual.Modelo?.Automacao?.Comandos.Any(c => c.Situacao == SituacaoComando.Segurado) == true);
        Assert.DoesNotContain("shop.buy", TiposPostados());
        s.RetomarAutomacao();
        await Esperar(() => s.Atual.Modelo?.Automacao?.PausaAte is null);
    }

    private static string ConexaoNova() => Conexao(true).Replace("\"aberta\":true", "\"aberta\":true,\"nova\":true");

    private async Task<ServicoConta> ComReposicaoLigada()
    {
        var s = Novo();
        s.ReceberDaPagina(Conexao(true));
        s.ReceberDaPagina(Welcome("Ana"));
        await Esperar(() => s.Atual.Nick == "Ana");
        return s;
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Reconexao_so_libera_a_automacao_depois_de_um_login_novo(bool avisouFechamento)
    {
        var s = await ComReposicaoLigada();
        if (avisouFechamento)
            s.ReceberDaPagina(Conexao(false));
        s.ReceberDaPagina(ConexaoNova());
        s.SalvarPreferenciasAutomacao(PreferenciasAutomacao.Padrao with { Modo = ModoAutomacao.Automatico, Reposicao = Tudo.Reposicao });
        s.ReceberDaPagina(Envelope(JsonNode.Parse("""{"t":"estado","estado":{"gold":999999}}""")!));
        await Esperar(() => s.Atual.Gold == 999999);
        await Tiques(3);
        await Esperar(() => s.Atual.Modelo?.Automacao?.Comandos.Any(c => c.Situacao == SituacaoComando.Segurado && c.Motivo == "sem conexão") == true);
        Assert.DoesNotContain("shop.buy", TiposPostados());
        s.ReceberDaPagina(Welcome("Ana"));
        await Tiques(32);
        await Esperar(() => TiposPostados().Contains("shop.buy"));
    }

    [Fact]
    public async Task Login_da_conexao_anterior_ainda_na_fila_nao_vale_para_a_nova()
    {
        var s = Novo();
        s.ReceberDaPagina(ConexaoNova());
        s.PausarLaco();
        s.ReceberDaPagina(Welcome("Ana"));
        s.ReceberDaPagina(ConexaoNova());
        s.SoltarLaco();
        await Esperar(() => s.Atual.Nick == "Ana");
        s.SalvarPreferenciasAutomacao(PreferenciasAutomacao.Padrao with { Modo = ModoAutomacao.Automatico, Reposicao = Tudo.Reposicao });
        await Tiques(3);
        await Esperar(() => s.Atual.Modelo?.Automacao?.Comandos.Any(c => c.Motivo == "sem conexão") == true);
        Assert.DoesNotContain("shop.buy", TiposPostados());
    }

    [Fact]
    public async Task Aviso_periodico_de_conexao_aberta_nao_derruba_o_login()
    {
        var s = await ComReposicaoLigada();
        s.ReceberDaPagina(Conexao(true));
        s.SalvarPreferenciasAutomacao(PreferenciasAutomacao.Padrao with { Modo = ModoAutomacao.Automatico, Reposicao = Tudo.Reposicao });
        await Tiques(3);
        await Esperar(() => TiposPostados().Contains("shop.buy"));
    }
}
