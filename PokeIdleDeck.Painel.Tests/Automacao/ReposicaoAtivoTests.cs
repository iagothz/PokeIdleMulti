using System.Text.Json.Nodes;
using PokeIdleDeck.Painel.Automacao;
using PokeIdleDeck.Painel.Dominio;
using PokeIdleDeck.Painel.Registro;
using static PokeIdleDeck.Painel.Tests.Automacao.FakesAutomacao;

namespace PokeIdleDeck.Painel.Tests.Automacao;

public class ReposicaoAtivoTests
{
    private static (ContextoFalso C, Reposicao R) Preparar(Jogador j, double reserva = 0)
    {
        var c = new ContextoFalso(j);
        var regras = new[]
        {
            PreferenciasAutomacao.RegraPadrao(KindCompra.Ball, 1),
            PreferenciasAutomacao.RegraPadrao(KindCompra.Item, 5),
            PreferenciasAutomacao.RegraPadrao(KindCompra.Ball, 9),
        };
        double? Preco(KindCompra k, long id) => (k, id) switch
        {
            (KindCompra.Ball, 1) => 100,
            (KindCompra.Item, 5) => 50,
            _ => null,
        };
        return (c, new Reposicao(c, () => regras, () => reserva, Preco));
    }

    private static Dictionary<string, long> Q(params (string Id, long Q)[] b) => b.ToDictionary(x => x.Id, x => x.Q);

    [Fact]
    public void Compra_ate_o_alvo_quando_o_estoque_fica_abaixo_do_minimo()
    {
        var (c, r) = Preparar(JogadorDe(bolas: Q(("1", 150)), itens: Q(("5", 999))));
        Assert.Equal(new Compra(KindCompra.Ball, 1, 850, 85_000), r.Tique());
        Assert.Equal(new[] { """{"t":"shop.buy","kind":"ball","id":1,"qty":850}""" }, c.Json());
    }

    [Fact]
    public void Respeita_a_reserva_de_gold_a_espera_entre_compras_e_itens_sem_preco()
    {
        var (c, r) = Preparar(JogadorDe(gold: 30_000, bolas: Q(("1", 0)), itens: Q(("5", 300))), 10_000);
        Assert.Equal(200, r.Tique()?.Qty);
        Assert.Null(r.Tique());
        c.AgoraMs = 30_000;
        Assert.Equal(200, r.Tique()?.Qty);
        var (pc, pr) = Preparar(JogadorDe(gold: 40, bolas: Q(("1", 0))));
        Assert.Null(pr.Tique());
        Assert.Equal(3, pc.Memoria.Linhas.Count(l => l.Nivel == NivelLog.Warn));
    }

    [Fact]
    public void Troca_uma_vez_ao_entrar_na_hunt_e_respeita_a_espera()
    {
        var c = new ContextoFalso(JogadorDe(huntSlug: "a", activeId: "1"));
        var m = new MelhorAtivo(c, slug => slug == "a" ? "2" : "1");
        Assert.Equal("2", m.Tique());
        Assert.Null(m.Tique());
        c.JogadorAtual = JogadorDe(huntSlug: "a", activeId: "2");
        c.AgoraMs = 5000;
        Assert.Null(m.Tique());
        c.JogadorAtual = JogadorDe(huntSlug: "b", activeId: "2");
        Assert.Equal("1", m.Tique());
        Assert.Equal(new[] { """{"t":"team.active","pokemonId":"2"}""", """{"t":"team.active","pokemonId":"1"}""" }, c.Json());
    }

    [Fact]
    public void Nao_troca_no_centro_nem_quando_o_melhor_ja_e_o_ativo()
    {
        var c = new ContextoFalso(JogadorDe(noCentro: true));
        Assert.Null(new MelhorAtivo(c, _ => "2").Tique());
        var c2 = new ContextoFalso(JogadorDe(activeId: "2"));
        Assert.Null(new MelhorAtivo(c2, _ => "2").Tique());
    }

    [Fact]
    public void Lista_bolas_e_itens_de_cura_revive_com_preco_com_o_estoque_do_jogador()
    {
        var estado = new EstadoJogo(new LogMemoria());
        estado.AplicarMensagem(JsonNode.Parse("""
            {"t":"welcome","estado":{"cheio":true,"nick":"a","balls":{"2":7},"items":{"11":3}},
             "catalogoBolas":[{"id":1,"name":"Poke Ball","priceGold":50},{"id":2,"name":"Great Ball","priceGold":300},
               {"id":3,"name":"Master","priceGold":0},{"id":4,"name":"Premium","priceGold":10,"compravel":false}],
             "itensNossos":[{"id":11,"name":"Potion","category":"heal","npcPrice":20}]}
            """));
        var catalogo = new CatalogoItens();
        catalogo.Adicionar(new[]
        {
            new Item(11, "Potion dup", "heal", 99),
            new Item(12, "Revive", "revive", 500),
            new Item(13, "Pedra", "stone", 5),
        });
        var lista = ItensCompraveis.De(estado, catalogo);
        Assert.Equal(new[] { "Ball:1:50:0", "Ball:2:300:7", "Item:11:20:3", "Item:12:500:0" },
            lista.Select(i => $"{i.Kind}:{i.Id}:{i.Preco}:{i.Estoque}"));
    }

    [Fact]
    public void Alvo_alto_compra_no_maximo_o_que_o_jogo_aceita_por_vez()
    {
        var c = new ContextoFalso(JogadorDe(gold: 1e12, bolas: Q(("1", 0))));
        var regra = PreferenciasAutomacao.RegraPadrao(KindCompra.Ball, 1) with { Minimo = 100, Alvo = 1_000_000 };
        var r = new Reposicao(c, () => new[] { regra }, () => 0, (_, _) => 100);
        Assert.Equal(Reposicao.MaximoPorCompra, r.Tique()?.Qty);
        Assert.Equal(new[] { """{"t":"shop.buy","kind":"ball","id":1,"qty":10000}""" }, c.Json());
    }
}
