using PokeIdleDeck.Painel.Automacao;
using PokeIdleDeck.Painel.Dominio;
using PokeIdleDeck.Painel.Protocolo;
using static PokeIdleDeck.Painel.Tests.Automacao.FakesAutomacao;

namespace PokeIdleDeck.Painel.Tests.Automacao;

public class ServicoAutomacaoTests
{
    private sealed class Cenario
    {
        public List<Comando> Postados { get; } = new();

        public long Agora { get; set; }

        public ServicoAutomacao S { get; }

        public Jogador? Jogador { get; set; }

        public Cenario(Jogador? j = null)
        {
            Jogador = j ?? JogadorDe();
            S = new ServicoAutomacao(new DependenciasAutomacao(
                () => Jogador,
                (_, c) => { Postados.Add(c); return SituacaoComando.Enviado; },
                () => Agora,
                new LogMemoria(),
                Passe: () => new EstadoPasse(1, 1, false, false, false),
                Prey: () => new PreyDoDia("2026-12-11", [new([4, 7], 4, "captura", 2, 0), null], 2),
                NomeEspecie: id => id == 4 ? "Charmander" : null));
        }

        public void Tiques(int n)
        {
            for (var i = 0; i < n; i++)
            {
                Agora += 1_000;
                S.Tique();
            }
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Sem_clique_nada_e_enviado_com_passe_e_prey_pendentes(bool naTorre)
    {
        var s = new Cenario(JogadorDe(naTorre: naTorre));
        s.Tiques(3_600);
        Assert.Empty(s.Postados);
        var m = s.S.Modelo();
        Assert.Empty(m.Comandos);
        Assert.Equal(naTorre, m.NaTorre);
        Assert.Equal(1, m.Passe!.Degrau);
        Assert.Equal(["Charmander", null], m.Prey!.Nomes);
    }

    [Fact]
    public void Viajar_envia_um_pedido_e_os_tiques_so_acompanham()
    {
        var s = new Cenario();
        Assert.True(s.S.Viajar("b"));
        s.Tiques(10);
        Assert.Equal(["hunt.select"], s.Postados.Select(c => c.T));
        Assert.Equal("b", s.S.Modelo().Viagem?.Alvo);
        Assert.Equal(OrigensAutomacao.Usuario, s.S.Modelo().Comandos[0].Origem);
        s.S.AoResultado(1, true, null);
        Assert.Equal(SituacaoComando.Confirmado, s.S.Modelo().Comandos[0].Situacao);
        s.S.CancelarViagem();
        Assert.Equal(FimViagem.Cancelada, s.S.Modelo().UltimaViagem?.Fim);
    }

    [Theory]
    [InlineData(MotivoRecusa.SemConexao, true)]
    [InlineData(MotivoRecusa.Limite, true)]
    [InlineData(MotivoRecusa.Timeout, false)]
    public void Pedido_recusado_encerra_a_viagem_mas_sem_resposta_espera_o_jogo(MotivoRecusa motivo, bool encerra)
    {
        var s = new Cenario();
        s.S.Viajar("b");
        s.S.AoResultado(1, false, motivo);
        Assert.Equal(encerra, s.S.Modelo().Viagem is null);
        Assert.Equal(encerra ? FimViagem.NaoEnviada : null, s.S.Modelo().UltimaViagem?.Fim);
        s.Tiques(5);
        Assert.Single(s.Postados);
    }

    [Fact]
    public void Na_torre_nao_viaja_e_entrar_nela_cancela()
    {
        var s = new Cenario(JogadorDe(naTorre: true));
        Assert.False(s.S.Viajar("b"));
        s.Jogador = JogadorDe();
        Assert.True(s.S.Viajar("b"));
        s.Jogador = JogadorDe(naTorre: true);
        s.Tiques(1);
        Assert.Null(s.S.Modelo().Viagem);
        Assert.Single(s.Postados);
    }

    [Fact]
    public void Sem_jogador_cancela_a_viagem_e_recusa_viajar()
    {
        var s = new Cenario();
        Assert.True(s.S.Viajar("b"));
        s.Jogador = null;
        s.Tiques(1);
        Assert.Null(s.S.Modelo().Viagem);
        Assert.False(s.S.Viajar("b"));
        Assert.Single(s.Postados);
    }
}
