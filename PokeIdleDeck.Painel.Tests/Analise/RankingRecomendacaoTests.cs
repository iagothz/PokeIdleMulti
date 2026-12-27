using PokeIdleDeck.Painel.Analise;
using PokeIdleDeck.Painel.Apresentacao;
using PokeIdleDeck.Painel.Dominio;
using PokeIdleDeck.Painel.Dominio.Sessao;
using static PokeIdleDeck.Painel.Tests.Analise.Dados;

namespace PokeIdleDeck.Painel.Tests.Analise;

public sealed class RankingRecomendacaoTests
{
    private const long Hora = 3_600_000;

    private static Sessao SessaoReal(string slug, long msAtivo, int abates)
    {
        var s = Sessao.NovaSessao(slug, slug, 0);
        s.Id = $"{slug}-{msAtivo}";
        s.MsAtivo = msAtivo;
        s.Abates = abates;
        s.XpPokemon = abates * 8;
        s.XpTreinador = abates * 8;
        s.Gold = abates * 41;
        s.Pocoes = new() { ["11"] = (int)Js.Round(abates / 10.0) };
        return s;
    }

    private static Sessao Com(Sessao s, Action<Sessao> mudar)
    {
        mudar(s);
        return s;
    }

    private static EntradaRanking Entrada(IReadOnlyList<Sessao> sessoes, PokemonJogador? ativo = null, IReadOnlyList<PokemonJogador>? time = null, double amostra = 900_000) =>
        new(Hunts, sessoes, Especies, Tabela, ativo, time ?? [], PrecosTeste, amostra);

    private static EntradaRanking Padrao(IReadOnlyList<Sessao> sessoes) => Entrada(sessoes, Charmander, [Charmander]);

    private static LinhaRanking L(ResultadoRanking r, string slug) => r.Linhas.First(l => l.Slug == slug);

    private static ResultadoSimulacao Sim(double abatesH, double tAbate, double acoes, double? desmaiar) => new(abatesH, tAbate, acoes, desmaiar, []);

    [Fact]
    public void Sem_sessoes_mostra_o_teto_teorico_sem_custo()
    {
        var r = Ranking.Montar(Padrao([]));
        Assert.Null(r.FatorEficiencia);
        Assert.All(r.Linhas, l => Assert.Equal((Fonte.Teorico, (double?)null, (double?)null), (l.Fonte, l.CustoH, l.LucroH)));
        Assert.Equal(8 * FormulasJogo.AbatesPorHoraTeorico(Bellsprout), r.Linhas[0].XpH, 2);
    }

    [Fact]
    public void Usa_dados_reais_e_escala_as_hunts_nao_visitadas_pela_eficiencia_observada()
    {
        var teorico = FormulasJogo.AbatesPorHoraTeorico(Bellsprout);
        var abates = (int)Js.Round(teorico / 2 * 0.5);
        var r = Ranking.Montar(Entrada([SessaoReal("bellsprout", 1_800_000, abates), SessaoReal("oddish", 60_000, 5)], Charmander, [Charmander, Squirtle]));
        var (b, o, g) = (r.Linhas[0], r.Linhas[1], r.Linhas[2]);
        Assert.Equal(Fonte.Real, b.Fonte);
        Assert.True(b.CustoH > 0);
        Assert.Equal(Fonte.RealPoucaAmostra, o.Fonte);
        Assert.Equal(Fonte.Estimado, g.Fonte);
        Assert.Equal(abates * 2 / teorico, r.FatorEficiencia!.Value, 6);
        Assert.Equal(FormulasJogo.AbatesPorHoraTeorico(Geodude) * r.FatorEficiencia.Value, g.AbatesH, 6);
        Assert.Equal(g.GoldH - r.CustoPorAbate!.Value * g.AbatesH, g.LucroH!.Value, 6);
        Assert.Equal(Classificacao.Desvantagem, g.Tipo.Classificacao);
        Assert.Equal("Squirtle", g.MelhorPokemon?.Nome);
        Assert.Equal("geodude", Ranking.Ordenar(r.Linhas, Criterio.Lucro)[0].Slug);
        Assert.DoesNotContain("geodude", Ranking.Ordenar(r.Linhas, Criterio.Xp, 5).Select(l => l.Slug));
    }

    [Fact]
    public void Linha_real_usa_os_abates_medidos_com_o_XP_base_da_hunt_e_os_bonus_de_agora()
    {
        var s = Com(SessaoReal("bellsprout", 3_600_000, 300), x => x.XpPokemon = 300 * 8 * 2.25);
        var b = L(Ranking.Montar(Padrao([s])), "bellsprout");
        Assert.Equal(300, b.AbatesH, 6);
        Assert.Equal(300 * 8, b.XpH, 6);
    }

