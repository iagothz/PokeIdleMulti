using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Time.Testing;
using PokeIdleDeck.Painel.Conta;
using PokeIdleDeck.Painel.Persistencia;
using PokeIdleDeck.Painel.Protocolo;

namespace PokeIdleDeck.Painel.Tests.Conta;

public sealed class ServicoContaTests : IAsyncDisposable
{
    private readonly string _pasta = Path.Combine(Path.GetTempPath(), "painel-conta-" + Guid.NewGuid().ToString("N"));
    private readonly FakeTimeProvider _relogio = new(DateTimeOffset.Parse("2026-12-08T12:00:00Z"));
    private readonly LogMemoria _log = new();
    private readonly ConcurrentQueue<string> _postados = new();
    private readonly ServicoConta _servico;

    public ServicoContaTests()
    {
        _servico = new ServicoConta(0, _pasta, _log, json =>
        {
            _postados.Enqueue(json);
            return Task.CompletedTask;
        }, _relogio);
    }

    public async ValueTask DisposeAsync()
    {
        await _servico.DisposeAsync();
        SqliteConnection.ClearAllPools();
        if (Directory.Exists(_pasta))
            Directory.Delete(_pasta, true);
    }

    private static string Envelope(JsonNode msg) =>
        "painel:" + new JsonObject { ["tipo"] = "mensagem", ["recebidoEm"] = 1, ["dados"] = msg }.ToJsonString();

    private static string Welcome(string nick, string hunt = "bellsprout") =>
        Envelope(new JsonObject
        {
            ["t"] = "welcome",
            ["hunts"] = new JsonArray(new JsonObject { ["slug"] = hunt, ["nome"] = "Bellsprout", ["nivel"] = 1, ["especies"] = new JsonArray() }),
            ["estado"] = new JsonObject { ["cheio"] = true, ["nick"] = nick, ["level"] = 12, ["gold"] = 3400, ["huntSlug"] = hunt },
        });

    private static string Resultado(int id, string t, bool enviado, string? motivo = null) =>
        "painel:" + new JsonObject
        {
            ["tipo"] = "resultadoComando",
            ["recebidoEm"] = 1,
            ["dados"] = motivo is null
                ? new JsonObject { ["id"] = id, ["t"] = t, ["enviado"] = enviado }
                : new JsonObject { ["id"] = id, ["t"] = t, ["enviado"] = enviado, ["motivo"] = motivo },
        }.ToJsonString();

    private static async Task Esperar(Func<bool> condicao, int ms = 3000)
    {
        var sw = Stopwatch.StartNew();
        while (!condicao())
        {
            if (sw.ElapsedMilliseconds > ms)
                throw new TimeoutException("condição não chegou");
            await Task.Delay(10);
        }
    }

    private async Task<int> IdDoUltimoPostado()
    {
        await Esperar(() => !_postados.IsEmpty);
        _postados.TryDequeue(out var json);
        return JsonDocument.Parse(json!).RootElement.GetProperty("id").GetInt32();
    }

    [Fact]
    public async Task Welcome_preenche_nick_hunt_e_conectado()
    {
        Instantaneo? recebido = null;
        _servico.Mudou += i => recebido = i;
        _servico.ReceberDaPagina(Envelope(Fixture.Json("welcome.json")));
        await Esperar(() => _servico.Atual.Nick is not null);
        var a = _servico.Atual;
        Assert.Equal(("Iagoths", "bellsprout", "Bellsprout", 4, 2714L, true), (a.Nick, a.HuntSlug, a.HuntNome, a.Level, a.Gold, a.Conectado));
        await Esperar(() => recebido?.Nick == "Iagoths");
    }

    [Fact]
    public async Task Troca_de_nick_fecha_um_banco_e_abre_outro()
    {
        _servico.ReceberDaPagina(Welcome("Ana"));
        await Esperar(() => _servico.Banco?.Nick == "Ana");
        var bancoAna = _servico.Banco!;
        _servico.ReceberDaPagina(Welcome("Bia"));
        await Esperar(() => _servico.Banco?.Nick == "Bia");
        Assert.True(File.Exists(Path.Combine(_pasta, NomeArquivoConta.De("Ana"))));
        Assert.True(File.Exists(Path.Combine(_pasta, NomeArquivoConta.De("Bia"))));
        Assert.Throws<InvalidOperationException>(() => bancoAna.GravarMeta("x", "1"));
    }

    [Fact]
    public async Task Sem_nick_nao_abre_banco()
    {
        _servico.ReceberDaPagina(Envelope(JsonNode.Parse("""{"t":"welcome","estado":{"cheio":true,"level":3}}""")!));
        await Esperar(() => _servico.Atual.Level == 3);
        Assert.Null(_servico.Banco);
        Assert.False(Directory.Exists(_pasta) && Directory.EnumerateFiles(_pasta).Any());
    }

    [Fact]
    public async Task Rajada_maior_que_a_fila_conta_descartes_e_nao_bloqueia()
    {
        _servico.PausarLaco();
        var batalha = Envelope(JsonNode.Parse("""{"t":"batalha","ev":[]}""")!);
        var sw = Stopwatch.StartNew();
        for (var i = 0; i < 10_000; i++)
            _servico.ReceberDaPagina(batalha);
        sw.Stop();
        Assert.True(sw.ElapsedMilliseconds < 200, $"levou {sw.ElapsedMilliseconds} ms");
        _servico.ReceberDaPagina(Welcome("Ana"));
        _servico.SoltarLaco();
        await Esperar(() => _servico.Atual.Nick == "Ana");
        Assert.True(_servico.Atual.Descartadas > 0);
    }

