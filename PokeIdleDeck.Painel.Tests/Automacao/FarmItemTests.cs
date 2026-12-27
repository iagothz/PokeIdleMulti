using PokeIdleDeck.Painel.Automacao;
using static PokeIdleDeck.Painel.Tests.Automacao.FakesAutomacao;

namespace PokeIdleDeck.Painel.Tests.Automacao;

public class FarmItemTests
{
    private const long Min = 60_000;

    private sealed class Cenario
    {
        public ContextoFalso C { get; } = new(JogadorDe(huntSlug: "a", outlandTier: 101));

        public List<string> Destinos { get; } = new();

        public DestinoFarm? Alvo { get; set; }

        public bool Ocupada { get; set; }

        public FarmItem F { get; }

        public Cenario(DestinoFarm? destino, string? item = "70013")
        {
            Alvo = destino;
            F = new FarmItem(C, new OpcoesFarmItem(() => item, _ => Alvo, () => 15 * Min, Destinos.Add, () => Ocupada));
        }
    }

    [Fact]
    public void Vai_ja_para_a_melhor_hunt_do_item_e_ajusta_o_tier_da_outland()
    {
        var s = new Cenario(new DestinoFarm("outland", 140));
        s.F.Tique();
        Assert.Equal(new[] { "outland" }, s.Destinos);
        Assert.Equal(new[] { """{"t":"outland.tier","tier":140}""" }, s.C.Json());
    }

    [Fact]
    public void Reavalia_no_intervalo_e_nao_repete_enquanto_esta_no_lugar_certo()
    {
        var s = new Cenario(new DestinoFarm("a", null));
        s.F.Tique();
        Assert.Empty(s.Destinos);
        s.Alvo = new DestinoFarm("b", null);
        s.C.AgoraMs = 14 * Min;
        s.F.Tique();
        Assert.Empty(s.Destinos);
        s.C.AgoraMs = 15 * Min;
        s.F.Tique();
        Assert.Equal(new[] { "b" }, s.Destinos);
    }

    [Fact]
    public void Reavalia_na_hora_quando_o_item_muda_e_espera_a_viagem_terminar()
    {
        var item = "1";
        var c = new ContextoFalso(JogadorDe(huntSlug: "a"));
        var destinos = new List<string>();
        var ocupada = true;
        var f = new FarmItem(c, new OpcoesFarmItem(() => item, i => new DestinoFarm("h" + i, null), () => 15 * Min, destinos.Add, () => ocupada));
        f.Tique();
        Assert.Empty(destinos);
        ocupada = false;
        f.Tique();
        Assert.Equal(new[] { "h1" }, destinos);
        item = "2";
        f.Tique();
        Assert.Equal(new[] { "h1", "h2" }, destinos);
    }

    [Fact]
    public void Sem_hunt_para_o_item_avisa_uma_vez_e_nao_viaja()
    {
        var s = new Cenario(null);
        s.F.Tique();
        s.C.AgoraMs = 15 * Min;
        s.F.Tique();
        Assert.Empty(s.Destinos);
        Assert.Single(s.C.Memoria.Linhas, l => l.Msg.Contains("Nenhuma hunt liberada"));
    }
}
