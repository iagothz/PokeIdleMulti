using PokeIdleDeck.Painel.Automacao;
using PokeIdleDeck.Painel.Protocolo;

namespace PokeIdleDeck.Painel.Tests.Automacao;

public class GuardiaoTests
{
    private PreferenciasAutomacao _p = PreferenciasAutomacao.Padrao with { Modo = ModoAutomacao.Automatico, Viagem = true };
    private bool _conectado = true;
    private bool _naTorre;
    private long? _pausaAte;
    private long _agora = 1_000_000;

    private Guardiao Novo() => new(() => _p, () => _conectado, () => _naTorre, () => _pausaAte, () => _agora);

    private static Comando Hunt => Comando.HuntSelect("a")!;

    [Fact]
    public void Leitura_sai_mesmo_em_manual_e_pausado()
    {
        _p = _p with { Modo = ModoAutomacao.Manual };
        _pausaAte = _agora + 1000;
        _conectado = false;
        Assert.True(Novo().Avaliar(Comando.TopCatchPedir(), "top-catch").Liberado);
    }

    [Fact]
    public void Recomendar_simula_escrita()
    {
        _p = _p with { Modo = ModoAutomacao.Recomendar };
        var d = Novo().Avaliar(Hunt, OrigensAutomacao.Viagem);
        Assert.False(d.Liberado);
        Assert.Equal(RazaoBloqueio.Simulado, d.Razao);
        Assert.Equal("simulado", d.Motivo);
    }

    [Fact]
    public void Automatico_com_acao_ligada_libera()
    {
        var d = Novo().Avaliar(Hunt, OrigensAutomacao.Viagem);
        Assert.True(d.Liberado);
        Assert.Null(d.Razao);
    }

    [Fact]
    public void Pausa_no_futuro_segura_e_no_passado_libera()
    {
        var g = Novo();
        _pausaAte = _agora + 1;
        var d = g.Avaliar(Hunt, OrigensAutomacao.Viagem);
        Assert.Equal(RazaoBloqueio.Pausado, d.Razao);
        Assert.StartsWith("pausado até ", d.Motivo);
        _pausaAte = _agora;
        Assert.True(g.Avaliar(Hunt, OrigensAutomacao.Viagem).Liberado);
    }

    [Fact]
    public void Sem_conexao_segura()
    {
        _conectado = false;
        var d = Novo().Avaliar(Hunt, OrigensAutomacao.Viagem);
        Assert.Equal(RazaoBloqueio.SemConexao, d.Razao);
        Assert.Equal("sem conexão", d.Motivo);
    }

    [Fact]
    public void Torre_segura_menos_os_caidos_e_o_passe()
    {
        _naTorre = true;
        _p = _p with { BolaSemParar = true };
        var g = Novo();
        Assert.Equal(RazaoBloqueio.NaTorre, g.Avaliar(Hunt, OrigensAutomacao.Viagem).Razao);
        Assert.Equal("na Torre", g.Avaliar(Hunt, OrigensAutomacao.Viagem).Motivo);
        Assert.True(g.Avaliar(Comando.BallThrow(1, 2)!, OrigensAutomacao.Caidos).Liberado);
        _p = _p with { AutoBallDex = true };
        Assert.True(g.Avaliar(Comando.AutoSet(autoBallAteCapturar: true)!, OrigensAutomacao.AutoBallDex).Liberado);
        _p = _p with { Passe = true, Prey = true };
        Assert.True(g.Avaliar(Comando.PasseResgatar(), OrigensAutomacao.Passe).Liberado);
        Assert.Equal(RazaoBloqueio.NaTorre, g.Avaliar(Comando.PreyRoletarGratis(0, "2026-12-11")!, OrigensAutomacao.Prey).Razao);
    }

    [Fact]
    public void Origem_desconhecida_e_segurada_como_acao_desligada()
    {
        var d = Novo().Avaliar(Comando.ShopBuy("ball", 1, 3)!, "mercado");
        Assert.Equal(RazaoBloqueio.AcaoDesligada, d.Razao);
        Assert.Equal("ação desligada", d.Motivo);
    }

    [Fact]
    public void Viagem_da_rotacao_vale_pelo_interruptor_da_rotacao()
    {
        var g = Novo();
        Assert.Equal(RazaoBloqueio.AcaoDesligada, g.Avaliar(Hunt, OrigensAutomacao.Rotacao).Razao);
        _p = _p with { Viagem = false, Rotacao = _p.Rotacao with { Ligada = true } };
        Assert.True(g.Avaliar(Hunt, OrigensAutomacao.Rotacao).Liberado);
    }

    [Fact]
    public void Usuario_ignora_modo_pausa_e_acao_mas_nao_conexao_nem_torre()
    {
        _p = _p with { Modo = ModoAutomacao.Manual, Viagem = false };
        _pausaAte = _agora + 1000;
        var g = Novo();
        Assert.True(g.Avaliar(Hunt, OrigensAutomacao.Usuario).Liberado);
        _naTorre = true;
        Assert.Equal(RazaoBloqueio.NaTorre, g.Avaliar(Hunt, OrigensAutomacao.Usuario).Razao);
        _conectado = false;
        Assert.Equal(RazaoBloqueio.SemConexao, g.Avaliar(Hunt, OrigensAutomacao.Usuario).Razao);
    }

    [Theory]
    [InlineData("viagem")]
    [InlineData("rotacao")]
    [InlineData("farm")]
    [InlineData("top-catch")]
    [InlineData("caidos")]
    [InlineData("auto-ball-dex")]
    [InlineData("reposicao")]
    [InlineData("melhor-ativo")]
    [InlineData("cura")]
    public void Cada_acao_depende_do_proprio_interruptor(string origem)
    {
        var desligado = PreferenciasAutomacao.Padrao with { Viagem = false };
        var ligado = desligado with
        {
            Viagem = true,
            Rotacao = desligado.Rotacao with { Ligada = true },
            Farm = desligado.Farm with { Ligado = true },
            TopCatch = desligado.TopCatch with { Ligado = true },
            AutoBallDex = true,
            Reposicao = desligado.Reposicao with { Ligada = true },
            MelhorAtivo = true,
            Cura = desligado.Cura with { Ligada = true },
        };
        Assert.False(OrigensAutomacao.AcaoLigada(desligado, origem));
        Assert.True(OrigensAutomacao.AcaoLigada(ligado, origem));
    }

    [Fact]
    public void Recua_na_quinta_falha_seguida_e_zera()
    {
        var g = Novo();
        for (var i = 0; i < 4; i++)
            Assert.False(g.RegistrarResultado(false, MotivoRecusa.Erro));
        Assert.True(g.RegistrarResultado(false, MotivoRecusa.Timeout));
        Assert.False(g.RegistrarResultado(false, MotivoRecusa.Erro));
    }

    [Fact]
    public void Sucesso_zera_e_limite_ou_sem_conexao_nao_contam()
    {
        var g = Novo();
        for (var i = 0; i < 4; i++)
            g.RegistrarResultado(false, MotivoRecusa.Invalido);
        Assert.False(g.RegistrarResultado(false, MotivoRecusa.Limite));
        Assert.False(g.RegistrarResultado(false, MotivoRecusa.SemConexao));
        Assert.True(g.RegistrarResultado(false, MotivoRecusa.Erro));

        for (var i = 0; i < 4; i++)
            g.RegistrarResultado(false, MotivoRecusa.Erro);
        Assert.False(g.RegistrarResultado(true, null));
        Assert.False(g.RegistrarResultado(false, MotivoRecusa.Erro));
    }
}
