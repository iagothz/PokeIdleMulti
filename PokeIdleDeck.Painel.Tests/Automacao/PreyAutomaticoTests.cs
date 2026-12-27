using PokeIdleDeck.Painel.Automacao;
using PokeIdleDeck.Painel.Dominio;

namespace PokeIdleDeck.Painel.Tests.Automacao;

public class PreyAutomaticoTests
{
    private static readonly Hunt A = new("a", "Campo A", 10, null, null, [new(1, 1), new(4, 3)]);
    private static readonly Hunt B = new("b", "Campo B", 20, null, null, [new(7, 1)]);
    private static readonly Hunt C = new("c", "Campo C", 30, null, null, [new(9, 1)]);

    private PreyDoDia? _prey;
    private Hunt? _atual = A;
    private IReadOnlyList<Hunt> _melhores = [C, B];
    private bool _viajando;
    private ModoAutomacao _modo = ModoAutomacao.Automatico;

    private static CartelaPrey Lista(int[] ids, int? pk = null, int roletadas = 0) => new(ids, pk, "captura", 2, roletadas);

    private static PreyDoDia Dia(int liberadas, params CartelaPrey?[] cartelas) => new("2026-12-11", [cartelas.ElementAtOrDefault(0), cartelas.ElementAtOrDefault(1)], liberadas);

    private PreyAutomatico Novo(ContextoFalso c) => new(c, new OpcoesPrey(() => _prey, () => _atual, () => _melhores, () => _viajando, () => _modo));

    private IReadOnlyList<string> UmTique()
    {
        var c = new ContextoFalso();
        Novo(c).Tique();
        return c.Json();
    }

    [Fact]
    public void Faz_a_roleta_gratis_da_cartela_vazia()
    {
        _prey = Dia(1);
        Assert.Equal(new[] { """{"t":"prey.roletar","cartela":0,"categoria":"tudo","dia":"2026-12-11","n":0}""" }, UmTique());
    }

    [Fact]
    public void Escolhe_o_mais_comum_da_hunt_atual_antes_do_ranking()
    {
        _prey = Dia(1, Lista([9, 1, 4]));
        Assert.Equal(new[] { """{"t":"prey.escolher","cartela":0,"dia":"2026-12-11","pk":4}""" }, UmTique());
    }

    [Fact]
    public void Sem_nenhum_na_hunt_atual_usa_a_melhor_do_ranking_que_tenha()
    {
        _prey = Dia(1, Lista([7, 50]));
        Assert.Contains("\"pk\":7", Assert.Single(UmTique()));
        _atual = null;
        _prey = Dia(1, Lista([7, 9]));
        Assert.Contains("\"pk\":9", Assert.Single(UmTique()));
    }

    [Fact]
    public void Sem_nenhum_nas_melhores_nao_escolhe_e_explica()
    {
        _prey = Dia(1, Lista([50, 51]));
        var c = new ContextoFalso();
        var m = Novo(c);
        m.Tique();
        Assert.Empty(c.Enviados);
        Assert.Equal(PreyAutomatico.MotivoNenhumServe, m.Motivo(0));
    }

    [Fact]
    public void Olha_so_as_10_primeiras_hunts()
    {
        _prey = Dia(1, Lista([7]));
        _melhores = [.. Enumerable.Repeat(C, 10), B];
        Assert.Empty(UmTique());
    }

    [Fact]
    public void Nao_mexe_em_cartela_pronta_roletada_pelo_jogador_ou_bloqueada()
    {
        _prey = Dia(2, Lista([4], pk: 4), Lista([4], roletadas: 1));
        Assert.Empty(UmTique());
        _prey = Dia(1, Lista([4], pk: 4), null);
        Assert.Empty(UmTique());
    }

    [Fact]
    public void Cartela_sem_opcao_nao_impede_a_outra()
    {
        _prey = Dia(2, Lista([50]), null);
        Assert.Contains("\"cartela\":1", Assert.Single(UmTique()));
    }

    [Fact]
    public void Espera_a_viagem_e_o_ranking_para_escolher()
    {
        _prey = Dia(1, Lista([4]));
        _viajando = true;
        Assert.Empty(UmTique());
        _viajando = false;
        _prey = Dia(1, Lista([7]));
        _melhores = [];
        var c = new ContextoFalso();
        var m = Novo(c);
        m.Tique();
        Assert.Empty(c.Enviados);
        Assert.Equal(PreyAutomatico.MotivoSemRanking, m.Motivo(0));
    }

    [Fact]
    public void Nao_repete_o_mesmo_pedido_antes_de_10_min_e_segue_para_a_outra_cartela()
    {
        _prey = Dia(2);
        var c = new ContextoFalso();
        var m = Novo(c);
        m.Tique();
        m.Tique();
        Assert.Single(c.Enviados);
        c.AgoraMs = PreyAutomatico.EntreEnviosMs;
        m.Tique();
        Assert.Contains("\"cartela\":1", c.Json()[1]);
        c.AgoraMs = PreyAutomatico.EntreEnviosMs * 2;
        m.Tique();
        Assert.Equal(2, c.Enviados.Count);
        c.AgoraMs = PreyAutomatico.RepetirMs;
        m.Tique();
        Assert.Contains("\"cartela\":0", c.Json()[2]);
    }

    [Fact]
    public void Segurado_espera_1_min()
    {
        _prey = Dia(1);
        var c = new ContextoFalso { Aceitar = false };
        var m = Novo(c);
        m.Tique();
        c.Aceitar = true;
        m.Tique();
        Assert.Empty(c.Enviados);
        c.AgoraMs = PreyAutomatico.SeguradoMs;
        m.Tique();
        Assert.Single(c.Enviados);
    }

    [Fact]
    public void Passar_para_o_automatico_depois_de_simular_envia_na_hora()
    {
        _prey = Dia(1);
        _modo = ModoAutomacao.Recomendar;
        var c = new ContextoFalso();
        var m = Novo(c);
        m.Tique();
        _modo = ModoAutomacao.Automatico;
        m.Tique();
        Assert.Equal(2, c.Enviados.Count);
    }

    [Fact]
    public void Sem_dados_nao_faz_nada()
    {
        _prey = null;
        Assert.Empty(UmTique());
    }

    [Fact]
    public void Relogio_que_volta_no_tempo_nao_prende_o_envio()
    {
        _prey = Dia(1);
        var c = new ContextoFalso { AgoraMs = 5 * 3_600_000 };
        var m = Novo(c);
        m.Tique();
        c.AgoraMs = 3_600_000;
        m.Tique();
        Assert.Equal(2, c.Enviados.Count);
    }
}