    [Fact]
    public void Linha_real_reescala_o_deslocamento_para_a_bike_atual_e_soma_o_XP_do_time()
    {
        var aPe = Com(SessaoReal("bellsprout", 3_600_000, 300), x =>
        {
            x.Fases = new Fases(1_800_000, 1_800_000, 0, 0);
            x.Bicicleta = Talvez<Raridade?>.De(null);
        });
        var r = Ranking.Montar(Padrao([aPe]) with { FatorBikeAtual = 2, FatorXpTime = 1.8 });
        var b = L(r, "bellsprout");
        Assert.Equal(400, b.AbatesH, 6);
        Assert.Equal(400 * 8, b.XpH, 6);
        Assert.Equal(400 * 8 * 1.8, b.XpTimeH, 6);
        var g = L(r, "geodude");
        Assert.Equal(g.XpH * 1.8, g.XpTimeH, 6);
    }

    [Fact]
    public void Linha_real_prefere_as_sessoes_do_dia_sazonal_atual()
    {
        Sessao DoDia(string tipo, long ms, int abates) => Com(SessaoReal("bellsprout", ms, abates), x =>
        {
            x.Id = $"{tipo}-{ms}";
            x.Sazonal = new SazonalDaSessao(tipo, false);
        });
        var sessoes = new[] { DoDia("FIRE", 3_600_000, 600), DoDia("STEEL", 3_600_000, 360) };
        var steel = L(Ranking.Montar(Padrao(sessoes) with { TipoSazonal = Talvez<string?>.De("STEEL") }), "bellsprout");
        Assert.Equal(360, steel.AbatesH, 6);
        Assert.Equal(3_600_000, steel.MsAtivo);
        Assert.Null(steel.DiaSazonalDiferente);

        var semAmostra = L(Ranking.Montar(Padrao([DoDia("FIRE", 3_600_000, 600)]) with { TipoSazonal = Talvez<string?>.De("STEEL") }), "bellsprout");
        Assert.Equal(600, semAmostra.AbatesH, 6);
        Assert.Equal(["FIRE"], semAmostra.DiaSazonalDiferente!);

        Assert.Equal(480, L(Ranking.Montar(Padrao(sessoes)), "bellsprout").AbatesH, 6);
    }

    [Fact]
    public void Aplica_VIP_e_boosts_ativos_em_todas_as_linhas_inclusive_as_reais()
    {
        var sessoes = new[] { SessaoReal("bellsprout", 1_800_000, 100) };
        var sem = Ranking.Montar(Padrao(sessoes));
        var com = Ranking.Montar(Padrao(sessoes) with { Multiplicadores = new Multiplicadores(2, 1.5, 100, [new BonusAtivo("VIP", 1.5, null, null)]) });
        Assert.Equal(L(sem, "bellsprout").XpH * 1.5, L(com, "bellsprout").XpH, 6);
        Assert.Equal(L(sem, "geodude").XpH * 1.5, L(com, "geodude").XpH, 6);
        Assert.Equal(FormulasJogo.OuroPorAbate(Geodude.Nivel, 100) * L(com, "geodude").AbatesH, L(com, "geodude").GoldH, 6);
        Assert.Single(com.Multiplicadores.Ativos);
        Assert.Empty(sem.Multiplicadores.Ativos);
    }

    [Fact]
    public void Com_simulador_estima_as_hunts_nao_visitadas_pela_forca_do_pokemon_e_calibra()
    {
        ResultadoSimulacao Simular(Hunt h) => h.Slug == "geodude" ? Sim(100, 36, 4, 30) : Sim(1000, 3.6, 4, 30);
        var r = Ranking.Montar(Padrao([]) with { Simular = Simular, Calibracao = new Calibracao(0.5, 3) });
        var g = L(r, "geodude");
        Assert.Equal(Fonte.Simulado, g.Fonte);
        Assert.Equal(50, g.AbatesH);
        Assert.Equal(50 * FormulasJogo.XpDoNivel(Geodude.Nivel), g.XpH, 6);
        Assert.Equal(new ResumoSimulacao(72, 4, 30), g.Simulacao);
        Assert.Equal(new Calibracao(0.5, 3), r.Calibracao);
        var semCalib = Ranking.Montar(Entrada([]) with { Simular = h => h.Slug == "geodude" ? null : Simular(h) });
        Assert.Equal(1000, L(semCalib, "bellsprout").AbatesH);
        Assert.Equal(Fonte.Teorico, L(semCalib, "geodude").Fonte);
    }

