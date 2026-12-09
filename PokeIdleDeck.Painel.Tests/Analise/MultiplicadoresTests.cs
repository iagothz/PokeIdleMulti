using PokeIdleDeck.Painel.Analise;
using PokeIdleDeck.Painel.Dominio;

namespace PokeIdleDeck.Painel.Tests.Analise;

public class MultiplicadoresTests
{
    private const long Agora = 1_000_000;
    private const long Hora = 3_600_000;
    private static readonly double Inf = double.PositiveInfinity;
    private static readonly TipoBoost[] TiposBoost = [new("xp", 2), new("pokexp", 1.5), new("loot", 1.25)];

    private static LojaBonus Loja(double? vipAte = null, params (string, double)[] boosts) => new(vipAte, boosts.ToDictionary(b => b.Item1, b => b.Item2));

    private static EntradaMultiplicadores E(long agora = Agora, TipoBoost[]? tipos = null) => new(agora, tipos ?? TiposBoost);

    private static void Neutro(Multiplicadores m)
    {
        Assert.Equal((1d, 1d, 0d), (m.XpTreinador, m.XpPokemon, m.BonusLootPct));
        Assert.Empty(m.Ativos);
        Assert.Null(m.Atrasados);
    }

    [Fact]
    public void Sem_bonus_ativos_devolve_multiplicadores_neutros() => Neutro(Multiplicadores.Calcular(E()));

    [Fact]
    public void Combina_VIP_boosts_da_loja_bonus_e_boost_da_guild_como_o_jogo()
    {
        var m = Multiplicadores.Calcular(E() with
        {
            Loja = Loja(Agora + 1, ("xp", Agora + 1), ("pokexp", Agora + 1), ("loot", Agora + 1)),
            GuildBonusPct = 10,
            GuildBoostAte = Agora + 1,
            FarmEventoPct = 5,
        });
        Assert.Equal(2 * Multiplicadores.VipMultXp * 1.1 * 1.1, m.XpTreinador, 10);
        Assert.Equal(1.5 * Multiplicadores.VipMultXp * 1.1 * 1.1, m.XpPokemon, 10);
        Assert.Equal(25 + 10 + 5, m.BonusLootPct, 10);
        Assert.Equal(
            [
                new BonusAtivo("VIP", 1.5, null, Agora + 1),
                new BonusAtivo("boost XP treinador", 2, null, Agora + 1),
                new BonusAtivo("boost XP pokémon", 1.5, null, Agora + 1),
                new BonusAtivo("guild", null, 10, null),
                new BonusAtivo("boost da guild", 1.1, null, Agora + 1),
                new BonusAtivo("boost loot", 1.25, null, Agora + 1),
                new BonusAtivo("evento de farm", null, 5, null),
            ],
            m.Ativos);
    }

    [Fact]
    public void Aplica_o_xp_do_evento_do_jogo_ate_ele_terminar()
    {
        var evento = new EventoXp(10, 20, Agora + 1);
        var m = Multiplicadores.Calcular(E() with { Loja = Loja(Agora + 1), Evento = evento });
        Assert.Equal(Multiplicadores.VipMultXp * 1.1, m.XpTreinador, 10);
        Assert.Equal(Multiplicadores.VipMultXp * 1.2, m.XpPokemon, 10);
        Assert.Contains(new BonusAtivo("evento de XP treinador", null, 10, Agora + 1), m.Ativos);
        Assert.Contains(new BonusAtivo("evento de XP pokémon", null, 20, Agora + 1), m.Ativos);
        Neutro(Multiplicadores.Calcular(E(Agora + 1) with { Evento = evento }));
        var faixas = Multiplicadores.FaixasDeBonus(E() with { Evento = evento with { Ate = Agora + Hora } });
        Assert.Equal([(1d, 1.2), (Inf, 1d)], faixas.Select(f => (f.Horas, f.XpPokemon)));
    }

    [Fact]
    public void Ignora_bonus_vencidos_e_boosts_sem_tipo_conhecido()
    {
        Neutro(Multiplicadores.Calcular(E(tipos: []) with { Loja = Loja(Agora, ("xp", Agora + 1)), GuildBoostAte = Agora - 1 }));
    }

    [Fact]
    public void Sem_bonus_devolve_uma_faixa_neutra_sem_fim()
    {
        Assert.Equal([new FaixaBonus(Inf, 1, 1)], Multiplicadores.FaixasDeBonus(E()));
    }

    [Fact]
    public void Corta_a_linha_do_tempo_em_cada_vencimento_em_ordem()
    {
        var faixas = Multiplicadores.FaixasDeBonus(E() with { Loja = Loja(Agora + 10 * Hora, ("xp", Agora + Hora), ("pokexp", Agora + 2 * Hora)) });
        Assert.Equal([1, 1, 8, Inf], faixas.Select(f => f.Horas));
        Assert.Equal((2 * 1.5, 1.5 * 1.5), (faixas[0].XpTreinador, faixas[0].XpPokemon));
        Assert.Equal((1.5, 1.5 * 1.5), (faixas[1].XpTreinador, faixas[1].XpPokemon));
        Assert.Equal((1.5, 1.5), (faixas[2].XpTreinador, faixas[2].XpPokemon));
        Assert.Equal((1d, 1d), (faixas[3].XpTreinador, faixas[3].XpPokemon));
    }

    [Fact]
    public void Junta_vencimentos_iguais_e_ignora_os_ja_vencidos()
    {
        var faixas = Multiplicadores.FaixasDeBonus(E() with { Loja = Loja(Agora + Hora, ("xp", Agora + Hora), ("loot", Agora - 1)), GuildBoostAte = Agora - Hora });
        Assert.Equal([1, Inf], faixas.Select(f => f.Horas));
    }

