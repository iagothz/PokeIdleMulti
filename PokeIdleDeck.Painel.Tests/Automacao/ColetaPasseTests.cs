using PokeIdleDeck.Painel.Automacao;
using PokeIdleDeck.Painel.Dominio;
using static PokeIdleDeck.Painel.Tests.Automacao.FakesAutomacao;

namespace PokeIdleDeck.Painel.Tests.Automacao;

public class ColetaPasseTests
{
    private EstadoPasse? _passe = new(100, 7, false, false, false);
    private ModoAutomacao _modo = ModoAutomacao.Automatico;

    private ColetaPasse Nova(ContextoFalso c) => new(c, () => _passe, () => _modo);

    [Fact]
    public void Coleta_uma_vez_e_repete_so_depois_de_10_min()
    {
        var c = new ContextoFalso();
        var m = Nova(c);
        m.Tique();
        m.Tique();
        Assert.Equal(new[] { """{"t":"passe.resgatar"}""" }, c.Json());
        Assert.Equal(OrigensAutomacao.Passe, c.Enviados[0].Origem);
        c.AgoraMs = ColetaPasse.RepetirMs - 1;
        m.Tique();
        Assert.Single(c.Enviados);
        c.AgoraMs = ColetaPasse.RepetirMs;
        m.Tique();
        Assert.Equal(2, c.Enviados.Count);
    }

    [Fact]
    public void Dia_novo_ou_vip_pendente_nao_espera_os_10_min()
    {
        var c = new ContextoFalso();
        var m = Nova(c);
        m.Tique();
        _passe = new EstadoPasse(100, 7, true, false, true);
        m.Tique();
        _passe = new EstadoPasse(101, 8, false, false, false);
        m.Tique();
        Assert.Equal(3, c.Enviados.Count);
    }

    [Fact]
    public void Passar_para_o_automatico_depois_de_simular_envia_na_hora()
    {
        _modo = ModoAutomacao.Recomendar;
        var c = new ContextoFalso();
        var m = Nova(c);
        m.Tique();
        _modo = ModoAutomacao.Automatico;
        m.Tique();
        Assert.Equal(2, c.Enviados.Count);
    }

    [Fact]
    public void Nao_coleta_ja_coletado_sem_dados_ou_abaixo_do_nivel_10()
    {
        var c = new ContextoFalso();
        _passe = new EstadoPasse(100, 7, true, false, false);
        Nova(c).Tique();
        _passe = null;
        Nova(c).Tique();
        _passe = new EstadoPasse(100, 1, false, false, false);
        c.JogadorAtual = JogadorDe(level: 9);
        Nova(c).Tique();
        c.JogadorAtual = JogadorDe(level: null);
        Nova(c).Tique();
        Assert.Empty(c.Enviados);
    }

    [Fact]
    public void Segurado_espera_1_min_para_pedir_de_novo()
    {
        var c = new ContextoFalso { Aceitar = false };
        var m = Nova(c);
        m.Tique();
        c.Aceitar = true;
        c.AgoraMs = ColetaPasse.SeguradoMs - 1;
        m.Tique();
        Assert.Empty(c.Enviados);
        c.AgoraMs = ColetaPasse.SeguradoMs;
        m.Tique();
        Assert.Single(c.Enviados);
    }

    [Fact]
    public void Relogio_que_volta_no_tempo_nao_prende_a_espera()
    {
        var c = new ContextoFalso { AgoraMs = 5 * 3_600_000 };
        var m = Nova(c);
        m.Tique();
        c.AgoraMs = 3_600_000;
        m.Tique();
        Assert.Equal(2, c.Enviados.Count);
    }
}