    [Fact]
    public void Valores_crus_simulacao_sem_dia_sazonal_nem_bonus_com_o_ritmo_calibrado()
    {
        var r = Ranking.Montar(Padrao([]) with
        {
            SimularCru = h => Sim(h.Slug == "geodude" ? 40 : 400, 9, 4, null),
            Calibracao = new Calibracao(0.5, 3),
            Multiplicadores = Multiplicadores.Neutros with { XpPokemon = 2.25, BonusLootPct = 50 },
        });
        var g = L(r, "geodude");
        Assert.Equal(20 * FormulasJogo.XpDoNivel(Geodude.Nivel), g.Cru.XpH, 6);
        Assert.Equal(20 * FormulasJogo.OuroPorAbate(Geodude.Nivel, 0), g.Cru.GoldH, 6);
        var l0 = Ranking.Montar(Entrada([])).Linhas[0];
        Assert.Equal(l0.XpH, l0.Cru.XpH, 6);
    }

    [Fact]
    public void Linha_real_XP_cru_e_o_medido_sobre_o_bonus_da_sessao_e_com_bonus_e_cru_vezes_bonus_de_agora()
    {
        var s = Com(SessaoReal("bellsprout", 3_600_000, 300), x =>
        {
            x.XpPokemon = 300 * 8 * 1.65;
            x.Bonus = new BonusDaSessao(1.65, 1.65, 0, ["VIP ×1,5", "evento +10%"]);
        });
        var b = L(Ranking.Montar(Padrao([s]) with { Multiplicadores = Multiplicadores.Neutros with { XpPokemon = 1.5 } }), "bellsprout");
        Assert.Equal(300 * 8, b.Cru.XpH, 6);
        Assert.Equal(300 * 8 * 1.5, b.XpH, 6);
        Assert.Equal(300 * 8, Ranking.ValorDaLinha(b, Criterio.Xp, false), 6);
        Assert.Equal(300 * 8 * 1.5, Ranking.ValorDaLinha(b, Criterio.Xp), 6);
    }

    [Fact]
    public void Com_preferirSimulacao_a_hunt_medida_usa_a_simulacao_e_guarda_o_medido_como_referencia()
    {
        var entrada = Padrao([SessaoReal("bellsprout", 3_600_000, 300)]) with { Simular = _ => Sim(200, 18, 2, null), Calibracao = new Calibracao(1, 1) };
        var b = L(Ranking.Montar(entrada with { PreferirSimulacao = true }), "bellsprout");
        Assert.Equal(Fonte.Simulado, b.Fonte);
        Assert.Equal(200, b.AbatesH);
        Assert.Equal((Fonte.Real, 300d, 1), (b.Medido!.Fonte, Math.Round(b.Medido.AbatesH, 6), b.Medido.Sessoes));
        Assert.Equal(300 * 8, b.Medido.ComBonus.XpH, 6);
        var semPreferir = L(Ranking.Montar(entrada), "bellsprout");
        Assert.Equal(Fonte.Real, semPreferir.Fonte);
        Assert.Equal(300, semPreferir.AbatesH, 6);
    }

    [Fact]
    public void Na_simulacao_o_lucro_usa_o_consumo_medido_na_propria_hunt_quando_existe()
    {
        var cara = Com(SessaoReal("geodude", 3_600_000, 100), x => x.Pocoes = new() { ["11"] = 200 });
        var entrada = Padrao([SessaoReal("bellsprout", 3_600_000, 300), cara]) with { Simular = _ => Sim(200, 18, 2, null), Calibracao = new Calibracao(1, 1) };
        var medida = L(Ranking.Montar(entrada), "geodude");
        var custoPorAbate = medida.CustoH!.Value / medida.AbatesH;
        var g = L(Ranking.Montar(entrada with { PreferirSimulacao = true }), "geodude");
        Assert.Equal(Fonte.Simulado, g.Fonte);
        Assert.Equal(custoPorAbate * 200, g.CustoH!.Value, 6);
        Assert.Equal(g.GoldH - custoPorAbate * 200, g.LucroH!.Value, 6);
        Assert.Equal(g.Cru.GoldH - custoPorAbate * 200, g.Cru.LucroH!.Value, 6);
    }

    [Fact]
    public void Desempata_pela_fonte_e_pelo_nivel()
    {
        var r = Ranking.Montar(Entrada([], amostra: 0) with { Hunts = [Bellsprout, Bellsprout with { Slug = "b2", Nivel = 1 }] });
        Assert.Equal(2, Ranking.Ordenar(r.Linhas, Criterio.Lucro).Count);
    }

    private static ValoresRanking V(double xpH, double? lucroH = 100) => new(xpH, xpH, 200, lucroH);

    private static LinhaRanking Linha(string slug, double nivel, double xp, ProjecaoLinha? projecao = null) =>
        new(slug, slug.ToUpperInvariant(), nivel, null, Fonte.Simulado, 0, 0, xp, xp, V(xp / 1.5), 200, 100, 100, 1000,
            new AvaliacaoTipo(null, null, Classificacao.Neutro, false, 0, 0), null, new ResumoSimulacao(3, 1, null), null, null, projecao);

