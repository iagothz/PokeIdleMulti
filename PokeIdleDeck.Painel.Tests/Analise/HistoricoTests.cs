using PokeIdleDeck.Painel.Analise;
using PokeIdleDeck.Painel.Dominio.Sessao;
using static PokeIdleDeck.Painel.Tests.Analise.Dados;

namespace PokeIdleDeck.Painel.Tests.Analise;

public class HistoricoTests
{
    private const long Hora = 3_600_000;

    private static Sessao NovaSessao(string slug, long inicio, Action<Sessao>? extra = null)
    {
        var s = Sessao.NovaSessao(slug, slug.ToUpperInvariant(), inicio);
        s.MsAtivo = Hora;
        s.XpPokemon = 1000;
        s.Gold = 500;
        s.Pocoes = new Dictionary<string, int> { ["11"] = 1 };
        s.Aberta = false;
        extra?.Invoke(s);
        return s;
    }

    private static void Perto(double esperado, double atual, int casas = 6) =>
        Assert.True(Math.Abs(esperado - atual) < Math.Pow(10, -casas) / 2, $"esperado {esperado}, veio {atual}");

    private static readonly Sessao[] Sessoes =
    [
        NovaSessao("a", 1000),
        NovaSessao("b", 3000, s => s.Desmaios = 2),
        NovaSessao("a", 2000, s => { s.MsAtivo = 2 * Hora; s.XpPokemon = 4000; }),
    ];

    [Fact]
    public void Lista_da_mais_recente_para_a_mais_antiga_com_taxas_por_hora()
    {
        var h = Historico.Montar(Sessoes, PrecosTeste);
        Assert.Equal(["b-3000", "a-2000", "a-1000"], h.Linhas.Select(l => l.Id));
        var l0 = h.Linhas[0];
        Assert.Equal(("B", Hora, 1000d, 400d, 2), (l0.HuntNome, l0.MsAtivo, l0.XpPokemonH, l0.LucroH, l0.Desmaios));
        Assert.Equal([new HuntDoHistorico("a", "A"), new HuntDoHistorico("b", "B")], h.Hunts);
    }

    [Fact]
    public void Marca_as_sessoes_com_shiny_avistado_ou_capturado()
    {
        var h = Historico.Montar(
            [
                NovaSessao("e", 3000, s => { s.ShiniesVistos = 4; s.Shinies = 1; }),
                NovaSessao("f", 2000, s => s.ShiniesVistos = 2),
                NovaSessao("g", 1000),
            ], PrecosTeste);
        Assert.Equal([ShinyNaSessao.Capturado, ShinyNaSessao.Avistado, (ShinyNaSessao?)null], h.Linhas.Select(l => l.Shiny));
    }

    [Fact]
    public void Mostra_os_bonus_o_xp_cru_e_o_dia_sazonal()
    {
        var h = Historico.Montar(
            [
                NovaSessao("c", 5000, s =>
                {
                    s.XpPokemon = 1650;
                    s.Bonus = new BonusDaSessao(1.65, 1.65, 5, ["VIP ×1,5", "evento de XP +10%"]);
                    s.Sazonal = new SazonalDaSessao("DARK", false);
                }),
                NovaSessao("d", 4000),
            ], PrecosTeste);
        Assert.Equal(["VIP ×1,5", "evento de XP +10%"], h.Linhas[0].Bonus!);
        Assert.Equal("DARK", h.Linhas[0].TipoSazonal);
        Perto(1000, h.Linhas[0].XpCruH!.Value);
        Assert.Equal((null, null, null), (h.Linhas[1].Bonus, h.Linhas[1].XpCruH, h.Linhas[1].TipoSazonal));
    }

    [Fact]
    public void Filtra_por_hunt_e_resume_o_total_do_filtro()
    {
        var h = Historico.Montar(Sessoes, PrecosTeste, "a");
        Assert.Equal(["a-2000", "a-1000"], h.Linhas.Select(l => l.Id));
        Assert.Equal((2, 3 * Hora), (h.Resumo!.Sessoes, h.Resumo.MsAtivo));
        Perto(5000d / 3, h.Resumo.XpPokemonH);
        Perto((1000 - 200) / 3d, h.Resumo.LucroH);
    }

    [Fact]
    public void Sem_sessoes_nao_tem_resumo_pagina_as_linhas_e_informa_o_total()
    {
        var vazio = Historico.Montar([], PrecosTeste);
        Assert.Equal((0, 0, (ResumoHistorico?)null, 0), (vazio.Linhas.Count, vazio.Hunts.Count, vazio.Resumo, vazio.Total));
        var muitas = Enumerable.Range(0, Historico.Limite + 5).Select(i => NovaSessao("a", i)).ToList();
        var h = Historico.Montar(muitas, PrecosTeste);
        Assert.Equal(Historico.Limite, h.Linhas.Count);
        Assert.Equal(Historico.Limite + 5, h.Total);
        Assert.Equal(Historico.Limite + 5, h.Resumo!.Sessoes);
        Assert.Equal(Historico.Limite + 5, Historico.Montar(muitas, PrecosTeste, null, 1_000).Linhas.Count);
    }
}
