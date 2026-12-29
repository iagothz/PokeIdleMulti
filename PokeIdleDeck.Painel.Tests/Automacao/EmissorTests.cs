using PokeIdleDeck.Painel.Automacao;
using PokeIdleDeck.Painel.Protocolo;
using PokeIdleDeck.Painel.Registro;

namespace PokeIdleDeck.Painel.Tests.Automacao;

public class EmissorTests
{
    private static Guardiao G(Func<bool>? conectado = null) => new(conectado ?? (() => true), () => false);

    [Fact]
    public void Envia_o_clique_do_usuario_e_registra_o_resultado()
    {
        var log = new LogMemoria();
        var postados = new List<(int Id, Comando C)>();
        var e = new Emissor((id, c) => { postados.Add((id, c)); return SituacaoComando.Enviado; }, G(), () => 5, log);
        Assert.False(e.Enviar(Comando.HuntSelect("a"), "rotacao"));
        Assert.Empty(postados);
        Assert.Equal((SituacaoComando.Segurado, "só com o seu clique"), (e.Historico()[0].Situacao, e.Historico()[0].Motivo));
        Assert.True(e.Enviar(Comando.HuntSelect("a"), "usuario"));
        Assert.False(e.Enviar(Comando.HuntSelect("../x"), "usuario"));
        Assert.Single(postados);
        e.AoResultado(postados[0].Id, false, MotivoRecusa.Limite);
        var r = e.Historico()[0];
        Assert.Equal(SituacaoComando.Recusado, r.Situacao);
        Assert.Equal("limite", r.Motivo);
        Assert.Equal("a", r.Resumo);
        Assert.Contains(log.Linhas, l => l.Nivel == NivelLog.Warn);
    }

    [Fact]
    public void Postador_que_nao_envia_devolve_false()
    {
        var e = new Emissor((_, _) => SituacaoComando.Recusado, G(), () => 0, new LogMemoria());
        Assert.False(e.Enviar(Comando.HuntSelect("a"), "usuario"));
        Assert.Equal(SituacaoComando.Recusado, e.UltimaSituacao);
    }

    [Fact]
    public void Escrita_segurada_vira_Segurado_com_motivo_e_devolve_false()
    {
        var postados = 0;
        var e = new Emissor((_, _) => { postados++; return SituacaoComando.Enviado; }, G(() => false), () => 0, new LogMemoria());
        Assert.False(e.Enviar(Comando.HuntSelect("a"), "usuario"));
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
        var e = new Emissor((_, _) => SituacaoComando.Enviado, G(() => false), () => agora, log);
        for (var i = 0; i < 50; i++)
        {
            agora = i * 1000;
            e.Enviar(Comando.HuntSelect("a"), "usuario");
        }
        var r = Assert.Single(e.Historico());
        Assert.Equal(49_000, r.Em);
        Assert.Single(log.Linhas, l => l.Msg == "Comando segurado");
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
    public void Leitura_vai_mesmo_sem_conexao()
    {
        var e = new Emissor((_, _) => SituacaoComando.Enviado, G(() => false), () => 0, new LogMemoria());
        Assert.True(e.Enviar(Comando.TopCatchPedir(), "top-catch"));
    }

    [Fact]
    public void Resumos_iguais_aos_da_extensao()
    {
        Assert.Equal("lista do Top Catch", Emissor.Resumir(Comando.TopCatchPedir()));
        Assert.Equal("ranking do Top Catch", Emissor.Resumir(Comando.RankingPedir()));
        Assert.Equal("a", Emissor.Resumir(Comando.HuntSelect("a")!));
    }

    [Fact]
    public void Historico_guarda_no_maximo_20_mais_novo_primeiro()
    {
        var agora = 0L;
        var e = new Emissor((_, _) => SituacaoComando.Enviado, G(), () => agora, new LogMemoria());
        for (var i = 0; i < 25; i++)
        {
            agora = i;
            e.Enviar(Comando.HuntSelect("h" + i), "usuario");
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
        var e = new Emissor(p.Postar, G(), () => 0, new LogMemoria());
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
