using PokeIdleDeck.Painel.Analise;
using PokeIdleDeck.Painel.Dominio;
using static PokeIdleDeck.Painel.Tests.Analise.Dados;
using Modelo = PokeIdleDeck.Painel.Dominio.Sessao.Sessao;

namespace PokeIdleDeck.Painel.Tests.Analise;

public class FormulasTiposTaxasTests
{
    [Fact]
    public void Reproduz_os_valores_observados_no_nivel_1()
    {
        Assert.Equal(8, FormulasJogo.XpDoNivel(1));
        Assert.Equal(36, FormulasJogo.OuroPorKillDoNivel(1));
        Assert.Equal(41, FormulasJogo.AlvoRendaPorKill(1));
        Assert.Equal(41, FormulasJogo.OuroPorAbate(1));
        Assert.Equal((8d, 41d), FormulasJogo.MediaPorAbate(Bellsprout));
    }

    [Fact]
    public void Cobre_faixas_altas_e_bonus_de_loot()
    {
        Assert.Equal(13508, FormulasJogo.XpDoNivel(150));
        Assert.True(FormulasJogo.XpDoNivel(300) > FormulasJogo.XpDoNivel(150));
        Assert.Equal(6000, FormulasJogo.OuroPorKillDoNivel(5000));
        Assert.Equal(FormulasJogo.OuroPorKillDoNivel(25_000), FormulasJogo.OuroPorKillDoNivel(10_000_000));
        Assert.True(FormulasJogo.AlvoRendaPorKill(50_000) > FormulasJogo.AlvoRendaPorKill(25_000));
        Assert.Equal(46, FormulasJogo.OuroPorAbate(1, 100));
        Assert.Equal(36, FormulasJogo.OuroPorKillDoNivel(0));
    }

    [Fact]
    public void Estima_abates_por_hora_pela_composicao_da_hunt()
    {
        Assert.Equal(3 / ((3 * 3500 + 2600) / 1000.0) * 3600, FormulasJogo.AbatesPorHoraTeorico(Bellsprout), 6);
        Assert.True(FormulasJogo.AbatesPorHoraTeorico(Bellsprout with { Especies = [] }) > 0);
        Assert.Equal(16 / ((16 * 3500 + 2600) / 1000.0) * 3600, FormulasJogo.AbatesPorHoraTeorico(Bellsprout with { Especies = [new EspecieHunt(1, 100)] }), 6);
    }

    [Fact]
    public void Aplica_a_tabela_do_servidor_a_diagonal_e_tipos_duplos()
    {
        Assert.Equal(2, Tipos.Efetividade("FIRE", ["GRASS", "POISON"], Tabela));
        Assert.Equal(4, Tipos.Efetividade("WATER", ["ROCK", "GROUND"], Tabela));
        Assert.Equal(0.5, Tipos.Efetividade("FIRE", ["FIRE"], Tabela));
        Assert.Equal(2, Tipos.Efetividade("DRAGON", ["DRAGON"], new Dictionary<string, IReadOnlyDictionary<string, double>>()));
        Assert.Equal(0, Tipos.Efetividade("NORMAL", ["GHOST"], Tabela));
        Assert.Equal(1, Tipos.Efetividade("fire", [], Tabela));
        Assert.Equal(2, Tipos.Efetividade("FIRE", ["GRASS", "GRASS"], Tabela));
        Assert.Equal(2, Tipos.MelhorEfetividade(["NORMAL", "FIRE"], ["GRASS", "POISON"], Tabela));
        Assert.Equal(1, Tipos.MelhorEfetividade([], ["GRASS"], Tabela));
    }

    private static Modelo SessaoBase()
    {
        var s = Modelo.NovaSessao("bellsprout", "Bellsprout", 0);
        s.MsAtivo = 1_800_000;
        s.XpTreinador = 400;
        s.XpPokemon = 400;
        s.Gold = 2050;
        s.Abates = 50;
        s.Bolas["1"] = 2;
        s.Pocoes["11"] = 3;
        s.Revives["12"] = 1;
        s.Drops["3"] = new("Seed", 5);
        s.Drops["nome:X"] = new("X", 1);
        s.VendasAuto = 500;
        return s;
    }

    [Fact]
    public void Calcula_taxas_por_hora_custo_e_lucro_liquido()
    {
        var t = Taxas.De(SessaoBase(), PrecosTeste);
        Assert.Equal(new Custos(100, 300, 1000, 1400), t.Custos);
        Assert.Equal(800, t.XpPokemonH);
        Assert.Equal(4100, t.GoldH);
        Assert.Equal(100, t.AbatesH);
        Assert.Equal(100 / 60.0, t.AbatesMin, 10);
        Assert.Equal(2800, t.CustoH);
        Assert.Equal(1300, t.LucroLiquidoH);
        Assert.Equal(1000, t.VendasAutoH);
        Assert.Equal(2300, t.LucroRealH);
        Assert.Equal(28, t.CustoPorAbate);
    }

    [Fact]
    public void Usa_ritmo_minimo_de_1_minuto_e_nao_divide_por_zero()
    {
        var s = Modelo.NovaSessao("a", "a", 0);
        s.Gold = 10;
        var t = Taxas.De(s, PrecosTeste);
        Assert.Equal(600, t.GoldH);
        Assert.Equal(0, t.CustoPorAbate);
        Assert.Equal(0, Taxas.CustosDe(new Dictionary<string, int> { ["9"] = 1 }, new Dictionary<string, int>(), new Dictionary<string, int>(), new Precos(_ => double.NaN, _ => 0)).Total);
    }

    [Fact]
    public void Agrega_sessoes_somando_contadores_e_drops()
    {
        var a = SessaoBase();
        var b = SessaoBase();
        b.Id = "b";
        b.Drops = new() { ["3"] = new(null, 1) };
        var total = Taxas.Agregar([a, b]);
        Assert.Equal((2, 3_600_000L, 100), (total.Sessoes, total.MsAtivo, total.Abates));
        Assert.Equal(4, total.Bolas["1"]);
        Assert.Equal(6, total.Pocoes["11"]);
        Assert.Equal(new DropSessaoAgregado("Seed", 6), total.Drops["3"]);
        var c = SessaoBase();
        c.Drops = new() { ["7"] = new(null, 2) };
        Assert.Equal(new DropSessaoAgregado(null, 2), Taxas.Agregar([c]).Drops["7"]);
    }

    [Fact]
    public void Calcula_mediana()
    {
        Assert.Null(Taxas.Mediana([]));
        Assert.Equal(2, Taxas.Mediana([3, 1, 2]));
        Assert.Equal(2.5, Taxas.Mediana([4, 1, 2, 3]));
    }
}
