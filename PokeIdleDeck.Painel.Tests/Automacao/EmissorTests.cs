using PokeIdleDeck.Painel.Automacao;
using PokeIdleDeck.Painel.Protocolo;
using PokeIdleDeck.Painel.Registro;

namespace PokeIdleDeck.Painel.Tests.Automacao;

public class EmissorTests
{
    [Fact]
    public void So_envia_com_a_chave_geral_ligada_e_registra_o_resultado()
    {
        var log = new LogMemoria();
        var postados = new List<(int Id, Comando C)>();
        var ligado = false;
        var e = new Emissor((id, c) => { postados.Add((id, c)); return SituacaoComando.Enviado; }, () => ligado, () => 5, log);
        Assert.False(e.Enviar(Comando.HuntSelect("a"), "teste"));
        ligado = true;
        Assert.True(e.Enviar(Comando.HuntSelect("a"), "teste"));
        Assert.False(e.Enviar(Comando.HuntSelect("../x"), "teste"));
        Assert.Single(postados);
        Assert.Equal(1, postados[0].Id);
        e.AoResultado(1, false, "limite");
        var r = e.Historico()[0];
        Assert.Equal(SituacaoComando.Recusado, r.Situacao);
        Assert.Equal("limite", r.Motivo);
        Assert.Equal("a", r.Resumo);
        Assert.Contains(log.Linhas, l => l.Nivel == NivelLog.Warn);
    }

    [Fact]
    public void Comando_nulo_nao_e_registrado_e_loga_erro()
    {
        var log = new LogMemoria();
        var e = new Emissor((_, _) => SituacaoComando.Enviado, () => true, () => 0, log);
        Assert.False(e.Enviar(null, "teste"));
        Assert.Empty(e.Historico());
        Assert.Contains(log.Linhas, l => l.Nivel == NivelLog.Error);
    }

    [Fact]
    public void Leitura_vai_mesmo_com_a_chave_desligada()
    {
        var e = new Emissor((_, _) => SituacaoComando.Enviado, () => false, () => 0, new LogMemoria());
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
        var e = new Emissor((_, _) => SituacaoComando.Enviado, () => true, () => agora, new LogMemoria());
        for (var i = 0; i < 25; i++)
        {
            agora = i;
            e.Enviar(Comando.HuntSelect("h" + i), "teste");
        }
        Assert.Equal(Emissor.MaximoRegistros, e.Historico().Count);
        Assert.Equal("h24", e.Historico()[0].Resumo);
    }

    [Fact]
    public void Postador_simulacao_retem_acao_e_registra_simulado()
    {
        var leituras = 0;
        var p = new PostadorSimulacao(_ => { leituras++; return Task.FromResult(new ResultadoComando(1, "x", true, null)); }, a => a(), new LogMemoria());
        var log = new LogMemoria();
        var e = new Emissor(p.Postar, () => true, () => 0, log);
        Assert.True(e.Enviar(Comando.HuntSelect("a"), "viagem"));
        Assert.Equal(SituacaoComando.Simulado, e.Historico()[0].Situacao);
        Assert.Equal(0, leituras);
        Assert.Contains(log.Linhas, l => l.Msg == "Comando simulado");
    }

    [Fact]
    public async Task Postador_simulacao_envia_leitura_de_verdade()
    {
        var leituras = 0;
        var fim = new TaskCompletionSource();
        var p = new PostadorSimulacao(_ => { leituras++; return Task.FromResult(new ResultadoComando(9, "topcatch.pedir", true, null)); }, a => { a(); fim.TrySetResult(); }, new LogMemoria());
        var e = new Emissor(p.Postar, () => false, () => 0, new LogMemoria());
        p.Resultado += e.AoResultado;
        Assert.True(e.Enviar(Comando.TopCatchPedir(), "top-catch"));
        await fim.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(1, leituras);
        Assert.Equal(SituacaoComando.Confirmado, e.Historico()[0].Situacao);
    }

    [Fact]
    public async Task Postador_simulacao_transforma_excecao_em_recusa()
    {
        var fim = new TaskCompletionSource();
        var log = new LogMemoria();
        var p = new PostadorSimulacao(_ => throw new InvalidOperationException("x"), a => { a(); fim.TrySetResult(); }, log);
        var e = new Emissor(p.Postar, () => false, () => 0, new LogMemoria());
        p.Resultado += e.AoResultado;
        e.Enviar(Comando.TopCatchPedir(), "top-catch");
        await fim.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(SituacaoComando.Recusado, e.Historico()[0].Situacao);
        Assert.Contains(log.Linhas, l => l.Nivel == NivelLog.Error);
    }
}
