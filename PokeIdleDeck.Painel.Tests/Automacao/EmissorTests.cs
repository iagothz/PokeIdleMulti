using PokeIdleDeck.Painel.Automacao;
using PokeIdleDeck.Painel.Protocolo;
using PokeIdleDeck.Painel.Registro;

namespace PokeIdleDeck.Painel.Tests.Automacao;

public class EmissorTests
{
    private static PreferenciasAutomacao Prefs(ModoAutomacao modo = ModoAutomacao.Automatico) =>
        PreferenciasAutomacao.Padrao with { Modo = modo, Viagem = true };

    private static Guardiao G(Func<PreferenciasAutomacao>? prefs = null, Func<bool>? conectado = null, Func<long?>? pausaAte = null, Func<long>? agora = null) =>
        new(prefs ?? (() => Prefs()), conectado ?? (() => true), () => false, pausaAte ?? (() => null), agora ?? (() => 0));

    [Fact]
    public void Envia_em_automatico_e_registra_o_resultado()
    {
        var log = new LogMemoria();
        var postados = new List<(int Id, Comando C)>();
        var modo = ModoAutomacao.Manual;
        var e = new Emissor((id, c) => { postados.Add((id, c)); return SituacaoComando.Enviado; }, G(() => Prefs(modo)), () => 5, log);
        Assert.False(e.Enviar(Comando.HuntSelect("a"), "viagem"));
        Assert.Empty(e.Historico());
        modo = ModoAutomacao.Automatico;
        Assert.True(e.Enviar(Comando.HuntSelect("a"), "viagem"));
        Assert.False(e.Enviar(Comando.HuntSelect("../x"), "viagem"));
        Assert.Single(postados);
        Assert.Equal(1, postados[0].Id);
        e.AoResultado(1, false, MotivoRecusa.Limite);
        var r = e.Historico()[0];
        Assert.Equal(SituacaoComando.Recusado, r.Situacao);
        Assert.Equal("limite", r.Motivo);
        Assert.Equal("a", r.Resumo);
        Assert.Contains(log.Linhas, l => l.Nivel == NivelLog.Warn);
    }

    [Fact]
    public void Recomendar_registra_simulado_sem_postar()
    {
        var log = new LogMemoria();
        var postados = 0;
        var e = new Emissor((_, _) => { postados++; return SituacaoComando.Enviado; }, G(() => Prefs(ModoAutomacao.Recomendar)), () => 0, log);
        Assert.True(e.Enviar(Comando.HuntSelect("a"), "viagem"));
        Assert.Equal(0, postados);
        Assert.Equal(SituacaoComando.Simulado, e.Historico()[0].Situacao);
        Assert.Equal(SituacaoComando.Simulado, e.UltimaSituacao);
        Assert.Contains(log.Linhas, l => l.Msg == "Comando simulado");
    }

    [Fact]
    public void Escrita_segurada_vira_Segurado_com_motivo_e_devolve_false()
    {
        var postados = 0;
        var e = new Emissor((_, _) => { postados++; return SituacaoComando.Enviado; }, G(conectado: () => false), () => 0, new LogMemoria());
        Assert.False(e.Enviar(Comando.HuntSelect("a"), "viagem"));
        Assert.Equal(0, postados);
        var r = Assert.Single(e.Historico());
        Assert.Equal(SituacaoComando.Segurado, r.Situacao);
        Assert.Equal("sem conexão", r.Motivo);
    }

    [Fact]
    public void Seguradas_iguais_seguidas_ocupam_uma_linha_so()
    {
        var log = new LogMemoria();
        var agora = 0L;
        var e = new Emissor((_, _) => SituacaoComando.Enviado, G(conectado: () => false), () => agora, log);
        for (var i = 0; i < 50; i++)
        {
            agora = i * 1000;
            e.Enviar(Comando.HuntSelect("a"), "viagem");
        }
        var r = Assert.Single(e.Historico());
        Assert.Equal(49_000, r.Em);
        Assert.Single(log.Linhas, l => l.Msg == "Comando segurado");
    }

