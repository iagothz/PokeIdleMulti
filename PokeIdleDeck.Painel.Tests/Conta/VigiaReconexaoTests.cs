using PokeIdleDeck.Painel.Conta;

namespace PokeIdleDeck.Painel.Tests.Conta;

public class VigiaReconexaoTests
{
    private static readonly DateTimeOffset T0 = DateTimeOffset.Parse("2026-12-09T12:00:00Z");

    private static DateTimeOffset S(double segundos) => T0.AddSeconds(segundos);

    private static VigiaReconexao Conectado()
    {
        var v = new VigiaReconexao();
        v.Avaliar("jogo", T0);
        return v;
    }

    [Fact]
    public void Sem_ter_conectado_nunca_recarrega()
    {
        var v = new VigiaReconexao();
        Assert.Equal(AcaoVigia.Nada, v.Avaliar("carga 50% x", T0).Acao);
        Assert.Equal(AcaoVigia.Nada, v.Avaliar("carga 50% x", S(3600)).Acao);
    }

    [Fact]
    public void Queda_so_recarrega_depois_de_90s()
    {
        var v = Conectado();
        Assert.Equal(AcaoVigia.Nada, v.Avaliar("app", S(5)).Acao);
        Assert.Equal(AcaoVigia.Nada, v.Avaliar("app", S(94)).Acao);
        var d = v.Avaliar("app", S(95));
        Assert.Equal(AcaoVigia.Recarregar, d.Acao);
        Assert.Equal("reconectando em 1 min", d.Status);
    }

    [Fact]
    public void Esperas_crescem_1_2_5_10_e_ficam_em_10()
    {
        var v = Conectado();
        v.Avaliar("carga 0%", S(0));
        var t = 90.0;
        Assert.Equal(AcaoVigia.Recarregar, v.Avaliar("carga 0%", S(t)).Acao);
        foreach (var minutos in new[] { 1, 2, 5, 10, 10 })
        {
            Assert.Equal(AcaoVigia.Nada, v.Avaliar("carga 0%", S(t + minutos * 60 - 1)).Acao);
            t += minutos * 60;
            Assert.Equal(AcaoVigia.Recarregar, v.Avaliar("carga 0%", S(t)).Acao);
        }
    }

    [Fact]
    public void Status_conta_os_minutos_que_faltam_arredondando_para_cima()
    {
        var v = Conectado();
        v.Avaliar("app", S(0));
        v.Avaliar("app", S(90));
        v.Avaliar("app", S(150));
        Assert.Equal("reconectando em 2 min", v.Avaliar("app", S(151)).Status);
    }

    [Fact]
    public void Voltar_ao_jogo_zera_as_tentativas()
    {
        var v = Conectado();
        v.Avaliar("app", S(0));
        v.Avaliar("app", S(90));
        v.Avaliar("app", S(150));
        Assert.Null(v.Avaliar("jogo", S(160)).Status);
        v.Avaliar("app", S(200));
        Assert.Equal(AcaoVigia.Nada, v.Avaliar("app", S(289)).Acao);
        Assert.Equal(AcaoVigia.Recarregar, v.Avaliar("app", S(290)).Acao);
    }

    [Fact]
    public void Outro_aparelho_espera_5min_e_retoma_uma_vez_so()
    {
        var v = Conectado();
        var d = v.Avaliar("aberta em outro lugar", S(10));
        Assert.Equal(AcaoVigia.Nada, d.Acao);
        Assert.Equal("aberta em outro aparelho · retomo em 5 min", d.Status);
        Assert.Equal(AcaoVigia.Nada, v.Avaliar("aberta em outro lugar", S(309)).Acao);
        Assert.Equal(AcaoVigia.Recarregar, v.Avaliar("aberta em outro lugar", S(310)).Acao);
        Assert.False(v.AguardandoClique);
    }

    [Fact]
    public void Outro_aparelho_de_novo_aguarda_o_clique_e_Retomar_libera()
    {
        var v = Conectado();
        v.Avaliar("aberta em outro lugar", S(0));
        v.Avaliar("aberta em outro lugar", S(300));
        v.Avaliar("jogo", S(330));
        var d = v.Avaliar("aberta em outro lugar", S(400));
        Assert.Equal(AcaoVigia.Nada, d.Acao);
        Assert.Equal("aberta em outro aparelho", d.Status);
        Assert.True(v.AguardandoClique);
        Assert.Equal(AcaoVigia.Nada, v.Avaliar("aberta em outro lugar", S(4000)).Acao);
        v.Retomar();
        Assert.False(v.AguardandoClique);
        v.Avaliar("jogo", S(4010));
        v.Avaliar("aberta em outro lugar", S(4020));
        Assert.Equal(AcaoVigia.Recarregar, v.Avaliar("aberta em outro lugar", S(4320)).Acao);
    }

    [Fact]
    public void Aviso_do_jogo_nunca_recarrega()
    {
        var v = Conectado();
        Assert.Equal(new DecisaoVigia(AcaoVigia.Nada, null), v.Avaliar("aviso do jogo: limite de contas", S(10)));
        Assert.Equal(AcaoVigia.Nada, v.Avaliar("aviso do jogo: limite de contas", S(10_000)).Acao);
    }

    [Fact]
    public void Desligado_nao_recarrega()
    {
        var v = Conectado();
        v.Ligado = false;
        v.Avaliar("app", S(0));
        Assert.Equal(new DecisaoVigia(AcaoVigia.Nada, null), v.Avaliar("app", S(1000)));
        Assert.Equal(AcaoVigia.Nada, v.Avaliar("aberta em outro lugar", S(2000)).Acao);
        Assert.Equal(AcaoVigia.Nada, v.Avaliar("aberta em outro lugar", S(3000)).Acao);
    }

    [Theory]
    [InlineData("login")]
    [InlineData("confirmar-email")]
    [InlineData("escolher-nick")]
    public void Tela_que_espera_a_pessoa_nao_recarrega(string estado)
    {
        var v = Conectado();
        v.Avaliar(estado, S(0));
        Assert.Equal(new DecisaoVigia(AcaoVigia.Nada, null), v.Avaliar(estado, S(1000)));
    }
}