    private static ProjecaoLinha Proj(double xp, long msAtivo) => new(3, msAtivo, msAtivo, 0, 1000, V(xp), V(xp / 1.5));

    [Fact]
    public void Sem_historico_usa_a_simulacao_com_confianca_baixa()
    {
        var e = Recomendacoes.Estimar(Linha("a", 1, 100));
        Assert.Equal((Confianca.Baixa, 0d, (double?)null), (e.Confianca, e.PesoProjecao, e.Divergencia));
        Assert.Equal(100, e.Valores.XpH);
    }

    [Fact]
    public void Pesa_a_projecao_pelo_tempo_medido()
    {
        var e = Recomendacoes.Estimar(Linha("a", 1, 100, Proj(110, 2 * Hora)));
        Assert.Equal(0.5, e.PesoProjecao, 10);
        Assert.Equal(105, e.Valores.XpH, 10);
        Assert.Equal(Confianca.Alta, e.Confianca);
        Assert.Equal(10d / 110, e.Divergencia!.Value, 10);
    }

    [Fact]
    public void O_peso_contra_a_simulacao_usa_todo_o_tempo_medido_mesmo_antigo() =>
        Assert.Equal(0.5, Recomendacoes.Estimar(Linha("a", 1, 100, Proj(110, 2 * Hora) with { MsEfetivo = 0 })).PesoProjecao, 10);

    [Fact]
    public void Confianca_cai_com_pouca_amostra_ou_fontes_discordando()
    {
        Assert.Equal(Confianca.Media, Recomendacoes.Estimar(Linha("a", 1, 100, Proj(110, Hora / 2))).Confianca);
        Assert.Equal(Confianca.Baixa, Recomendacoes.Estimar(Linha("a", 1, 100, Proj(200, 10 * Hora))).Confianca);
    }

    [Fact]
    public void Valor_cru_ou_com_bonus_e_por_lucro()
    {
        var l = Linha("a", 1, 150);
        Assert.Equal(100, Recomendacoes.ValorEstimado(l, Criterio.Xp, false), 10);
        Assert.Equal(100, Recomendacoes.ValorEstimado(l, Criterio.Lucro));
    }

    private static readonly LinhaRanking[] Linhas =
    [
        Linha("atual", 100, 100),
        Linha("melhor", 200, 120, Proj(120, 3 * Hora)),
        Linha("travada", 999, 500),
    ];

    [Fact]
    public void Aponta_a_melhor_hunt_liberada_e_o_ganho_sobre_a_atual()
    {
        var r = Recomendacoes.Recomendar(Linhas, "atual", Criterio.Xp, 300, 0.05)!;
        Assert.Equal("melhor", r.Melhor.Slug);
        Assert.Equal(0.2, r.Ganho!.Value, 10);
        Assert.Equal((true, false), (r.Vale, r.JaEsta));
        Assert.Equal(["mata em 1 golpe", "3h medidas nela", "histórico e simulação concordam"], r.Motivos);
    }

    [Fact]
    public void Ja_na_melhor_ou_ganho_abaixo_da_margem_nao_vale_trocar()
    {
        var r = Recomendacoes.Recomendar(Linhas, "melhor", Criterio.Xp, 300, 0.05)!;
        Assert.Equal((true, false), (r.JaEsta, r.Vale));
        var perto = Recomendacoes.Recomendar([Linha("atual", 1, 100), Linha("outra", 1, 103)], "atual", Criterio.Xp, 10, 0.05)!;
        Assert.Equal((false, false), (perto.Vale, perto.JaEsta));
        Assert.Null(Recomendacoes.Recomendar([], null, Criterio.Xp, 1, 0));
    }

    [Fact]
    public void Ate_uma_casa_no_formato_pt_BR()
    {
        Assert.Equal("1,3", Formatar.AteUmaCasa(1.25));
        Assert.Equal("2", Formatar.AteUmaCasa(2));
        Assert.Equal("1.234,5", Formatar.AteUmaCasa(1234.5));
    }

    [Fact]
    public void Motivos_em_minutos_com_divergencia_e_prejuizo()
    {
        var l = Linha("a", 1, 100, Proj(200, 30 * 60_000)) with { LucroH = -5, Simulacao = new ResumoSimulacao(3, 2.25, null) };
        var r = Recomendacoes.Recomendar([l], null, Criterio.Xp, null, 0.05)!;
        Assert.Equal(["2,3 golpes por abate", "30 min medidos nela", "histórico e simulação diferem 50%", "dá prejuízo em gold"], r.Motivos);
    }
}
