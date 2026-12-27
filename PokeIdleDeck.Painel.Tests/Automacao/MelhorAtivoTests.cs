using System.Text.Json.Nodes;
using PokeIdleDeck.Painel.Automacao;
using PokeIdleDeck.Painel.Dominio;
using PokeIdleDeck.Painel.Registro;
using static PokeIdleDeck.Painel.Tests.Automacao.FakesAutomacao;

namespace PokeIdleDeck.Painel.Tests.Automacao;

public class MelhorAtivoTests
{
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
}