    [Fact]
    public async Task Comando_valido_vai_para_a_pagina_e_volta_enviado()
    {
        var envio = _servico.EnviarAsync(Comando.TopCatchPedir());
        var id = await IdDoUltimoPostado();
        _servico.ReceberDaPagina(Resultado(id, "topcatch.pedir", true));
        var r = await envio;
        Assert.Equal(new ResultadoComando(id, "topcatch.pedir", true, null), r);
        Assert.Contains(_log.Linhas, l => l.Msg.Contains("Comando") && l.Ctx is not null && Equals(l.Ctx["t"], "topcatch.pedir"));
    }

    [Fact]
    public async Task Comando_invalido_nao_chega_na_pagina()
    {
        var r = await _servico.EnviarAsync(Comando.HuntSelect("../x"));
        Assert.Equal(MotivoRecusa.Invalido, r.Motivo);
        Assert.Empty(_postados);
    }

    [Fact]
    public async Task Segundo_comando_do_mesmo_tipo_em_menos_de_900ms_e_recusado_por_limite()
    {
        var primeiro = _servico.EnviarAsync(Comando.TopCatchPedir());
        var id = await IdDoUltimoPostado();
        _relogio.Advance(TimeSpan.FromMilliseconds(500));
        var segundo = await _servico.EnviarAsync(Comando.TopCatchPedir());
        Assert.Equal(MotivoRecusa.Limite, segundo.Motivo);
        _servico.ReceberDaPagina(Resultado(id, "topcatch.pedir", true));
        Assert.True((await primeiro).Enviado);
    }

    [Fact]
    public async Task Sem_resposta_em_5s_vira_timeout()
    {
        var envio = _servico.EnviarAsync(Comando.TopCatchPedir());
        await IdDoUltimoPostado();
        _relogio.Advance(TimeSpan.FromSeconds(5.1));
        var r = await envio.WaitAsync(TimeSpan.FromSeconds(3));
        Assert.Equal(MotivoRecusa.Timeout, r.Motivo);
    }

    [Fact]
    public async Task Resposta_sem_conexao_da_pagina_volta_como_SemConexao()
    {
        var envio = _servico.EnviarAsync(Comando.ShopBuy("item", 204, 10)!);
        var id = await IdDoUltimoPostado();
        _servico.ReceberDaPagina(Resultado(id, "shop.buy", false, "sem-conexao"));
        Assert.Equal(MotivoRecusa.SemConexao, (await envio).Motivo);
    }

    [Fact]
    public async Task Sem_mensagem_ha_90s_fica_desconectado()
    {
        _servico.ReceberDaPagina(Welcome("Ana"));
        await Esperar(() => _servico.Atual.Conectado);
        _relogio.Advance(TimeSpan.FromSeconds(89));
        Assert.True(_servico.Atual.Conectado);
        _relogio.Advance(TimeSpan.FromSeconds(2));
        Assert.False(_servico.Atual.Conectado);
    }

    [Fact]
    public async Task Mensagem_que_nao_e_do_painel_e_ignorada_sem_lancar()
    {
        _servico.ReceberDaPagina("F11");
        _servico.ReceberDaPagina("painel:{");
        _servico.ReceberDaPagina(Welcome("Ana"));
        await Esperar(() => _servico.Atual.Nick == "Ana");
        Assert.Equal(1, _servico.Atual.Processadas);
    }

    [Fact]
    public async Task So_diagnostico_por_91s_fica_desconectado()
    {
        _servico.ReceberDaPagina(Welcome("Ana"));
        await Esperar(() => _servico.Atual.Conectado);
        var diagnostico = "painel:" + new JsonObject { ["tipo"] = "diagnostico", ["recebidoEm"] = 1, ["dados"] = new JsonObject { ["recebidas"] = 1 } }.ToJsonString();
        for (var i = 0; i < 3; i++)
        {
            _relogio.Advance(TimeSpan.FromSeconds(30));
            _servico.ReceberDaPagina(diagnostico);
        }
        _relogio.Advance(TimeSpan.FromSeconds(1));
        Assert.False(_servico.Atual.Conectado);
    }

    [Fact]
    public async Task Reiniciar_pagina_zera_o_estado_e_mantem_o_banco()
    {
        _servico.ReceberDaPagina(Welcome("Ana"));
        await Esperar(() => _servico.Banco?.Nick == "Ana");
        _servico.ReiniciarPagina();
        var a = _servico.Atual;
        Assert.Equal((false, null, null, null), (a.Conectado, a.Nick, a.HuntSlug, a.Level));
        Assert.Equal("Ana", _servico.Banco?.Nick);
        _servico.ReceberDaPagina(Envelope(JsonNode.Parse("""{"t":"estado","estado":{"gold":5}}""")!));
        await Esperar(() => _servico.Atual.Gold == 5);
        Assert.Null(_servico.Atual.Nick);
        Assert.False(_servico.Atual.Conectado);
    }
}
