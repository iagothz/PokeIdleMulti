using PokeIdleDeck.Painel.Automacao;
using PokeIdleDeck.Painel.Dominio;
using static PokeIdleDeck.Painel.Tests.Automacao.FakesAutomacao;

namespace PokeIdleDeck.Painel.Tests.Automacao;

public class CuraTests
{
    private static readonly Dictionary<long, InfoItem> Itens = new()
    {
        [10] = new("heal", 300),
        [11] = new("heal", 100),
        [12] = new("heal", null),
        [20] = new("revive", 500),
        [30] = new("ball", 10),
    };

    private static InfoItem? Item(long id) => Itens.TryGetValue(id, out var i) ? i : null;

    private static Dictionary<string, long> Estoque(params (long Id, long Qtd)[] itens) =>
        itens.ToDictionary(i => i.Id.ToString(System.Globalization.CultureInfo.InvariantCulture), i => i.Qtd);

    private PreferenciasAutomacao _p = PreferenciasAutomacao.Padrao with
    {
        Modo = ModoAutomacao.Automatico,
        Cura = new PreferenciasCura(true, 40, true),
        Reposicao = new PreferenciasReposicao(true, 0, new[] { new RegraReposicao(KindCompra.Item, 11, 5, 50) }),
    };

    private readonly List<string> _recuos = new();

    private bool _liberada = true;

    private Cura Nova(ContextoFalso c) => new(c, () => _p, Item, _recuos.Add, () => _liberada);

    [Fact]
    public void Ids_ordena_pela_mais_barata_e_ignora_estoque_zero_e_outras_categorias()
    {
        var j = JogadorDe(itens: Estoque((10, 3), (11, 2), (12, 1), (20, 0), (30, 9), (99, 4)));
        Assert.Equal(new long[] { 11, 10, 12 }, Cura.Ids(j, "heal", Item));
        Assert.Empty(Cura.Ids(j, "revive", Item));
    }

    [Fact]
    public void Desejada_muda_so_os_campos_de_cura_e_preserva_as_bolas()
    {
        var atual = Auto("""{"autoBallAteCapturar":true,"ballIds":[4],"autoBall":true}""");
        var j = JogadorDe(itens: Estoque((10, 3), (20, 1)), automacao: atual);
        var d = Cura.Desejada(atual, j, new PreferenciasCura(true, 40, true), Item);
        Assert.True(d.AutoBallAteCapturar);
        Assert.Equal(new long[] { 4 }, d.BallIds);
        Assert.True(d.AutoBall);
        Assert.True(d.AutoPotion);
        Assert.Equal(new long[] { 10 }, d.PotionIds);
        Assert.Equal(0.4, d.HpLimiar!.Value, 3);
        Assert.True(d.AutoVoltarHunt);
        Assert.True(d.AutoRevive);
        Assert.Equal(new long[] { 20 }, d.ReviveIds);
    }

    [Fact]
    public void Tique_envia_auto_set_quando_diverge_e_nao_repete_antes_de_60s()
    {
        var c = new ContextoFalso(JogadorDe(itens: Estoque((10, 3))));
        var cura = Nova(c);
        cura.Tique();
        var (comando, origem) = Assert.Single(c.Enviados);
        Assert.Equal("auto.set", comando.T);
        Assert.Equal(OrigensAutomacao.Cura, origem);
        Assert.Contains("\"hpLimiar\":0.4", comando.ParaJson());
        c.AgoraMs = Cura.IntervaloMs - 1;
        cura.Tique();
        Assert.Single(c.Enviados);
        c.AgoraMs = Cura.IntervaloMs;
        cura.Tique();
        Assert.Equal(2, c.Enviados.Count);
    }

    [Fact]
    public void Tique_nao_envia_quando_o_jogo_ja_esta_igual()
    {
        var atual = Auto("""{"autoPotion":true,"potionIds":[11,10],"hpLimiar":0.4,"autoVoltarHunt":true,"autoRevive":true,"reviveIds":[20]}""");
        var c = new ContextoFalso(JogadorDe(itens: Estoque((10, 3), (11, 1), (20, 2)), automacao: atual));
        Nova(c).Tique();
        Assert.Empty(c.Enviados);
    }

