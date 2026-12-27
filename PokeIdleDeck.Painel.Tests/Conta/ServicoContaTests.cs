using System.Reflection;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Time.Testing;
using PokeIdleDeck.Painel.Configuracao;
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
    private static readonly ConfigPainel Config = ConfigPainel.Padrao with { SessaoMinimaMs = 0 };
    private readonly ServicoConta _servico;

    public ServicoContaTests()
    {
        _servico = Novo();
    }

    private ServicoConta Novo(int capacidadeFila = 2000) =>
        new(0, _pasta, _log, json =>
        {
            _postados.Enqueue(json);
            return Task.CompletedTask;
        }, Config, _relogio, capacidadeFila);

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
    public async Task Varrer_mercado_posta_o_pedido_de_leitura_e_publica_o_modelo()
    {
        _servico.ReceberDaPagina(Welcome("Ana"));
        await Esperar(() => _servico.Banco?.Nick == "Ana");
        _servico.VarrerMercado("Ana");
        await Esperar(() =>
        {
            _relogio.Advance(TimeSpan.FromMilliseconds(250));
            return _postados.Any(p => p.Contains("\"market.", StringComparison.Ordinal));
        });
        await Esperar(() =>
        {
            _relogio.Advance(TimeSpan.FromMilliseconds(250));
            return _servico.Atual.Modelo?.Mercado?.Progresso.Fase is not null and not PokeIdleDeck.Painel.Mercado.FaseVarredura.Parada;
        });
        _servico.PararMercado("Ana");
        await Esperar(() =>
        {
            _relogio.Advance(TimeSpan.FromMilliseconds(250));
            return _servico.Atual.Modelo?.Mercado?.Progresso.Fase == PokeIdleDeck.Painel.Mercado.FaseVarredura.Parada;
        });
    }

    [Fact]
    public async Task Backup_automatico_grava_a_cada_cinco_minutos_com_sessao_aberta()
    {
        var raiz = Path.Combine(_pasta, "downloads");
        await using var servico = new ServicoConta(0, _pasta, _log, _ => Task.CompletedTask, Config, _relogio) { RaizBackup = raiz, Versao = "9.9.9" };
        var aberto = 0;
        servico.BancoAberto += () => Interlocked.Increment(ref aberto);
        servico.ReceberDaPagina(Welcome("Ana"));
        await Esperar(() => Volatile.Read(ref aberto) == 1);
        servico.ReceberDaPagina(Envelope(new JsonObject { ["t"] = "kill", ["especieId"] = 69, ["xp"] = 10, ["gold"] = 5 }));
        var arquivo = Path.Combine(raiz, "pokeidle-helper", "Ana", "pokeidle-helper-backup.json");
        for (var i = 0; i < 20; i++)
            _relogio.Advance(TimeSpan.FromSeconds(20));
        await Task.Delay(300);
        Assert.False(File.Exists(arquivo));
        Assert.Equal("Ana", await servico.IniciarImportacaoAsync());
        Assert.True(await servico.ConcluirImportacaoAsync());
        await Esperar(() =>
        {
            _relogio.Advance(TimeSpan.FromSeconds(20));
            return File.Exists(arquivo);
        }, 8000);
        Assert.Equal("9.9.9", (string)JsonNode.Parse(File.ReadAllText(arquivo))!["versao"]!);
        servico.FazerBackup();
        await Esperar(() => servico.Atual.Modelo?.Backup?.Mensagem?.StartsWith($"Backup gravado em {raiz}", StringComparison.Ordinal) == true);
    }

    [Fact]
    public async Task Importacao_pela_conta_marca_e_deixa_de_estar_pendente()
    {
        Assert.False(await _servico.ImportacaoPendenteAsync());
        _servico.ReceberDaPagina(Welcome("Ana"));
        await Esperar(() => _servico.Banco?.Nick == "Ana");
        Assert.True(await _servico.ImportacaoPendenteAsync());
        Assert.Equal("Ana", await _servico.IniciarImportacaoAsync());
        Assert.Equal(1, await _servico.ImportarLoteAsync("meta", new JsonArray(new JsonObject { ["chave"] = "x", ["valor"] = 1 }), null));
        Assert.True(await _servico.ConcluirImportacaoAsync());
        Assert.False(await _servico.ImportacaoPendenteAsync());
        await Esperar(() => _servico.Atual.Modelo?.Importacao?.Feita == true);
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
        var envio = _servico.EnviarAsync(Comando.HuntSelect("geodude")!);
        var id = await IdDoUltimoPostado();
        _servico.ReceberDaPagina(Resultado(id, "hunt.select", false, "sem-conexao"));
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

    private static readonly string Abate = Envelope(JsonNode.Parse("""{"t":"batalha","ev":[{"k":"morte","quem":"selvagem","xp":5,"ouro":10}]}""")!);

    private async Task Abater(ServicoConta servico, int vezes = 1)
    {
        for (var i = 0; i < vezes; i++)
        {
            _relogio.Advance(TimeSpan.FromSeconds(5));
            var antes = servico.Atual.Processadas;
            servico.ReceberDaPagina(Abate);
            await Esperar(() => servico.Atual.Processadas > antes);
        }
    }

    private async Task Tique(ServicoConta servico, Func<Instantaneo, bool> ate)
    {
        var sw = Stopwatch.StartNew();
        while (!ate(servico.Atual))
        {
            if (sw.ElapsedMilliseconds > 3000)
                throw new TimeoutException("tique não chegou");
            _relogio.Advance(TimeSpan.FromSeconds(1));
            await Task.Delay(20);
        }
    }

    private List<PokeIdleDeck.Painel.Dominio.Sessao.Sessao> SessoesDe(string nick)
    {
        using var banco = BancoConta.Abrir(_pasta, nick);
        return new RepositorioSessoes(banco, _log).Listar().ToList();
    }

    [Fact]
    public async Task Troca_de_nick_com_sessao_aberta_grava_a_sessao_no_banco_antigo()
    {
        _servico.ReceberDaPagina(Welcome("Ana"));
        await Esperar(() => _servico.Banco?.Nick == "Ana");
        await Abater(_servico, 2);
        _servico.ReceberDaPagina(Welcome("Bia"));
        await Esperar(() => _servico.Banco?.Nick == "Bia");
        await Abater(_servico);
        await _servico.DisposeAsync();
        var daAna = Assert.Single(SessoesDe("Ana"));
        Assert.Equal((false, 2), (daAna.Aberta, daAna.Abates));
        Assert.DoesNotContain(SessoesDe("Bia"), s => s.Id == daAna.Id);
        Assert.Equal(1, Assert.Single(SessoesDe("Bia")).Abates);
    }

    [Fact]
    public async Task Dispose_com_sessao_aberta_faz_checkpoint_e_ela_volta_ao_reabrir()
    {
        _servico.ReceberDaPagina(Welcome("Ana"));
        await Esperar(() => _servico.Banco?.Nick == "Ana");
        await Abater(_servico, 3);
        await _servico.DisposeAsync();
        var salva = Assert.Single(SessoesDe("Ana"));
        Assert.Equal((true, 3), (salva.Aberta, salva.Abates));
        await using var reaberto = Novo();
        reaberto.ReceberDaPagina(Welcome("Ana"));
        await Tique(reaberto, i => i.Modelo?.SessoesSalvas == 1);
    }

    [Fact]
    public async Task Recarregar_a_pagina_na_mesma_hunt_continua_a_mesma_sessao()
    {
        _servico.ReceberDaPagina(Welcome("Ana"));
        await Esperar(() => _servico.Banco?.Nick == "Ana");
        await Abater(_servico, 2);
        _servico.ReiniciarPagina();
        _relogio.Advance(TimeSpan.FromSeconds(10));
        _servico.ReceberDaPagina(Welcome("Ana"));
        await Esperar(() => _servico.Atual.Nick == "Ana");
        await Abater(_servico, 1);
        await Tique(_servico, i => i.Modelo?.Sessao?.Abates == 3);
        await _servico.DisposeAsync();
        Assert.Equal(3, Assert.Single(SessoesDe("Ana")).Abates);
    }

    [Fact]
    public async Task Delta_da_pagina_antiga_depois_do_reinicio_nao_encerra_a_sessao()
    {
        _servico.ReceberDaPagina(Welcome("Ana"));
        await Esperar(() => _servico.Banco?.Nick == "Ana");
        await Abater(_servico, 2);
        _servico.ReiniciarPagina();
        _servico.ReceberDaPagina(Envelope(JsonNode.Parse("""{"t":"estado","estado":{"gold":5}}""")!));
        await Esperar(() => _servico.Atual.Gold == 5);
        _relogio.Advance(TimeSpan.FromSeconds(10));
        _servico.ReceberDaPagina(Welcome("Ana"));
        await Esperar(() => _servico.Atual.Nick == "Ana");
        await Abater(_servico, 1);
        await Tique(_servico, i => i.Modelo?.Sessao?.Abates == 3);
        await _servico.DisposeAsync();
        Assert.Equal(3, Assert.Single(SessoesDe("Ana")).Abates);
    }

    [Fact]
    public async Task Laco_ocioso_nao_acumula_esperas_na_fila_de_mensagens()
    {
        _servico.ReceberDaPagina(Welcome("Ana"));
        await Esperar(() => _servico.Banco?.Nick == "Ana");
        for (var i = 0; i < 40; i++)
        {
            _relogio.Advance(TimeSpan.FromSeconds(1));
            await Task.Delay(10);
        }
        Assert.True(EsperasNaFila(_servico) <= 1, $"esperas={EsperasNaFila(_servico)}");
    }

    private static int EsperasNaFila(ServicoConta servico)
    {
        const BindingFlags Privado = BindingFlags.NonPublic | BindingFlags.Instance;
        var fila = typeof(ServicoConta).GetField("_fila", Privado)!.GetValue(servico)!;
        var ultima = fila.GetType().GetField("_waitingReadersTail", Privado)!.GetValue(fila);
        if (ultima is null)
            return 0;
        var proxima = ultima.GetType().GetProperty("Next", Privado | BindingFlags.Public)!;
        var total = 0;
        var atual = ultima;
        do
        {
            total++;
            atual = proxima.GetValue(atual);
        }
        while (atual is not null && !ReferenceEquals(atual, ultima) && total < 100_000);
        return total;
    }

    [Fact]
    public async Task Checkpoint_a_cada_30s_grava_a_sessao_aberta()
    {
        _servico.ReceberDaPagina(Welcome("Ana"));
        await Esperar(() => _servico.Banco?.Nick == "Ana");
        await Abater(_servico, 2);
        var repo = new RepositorioSessoes(_servico.Banco!, _log);
        Assert.Empty(repo.Listar());
        for (var i = 0; i < 30 && repo.Listar().Count == 0; i++)
        {
            _relogio.Advance(TimeSpan.FromSeconds(1));
            await Task.Delay(30);
        }
        var salva = Assert.Single(repo.Listar());
        Assert.Equal((true, 2), (salva.Aberta, salva.Abates));
    }

    [Fact]
    public async Task Reinicio_nao_se_perde_mesmo_com_a_fila_cheia()
    {
        await using var servico = Novo(capacidadeFila: 4);
        servico.ReceberDaPagina(Welcome("Ana"));
        await Esperar(() => servico.Atual.Nick == "Ana");
        servico.PausarLaco();
        servico.ReiniciarPagina();
        for (var i = 1; i <= 10; i++)
            servico.ReceberDaPagina(Envelope(new JsonObject { ["t"] = "estado", ["estado"] = new JsonObject { ["gold"] = i } }));
        servico.SoltarLaco();
        await Esperar(() => servico.Atual.Gold == 10);
        Assert.Null(servico.Atual.Nick);
        Assert.False(servico.Atual.Conectado);
    }

    [Fact]
    public async Task Mensagens_da_pagina_antiga_na_fila_sao_descartadas_no_reinicio()
    {
        _servico.ReceberDaPagina(Welcome("Ana"));
        await Esperar(() => _servico.Atual.Nick == "Ana");
        _servico.PausarLaco();
        _servico.ReceberDaPagina(Welcome("Velha"));
        _servico.ReiniciarPagina();
        _servico.ReceberDaPagina(Envelope(JsonNode.Parse("""{"t":"estado","estado":{"gold":7}}""")!));
        _servico.SoltarLaco();
        await Esperar(() => _servico.Atual.Gold == 7);
        Assert.Null(_servico.Atual.Nick);
        Assert.Equal("Ana", _servico.Banco?.Nick);
    }

    [Fact]
    public async Task Modelo_sai_no_instantaneo_depois_da_batalha()
    {
        Instantaneo? recebido = null;
        _servico.Mudou += i => recebido = i;
        _servico.ReceberDaPagina(Welcome("Ana"));
        await Esperar(() => _servico.Banco?.Nick == "Ana");
        await Abater(_servico, 2);
        await Tique(_servico, i => i.Modelo?.Sessao?.Abates == 2);
        Assert.Equal("bellsprout", _servico.Atual.Modelo!.Sessao!.HuntSlug);
        _relogio.Advance(TimeSpan.FromSeconds(1));
        await Esperar(() => recebido?.Modelo?.Sessao?.Abates == 2);
    }

    [Fact]
    public async Task Meta_definida_pela_UI_fica_no_banco_da_conta()
    {
        _servico.ReceberDaPagina(Welcome("Ana"));
        await Esperar(() => _servico.Banco?.Nick == "Ana");
        _servico.DefinirMetaTreinador(20);
        await Esperar(() => _servico.Banco?.LerMeta(AplicacaoConta.ChaveMetas) == """{"Treinador":20}""");
        await Tique(_servico, i => i.Modelo?.Meta?.Nivel == 20);
        Assert.True(_servico.Atual.Modelo!.Meta!.Definida);
    }

    [Fact]
    public async Task Confirmar_aviso_sazonal_grava_no_banco_da_conta_e_publica_o_modelo()
    {
        _servico.ReceberDaPagina(Welcome("Ana"));
        await Esperar(() => _servico.Banco?.Nick == "Ana");
        var publicados = 0;
        _servico.Mudou += _ => Interlocked.Increment(ref publicados);
        _servico.ConfirmarAvisoSazonal(1795700000000);
        await Esperar(() => _servico.Banco?.LerMeta(AplicacaoConta.ChaveSazonalVisto) == "1795700000000");
        await Tique(_servico, _ => Volatile.Read(ref publicados) > 0);
    }

    [Fact]
    public async Task Consulta_roda_no_laco_da_conta_e_devolve_o_resultado()
    {
        _servico.ReceberDaPagina(Welcome("Ash"));
        await Esperar(() => _servico.Atual.Nick == "Ash");
        var nick = await _servico.Consultar(a => a.Modelo().Nick).WaitAsync(TimeSpan.FromSeconds(3));
        Assert.Equal("Ash", nick);
    }

    [Fact]
    public async Task Consulta_que_falha_devolve_a_excecao_e_o_laco_continua()
    {
        await Assert.ThrowsAsync<InvalidOperationException>(() => _servico.Consultar<int>(_ => throw new InvalidOperationException("x")).WaitAsync(TimeSpan.FromSeconds(3)));
        Assert.Equal(1, await _servico.Consultar(_ => 1).WaitAsync(TimeSpan.FromSeconds(3)));
        Assert.Empty(_log.Mensagens(PokeIdleDeck.Painel.Registro.NivelLog.Error));
    }
}