    private static readonly FaixaBonus[] DuasFaixas = [new(1, 3, 2), new(Inf, 1, 1)];

    [Fact]
    public void Acha_a_faixa_do_instante_e_quanto_falta_para_ela_acabar()
    {
        Assert.Equal((DuasFaixas[0], 0.75), Multiplicadores.FaixaEm(DuasFaixas, 0.25));
        Assert.Equal((DuasFaixas[1], Inf), Multiplicadores.FaixaEm(DuasFaixas, 1));
        Assert.Equal((DuasFaixas[1], Inf), Multiplicadores.FaixaEm(DuasFaixas, 50));
    }

    [Fact]
    public void Lista_vazia_vira_neutra() => Assert.Equal((FaixaBonus.Neutra, Inf), Multiplicadores.FaixaEm([], 3));

    private static readonly BonusXp BonusServidor = new(1500, 1125,
    [
        new ParteBonusXp("vip", 1.5, 1.5, null),
        new ParteBonusXp("atrasados", 500, 500, null),
        new ParteBonusXp("boostXp", 2, 1, Agora + Hora),
        new ParteBonusXp("boostPokexp", 1, 1.5, Agora - 1),
    ]);

    [Fact]
    public void Usa_o_bonus_que_o_servidor_manda_no_lugar_da_conta_local()
    {
        var m = Multiplicadores.Calcular(E() with
        {
            Loja = Loja(Agora + 1, ("xp", Agora + 1), ("loot", Agora + 1)),
            BonusXp = BonusServidor,
            AtrasadosAlvo = 4000,
            NivelTreinador = 1200,
            FarmEventoPct = 5,
        });
        Assert.Equal(1500, m.XpTreinador, 8);
        Assert.Equal(750, m.XpPokemon, 8);
        Assert.Equal(25 + 5, m.BonusLootPct, 10);
        Assert.Equal(new AtrasadosNaFaixa(4000, 500), m.Atrasados);
        Assert.Equal(
            [
                new BonusAtivo("VIP", 1.5, null, null),
                new BonusAtivo("Boost dos Atrasados", 500, null, null),
                new BonusAtivo("XP Boost", 2, null, Agora + Hora),
                new BonusAtivo("boost loot", 1.25, null, Agora + 1),
                new BonusAtivo("evento de farm", null, 5, null),
            ],
            m.Ativos);
    }

    [Fact]
    public void A_diferenca_entre_o_total_e_as_partes_vira_outro_bonus()
    {
        var m = Multiplicadores.Calcular(E() with { BonusXp = new BonusXp(3, 3, [new ParteBonusXp("vip", 1.5, 1.5, null)]) });
        Assert.Equal(3, m.XpTreinador, 10);
        Assert.Equal([new BonusAtivo("VIP", 1.5, null, null), new BonusAtivo("Outro bônus", 2, null, null)], m.Ativos);
    }

    [Fact]
    public void As_faixas_seguem_o_vencimento_das_partes_e_levam_o_alvo_dos_Atrasados()
    {
        var faixas = Multiplicadores.FaixasDeBonus(E() with { BonusXp = BonusServidor, AtrasadosAlvo = 4000 });
        Assert.Equal([(1d, 1500d), (Inf, 750d)], faixas.Select(f => (f.Horas, Math.Round(f.XpTreinador, 8))));
        Assert.All(faixas, f => Assert.Equal(4000, f.Atrasados?.Alvo));
    }

    [Fact]
    public void Sem_o_bonus_do_servidor_aplica_os_Atrasados_pelo_nivel_do_treinador()
    {
        Multiplicadores Com(double nivel, double alvo) => Multiplicadores.Calcular(E() with { AtrasadosAlvo = alvo, NivelTreinador = nivel });
        Assert.Equal(500, Com(1200, 4000).XpTreinador);
        Assert.Equal(500, Com(1200, 4000).XpPokemon);
        Assert.Equal(10, Com(3200, 4000).XpTreinador);
        Assert.Equal(1, Com(4000, 4000).XpTreinador);
        Assert.Equal(new AtrasadosNaFaixa(4000, 500), Com(1200, 4000).Atrasados);
    }

    [Fact]
    public void Troca_o_multiplicador_dos_Atrasados_pelo_do_nivel_do_treinador()
    {
        var faixa = new FaixaBonus(1, 750, 500, new AtrasadosNaFaixa(4000, 500));
        Assert.Equal(faixa, Multiplicadores.FaixaNoNivel(faixa, 2999));
        Assert.Equal((15d, 10d), (Multiplicadores.FaixaNoNivel(faixa, 3000).XpTreinador, Multiplicadores.FaixaNoNivel(faixa, 3000).XpPokemon));
        Assert.Equal((1.5, 1d), (Multiplicadores.FaixaNoNivel(faixa, 4000).XpTreinador, Multiplicadores.FaixaNoNivel(faixa, 4000).XpPokemon));
        Assert.Same(FaixaBonus.Neutra, Multiplicadores.FaixaNoNivel(FaixaBonus.Neutra, 5000));
    }

    [Fact]
    public void Texto_do_bonus_usa_virgula_e_sinal()
    {
        Assert.Equal("VIP ×1,5", Multiplicadores.TextoBonus(new BonusAtivo("VIP", 1.5, null, null)));
        Assert.Equal("guild +10%", Multiplicadores.TextoBonus(new BonusAtivo("guild", null, 10, null)));
    }
}