    [Theory]
    [InlineData(ModoAutomacao.Recomendar, true)]
    [InlineData(ModoAutomacao.Automatico, false)]
    public void Tique_nao_age_fora_do_automatico_ou_com_a_cura_desligada(ModoAutomacao modo, bool curaLigada)
    {
        _p = _p with { Modo = modo, Cura = _p.Cura with { Ligada = curaLigada } };
        var c = new ContextoFalso(JogadorDe(itens: Estoque()));
        Nova(c).Tique();
        Assert.Empty(c.Enviados);
        Assert.Empty(_recuos);
    }

    [Fact]
    public void Sem_pocao_e_reposicao_desligada_recua_na_hora()
    {
        _p = _p with { Reposicao = _p.Reposicao with { Ligada = false } };
        var c = new ContextoFalso(JogadorDe(itens: Estoque()));
        Nova(c).Tique();
        Assert.Equal(new[] { "Voltei para Recomendar: sem poção e sem conseguir comprar." }, _recuos);
    }

    [Fact]
    public void Sem_pocao_e_sem_regra_de_pocao_na_reposicao_recua_na_hora()
    {
        _p = _p with { Reposicao = _p.Reposicao with { Regras = new[] { new RegraReposicao(KindCompra.Item, 30, 5, 50) } } };
        var c = new ContextoFalso(JogadorDe(itens: Estoque()));
        Nova(c).Tique();
        Assert.Single(_recuos);
    }

    [Fact]
    public void Sem_pocao_com_reposicao_espera_60s_e_recua_uma_vez()
    {
        var c = new ContextoFalso(JogadorDe(itens: Estoque()));
        var cura = Nova(c);
        cura.Tique();
        c.AgoraMs = Cura.SemPocaoMs - 1;
        cura.Tique();
        Assert.Empty(_recuos);
        c.AgoraMs = Cura.SemPocaoMs;
        cura.Tique();
        Assert.Single(_recuos);
        c.AgoraMs = Cura.SemPocaoMs + 1;
        cura.Tique();
        Assert.Single(_recuos);
    }

    [Fact]
    public void Pocao_de_volta_zera_a_espera()
    {
        var c = new ContextoFalso(JogadorDe(itens: Estoque()));
        var cura = Nova(c);
        cura.Tique();
        c.AgoraMs = 30_000;
        c.JogadorAtual = JogadorDe(itens: Estoque((11, 5)));
        cura.Tique();
        c.AgoraMs = 40_000;
        c.JogadorAtual = JogadorDe(itens: Estoque());
        cura.Tique();
        c.AgoraMs = 70_000;
        cura.Tique();
        Assert.Empty(_recuos);
        c.AgoraMs = 100_000;
        cura.Tique();
        Assert.Single(_recuos);
    }

    [Fact]
    public void Revive_desmarcado_nao_mexe_no_revive_do_jogo()
    {
        var atual = Auto("""{"autoRevive":true,"reviveIds":[20]}""");
        var j = JogadorDe(itens: Estoque((10, 3), (20, 1)), automacao: atual);
        var d = Cura.Desejada(atual, j, new PreferenciasCura(true, 40, false), Item);
        Assert.True(d.AutoRevive);
        Assert.Equal(new long[] { 20 }, d.ReviveIds);
    }

    [Fact]
    public void Mesmas_pocoes_em_outra_ordem_nao_reenvia()
    {
        var atual = Auto("""{"autoPotion":true,"potionIds":[10,11],"hpLimiar":0.4,"autoVoltarHunt":true,"autoRevive":true,"reviveIds":[20]}""");
        var c = new ContextoFalso(JogadorDe(itens: Estoque((10, 3), (11, 1), (20, 2)), automacao: atual));
        Nova(c).Tique();
        Assert.Empty(c.Enviados);
    }

    [Fact]
    public void Pausada_ou_sem_conexao_nao_recua_nem_envia()
    {
        _liberada = false;
        _p = _p with { Reposicao = _p.Reposicao with { Ligada = false } };
        var c = new ContextoFalso(JogadorDe(itens: Estoque()));
        var cura = Nova(c);
        cura.Tique();
        c.AgoraMs = Cura.SemPocaoMs * 3;
        cura.Tique();
        Assert.Empty(_recuos);
        Assert.Empty(c.Enviados);
    }

    [Fact]
    public void Sem_categoria_conhecida_no_estoque_nao_recua()
    {
        _p = _p with { Reposicao = _p.Reposicao with { Ligada = false } };
        var c = new ContextoFalso(JogadorDe(itens: Estoque((77, 4), (78, 2))));
        Nova(c).Tique();
        Assert.Empty(_recuos);
    }
}
