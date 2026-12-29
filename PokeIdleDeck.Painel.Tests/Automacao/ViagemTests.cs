using PokeIdleDeck.Painel.Automacao;
using static PokeIdleDeck.Painel.Tests.Automacao.FakesAutomacao;

namespace PokeIdleDeck.Painel.Tests.Automacao;

public class ViagemTests
{
    private const string PedidoB = """{"t":"hunt.select","slug":"b"}""";

    [Fact]
    public void Um_clique_envia_um_pedido_so_mesmo_que_o_jogo_demore()
    {
        var c = new ContextoFalso(JogadorDe(huntSlug: "a"));
        var v = new Viagem(c);
        v.Iniciar("b");
        for (var i = 1; i <= 30; i++)
        {
            c.AgoraMs = i * 1000;
            v.Tique();
        }
        Assert.Equal([PedidoB], c.Json());
        Assert.Equal(OrigensAutomacao.Usuario, c.Enviados[0].Origem);
        c.JogadorAtual = JogadorDe(huntSlug: "b");
        v.Tique();
        Assert.Null(v.Status);
        Assert.Equal(("b", FimViagem.Chegou), (v.Ultimo!.Alvo, v.Ultimo.Fim));
    }

    [Fact]
    public void Clique_duplo_na_mesma_hunt_vale_por_um_e_outro_clique_depois_envia_de_novo()
    {
        var c = new ContextoFalso(JogadorDe(huntSlug: "a"));
        var v = new Viagem(c);
        v.Iniciar("b");
        c.AgoraMs = Viagem.CliqueRepetidoMs - 1;
        v.Iniciar("b");
        Assert.Single(c.Enviados);
        c.AgoraMs = Viagem.CliqueRepetidoMs;
        v.Iniciar("b");
        Assert.Equal([PedidoB, PedidoB], c.Json());
    }

    [Fact]
    public void Pedido_que_nao_sai_encerra_na_hora_e_nao_tenta_de_novo()
    {
        var c = new ContextoFalso(JogadorDe(huntSlug: "a")) { Aceitar = false };
        var v = new Viagem(c);
        v.Iniciar("b");
        Assert.Null(v.Status);
        Assert.Equal(FimViagem.NaoEnviada, v.Ultimo!.Fim);
        c.Aceitar = true;
        c.AgoraMs = 5_000;
        v.Tique();
        Assert.Empty(c.Enviados);
    }

    [Fact]
    public void Quem_ja_esta_na_hunt_nao_envia_nada()
    {
        var c = new ContextoFalso(JogadorDe(huntSlug: "b"));
        var v = new Viagem(c);
        v.Iniciar("b");
        Assert.Empty(c.Enviados);
        Assert.Equal(FimViagem.Chegou, v.Ultimo!.Fim);
    }

    [Fact]
    public void Para_no_tempo_maximo_ao_cancelar_e_na_troca_manual()
    {
        var c = new ContextoFalso(JogadorDe(huntSlug: "a"));
        var v = new Viagem(c, 3000);
        v.Iniciar("b");
        c.AgoraMs = 3000;
        v.Tique();
        Assert.Equal(FimViagem.TempoEsgotado, v.Ultimo!.Fim);
        v.Iniciar("b");
        v.Cancelar();
        Assert.Equal(FimViagem.Cancelada, v.Ultimo!.Fim);
        v.Iniciar("b");
        c.JogadorAtual = JogadorDe(huntSlug: "z");
        v.Tique();
        Assert.Equal(FimViagem.TrocaManual, v.Ultimo!.Fim);
    }

    [Fact]
    public void Nao_considera_chegada_enquanto_esta_no_centro_e_troca_o_alvo_ao_reiniciar()
    {
        var c = new ContextoFalso(JogadorDe(huntSlug: "b", noCentro: true));
        var v = new Viagem(c);
        v.Iniciar("b");
        Assert.Equal("b", v.Status!.Alvo);
        v.Iniciar("c");
        Assert.Equal("c", v.Status!.Alvo);
    }
}