    [Fact]
    public void Cinco_falhas_de_escrita_disparam_Recuou_e_leituras_nao_contam()
    {
        var e = new Emissor((_, _) => SituacaoComando.Enviado, G(), () => 0, new LogMemoria());
        MotivoRecusa? recuou = null;
        e.Recuou += m => recuou = m;
        e.Enviar(Comando.TopCatchPedir(), "top-catch");
        for (var i = 0; i < 5; i++)
            e.AoResultado(1, false, MotivoRecusa.Erro);
        Assert.Null(recuou);
        for (var i = 0; i < 5; i++)
        {
            e.Enviar(Comando.HuntSelect("h" + i), "viagem");
            e.AoResultado(e.ProximoId - 1, false, MotivoRecusa.Timeout);
        }
        Assert.Equal(MotivoRecusa.Timeout, recuou);
    }

    [Fact]
    public void Comando_nulo_nao_e_registrado_e_loga_erro()
    {
        var log = new LogMemoria();
        var e = new Emissor((_, _) => SituacaoComando.Enviado, G(), () => 0, log);
        Assert.False(e.Enviar(null, "teste"));
        Assert.Empty(e.Historico());
        Assert.Contains(log.Linhas, l => l.Nivel == NivelLog.Error);
    }

    [Fact]
    public void Leitura_vai_mesmo_em_manual()
    {
        var e = new Emissor((_, _) => SituacaoComando.Enviado, G(() => Prefs(ModoAutomacao.Manual)), () => 0, new LogMemoria());
        Assert.True(e.Enviar(Comando.TopCatchPedir(), "top-catch"));
    }

    [Fact]
    public void Resumos_iguais_aos_da_extensao()
    {
        Assert.Equal("3× ball 1", Emissor.Resumir(Comando.ShopBuy("ball", 1, 3)!));
        Assert.Equal("bola 5 no caído 2", Emissor.Resumir(Comando.BallThrow(5, 2)!));
        Assert.Equal("Outland 50", Emissor.Resumir(Comando.OutlandTier(150)!));
        Assert.Equal("lista do Top Catch", Emissor.Resumir(Comando.TopCatchPedir()));
        Assert.Equal("ranking do Top Catch", Emissor.Resumir(Comando.RankingPedir()));
        Assert.Equal("bola até capturar", Emissor.Resumir(Comando.AutoSet(autoBallAteCapturar: true)!));
        Assert.Equal("automações", Emissor.Resumir(Comando.AutoSet(autoBall: true)!));
        Assert.Equal("7", Emissor.Resumir(Comando.TeamActive("7")!));
    }

    [Fact]
    public void Historico_guarda_no_maximo_20_mais_novo_primeiro()
    {
        var agora = 0L;
        var e = new Emissor((_, _) => SituacaoComando.Enviado, G(), () => agora, new LogMemoria());
        for (var i = 0; i < 25; i++)
        {
            agora = i;
            e.Enviar(Comando.HuntSelect("h" + i), "viagem");
        }
        Assert.Equal(Emissor.MaximoRegistros, e.Historico().Count);
        Assert.Equal("h24", e.Historico()[0].Resumo);
    }

    [Fact]
    public async Task Postador_envia_leitura_de_verdade()
    {
        var leituras = 0;
        var fim = new TaskCompletionSource();
        var p = new PostadorJogo(_ => { leituras++; return Task.FromResult(new ResultadoComando(9, "topcatch.pedir", true, null)); }, a => { a(); fim.TrySetResult(); }, new LogMemoria());
        var e = new Emissor(p.Postar, G(() => Prefs(ModoAutomacao.Manual)), () => 0, new LogMemoria());
        p.Resultado += e.AoResultado;
        Assert.True(e.Enviar(Comando.TopCatchPedir(), "top-catch"));
        await fim.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(1, leituras);
        Assert.Equal(SituacaoComando.Confirmado, e.Historico()[0].Situacao);
    }

    [Fact]
    public async Task Postador_transforma_excecao_em_recusa()
    {
        var fim = new TaskCompletionSource();
        var log = new LogMemoria();
        var p = new PostadorJogo(_ => throw new InvalidOperationException("x"), a => { a(); fim.TrySetResult(); }, log);
        var e = new Emissor(p.Postar, G(), () => 0, new LogMemoria());
        p.Resultado += e.AoResultado;
        e.Enviar(Comando.TopCatchPedir(), "top-catch");
        await fim.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(SituacaoComando.Recusado, e.Historico()[0].Situacao);
        Assert.Equal("erro", e.Historico()[0].Motivo);
        Assert.Contains(log.Linhas, l => l.Nivel == NivelLog.Error);
    }
}
