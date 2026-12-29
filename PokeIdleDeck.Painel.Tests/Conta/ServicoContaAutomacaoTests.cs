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

    private static string Conexao(bool aberta) =>
        "painel:" + new JsonObject { ["tipo"] = "conexao", ["recebidoEm"] = 1, ["dados"] = new JsonObject { ["aberta"] = aberta } }.ToJsonString();

    private IEnumerable<string> TiposPostados() => _postados.Select(f => JsonNode.Parse(f)!["comando"]!["t"]!.GetValue<string>());

    [Fact]
    public async Task Sem_clique_so_saem_comandos_de_leitura()
    {
        var s = await ComLogin();
        s.PedirTopCatch(true);
        await Tiques(5);
        await Esperar(() => !_postados.IsEmpty);
        Assert.All(TiposPostados(), t => Assert.Contains(t, Comandos.DeLeitura));
    }

    [Fact]
    public async Task Preferencias_gravadas_por_nick_no_meta()
    {
        var p = PreferenciasAutomacao.Padrao with { MargemPct = 12 };
        var s = Novo();
        s.ReceberDaPagina(Welcome("Ana"));
        await Esperar(() => s.Atual.Nick == "Ana");
        s.SalvarPreferenciasAutomacao(p);
        await Esperar(() => s.Atual.Modelo?.PreferenciasAutomacao?.MargemPct == 12);
        await s.DisposeAsync();
        SqliteConnection.ClearAllPools();
        var reaberta = Novo();
        reaberta.ReceberDaPagina(Welcome("Ana"));
        await Esperar(() => reaberta.Atual.Modelo?.PreferenciasAutomacao?.MargemPct == 12);
        Assert.Equal(p.ParaJson().ToJsonString(), reaberta.Atual.Modelo!.PreferenciasAutomacao!.ParaJson().ToJsonString());
    }

    [Fact]
    public async Task Troca_de_nick_recarrega_preferencias_e_encerra_a_viagem()
    {
        var s = await ComLogin();
        s.SalvarPreferenciasAutomacao(PreferenciasAutomacao.Padrao with { MargemPct = 12 });
        s.Viajar("geodude");
        await Esperar(() => s.Atual.Modelo?.Automacao?.Viagem is not null);
        s.ReceberDaPagina(Welcome("Bia"));
        await Esperar(() => s.Atual.Nick == "Bia" && s.Atual.Modelo?.PreferenciasAutomacao == PreferenciasAutomacao.Padrao);
        var m = s.Atual.Modelo!.Automacao!;
        Assert.Empty(m.Comandos);
        Assert.Null(m.Viagem);
    }

    [Fact]
    public async Task Salvar_sem_nick_nao_grava()
    {
        var s = Novo();
        s.SalvarPreferenciasAutomacao(PreferenciasAutomacao.Padrao with { MargemPct = 12 });
        await Tiques(2);
        Assert.False(Directory.Exists(_pasta) && Directory.EnumerateFiles(_pasta, "*.db").Any());
        s.ReceberDaPagina(Welcome("Ana"));
        await Esperar(() => s.Atual.Nick == "Ana" && s.Atual.Modelo?.PreferenciasAutomacao == PreferenciasAutomacao.Padrao);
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
    public async Task Viajar_sai_uma_vez_com_conexao_e_fica_segurado_sem_ela()
    {
        var s = await ComLogin();
        s.Viajar("geodude");
        await Tiques(5);
        await Esperar(() => TiposPostados().Contains("hunt.select"));
        Assert.Single(TiposPostados(), t => t == "hunt.select");
        s.ReceberDaPagina(Conexao(false));
        s.CancelarViagem();
        s.Viajar("geodude");
        await EsperarSegurado(s);
        await Tiques(3);
        Assert.Single(TiposPostados(), t => t == "hunt.select");
    }

    private static Task EsperarSegurado(ServicoConta s) =>
        Esperar(() => s.Atual.Modelo?.Automacao?.Comandos.Any(c => c.Situacao == SituacaoComando.Segurado && c.Motivo == "sem conexão") == true);

    [Fact]
    public async Task EnviarLeituraAsync_recusa_escrita_como_invalido()
    {
        var s = Novo();
        var r = await s.EnviarLeituraAsync(Comando.HuntSelect("geodude"));
        Assert.False(r.Enviado);
        Assert.Equal(MotivoRecusa.Invalido, r.Motivo);
        Assert.Empty(_postados);
    }

    private static string ConexaoNova() => Conexao(true).Replace("\"aberta\":true", "\"aberta\":true,\"nova\":true");

    private async Task<ServicoConta> ComLogin()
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
    public async Task Reconexao_so_libera_o_clique_depois_de_um_login_novo(bool avisouFechamento)
    {
        var s = await ComLogin();
        if (avisouFechamento)
            s.ReceberDaPagina(Conexao(false));
        s.ReceberDaPagina(ConexaoNova());
        s.ReceberDaPagina(Envelope(JsonNode.Parse("""{"t":"estado","estado":{"gold":999999}}""")!));
        await Esperar(() => s.Atual.Gold == 999999);
        s.Viajar("geodude");
        await EsperarSegurado(s);
        Assert.DoesNotContain("hunt.select", TiposPostados());
        s.ReceberDaPagina(Welcome("Ana"));
        await Tiques(2);
        Assert.DoesNotContain("hunt.select", TiposPostados());
        s.Viajar("geodude");
        await Esperar(() => TiposPostados().Contains("hunt.select"));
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
        s.Viajar("geodude");
        await EsperarSegurado(s);
        Assert.DoesNotContain("hunt.select", TiposPostados());
    }

    [Fact]
    public async Task Aviso_periodico_de_conexao_aberta_nao_derruba_o_login()
    {
        var s = await ComLogin();
        s.ReceberDaPagina(Conexao(true));
        s.Viajar("geodude");
        await Esperar(() => TiposPostados().Contains("hunt.select"));
    }
}
