using PokeIdleDeck.Painel.Analise;
using PokeIdleDeck.Painel.Dominio;
using static PokeIdleDeck.Painel.Tests.Analise.Dados;

namespace PokeIdleDeck.Painel.Tests.Analise;

public sealed class CombateSimuladorTests
{
    private static readonly Bases BasesTeste = new(78, 84, 78, 109, 85, 100);
    private static readonly ParametrosCombate P = ParametrosCombate.Padrao;
    private static readonly Hunt HuntBellsprout = new("bellsprout", "Bellsprout", 1, null, null, [new EspecieHunt(69, 3)]);
    private static readonly Hunt HuntGeodude = new("geodude", "Geodude", 10, null, null, [new EspecieHunt(74, 4)]);

    private static Atacante Charmander(double nivel, double iv = 32) =>
        new(Especies.Obter(4)!, nivel, Ivs.De(iv), 1, 1);

    private static ResultadoSimulacao Simular(Atacante a, Hunt h, ParametrosCombate? p = null) =>
        Simulador.SimularHunt(a, h, Especies, Tabela, p ?? P)!;

    [Fact]
    public void Recarga_pelo_poder_15_10s_100_30s_600_60s()
    {
        Assert.Equal(10_000, Cadencia.CooldownDoPoder(15));
        Assert.Equal(10_000, Cadencia.CooldownDoPoder(5));
        Assert.Equal(30_000, Cadencia.CooldownDoPoder(100));
        Assert.Equal(60_000, Cadencia.CooldownDoPoder(600));
        Assert.Equal(18_200, Cadencia.CooldownDoPoder(50));
    }

    [Fact]
    public void Desconto_por_speed_com_teto_de_7_e_IV()
    {
        Assert.Equal(5, Cadencia.DescontoDoSpeedPct(100, 32), 10);
        Assert.Equal(7, Cadencia.DescontoDoSpeedPct(200, 32));
        Assert.Equal(2.5, Cadencia.DescontoDoSpeedPct(100, 16), 10);
        Assert.Equal(57_000, Cadencia.CooldownComSpeed(60_000, 100, 32));
        Assert.Equal(0, Cadencia.CooldownComSpeed(0, 100, 32));
    }

    [Fact]
    public void Intervalo_global_e_Investida_caem_10_ms_por_IV_de_speed_com_piso()
    {
        Assert.Equal(580, Cadencia.IntervaloGlobal(32));
        Assert.Equal(890, Cadencia.IntervaloGlobal(null));
        Assert.Equal(1680, Cadencia.RecargaInvestida(32));
    }

    [Fact]
    public void Stats_no_nivel_pela_formula_do_jogo()
    {
        var ivs = Ivs.De(new Stats(32, 32, 32, 32, 32, 32));
        Assert.Equal(new Bases(142, 148, 142, 173, 149, 164), Combate.StatsNoNivel(BasesTeste, ivs, 100, 1, 1));
        var q = Combate.StatsNoNivel(BasesTeste, ivs, 50, 1.5, 1.1);
        Assert.Equal(Math.Floor((84 + 64) * 0.5 * Math.Pow(1.5, 0.8) * 1.1 + 0.5), q.Atk);
        Assert.Equal(Math.Floor((78 + 64) * 0.5 * Math.Pow(1.5, 0.95) * 1.1 + 0.5), q.Hp);
    }

    [Fact]
    public void Multiplicador_de_nascenca_potencia_shiny()
    {
        Assert.Equal(1, Combate.MultDeNascenca(1, false));
        Assert.Equal(1.25, Combate.MultDeNascenca(4, false));
        Assert.Equal(6, Combate.MultDeNascenca(5, true));
        Assert.Equal(1, Combate.MultDeNascenca(null, false));
    }

    [Fact]
    public void HP_de_combate_x12_com_piso_24()
    {
        Assert.Equal(120, Combate.HpDeCombate(10));
        Assert.Equal(24, Combate.HpDeCombate(1));
    }

    [Fact]
    public void Efetividade_ampliada_na_hunt()
    {
        Assert.Equal(2.5, Combate.EfetividadeNaHunt(2, 1.5));
        Assert.Equal(5.5, Combate.EfetividadeNaHunt(4, 1.5));
        Assert.Equal(1d / 3, Combate.EfetividadeNaHunt(0.5, 1.5), 10);
        Assert.Equal(0, Combate.EfetividadeNaHunt(0, 1.5));
        Assert.Equal(1, Combate.EfetividadeNaHunt(1, 1.5));
    }

    [Fact]
    public void Dano_medio_pela_formula_com_aleatorio_medio_0_925()
    {
        var d = Combate.DanoMedio(new EntradaDano(50, 100, 100, 100, true, 1));
        Assert.Equal((((2 * 50) / 5.0 + 2) * 100 * 1 / 50 + 2) * 1.5 * 0.925, d, 6);
        Assert.True(Combate.DanoMedio(new EntradaDano(50, 100, 100, 0, false, 2.5)) > 0);
    }

    [Fact]
    public void Qualidade_media_dos_selvagens_pela_distribuicao_do_jogo() =>
        Assert.Equal(1.177, Combate.QualidadeMediaSelvagem, 2);

    [Fact]
    public void Usa_a_mediana_da_razao_real_sobre_simulado_das_sessoes_com_amostra()
    {
        var r = Calibracoes.Calibrar(
        [
            new AmostraCalibracao(100, 3_600_000, 200),
            new AmostraCalibracao(60, 3_600_000, 100),
            new AmostraCalibracao(1000, Calibracoes.AmostraCalibracaoMs - 1, 1),
            new AmostraCalibracao(80, 3_600_000, 100),
        ]);
        Assert.Equal(new Calibracao(0.6, 3), r);
    }

    [Fact]
    public void Sem_amostras_validas_nao_calibra_e_limita_valores_extremos()
    {
        Assert.Null(Calibracoes.Calibrar([]));
        Assert.Null(Calibracoes.Calibrar([new AmostraCalibracao(10, 3_600_000, 0)]));
        Assert.Equal(20, Calibracoes.Calibrar([new AmostraCalibracao(10_000, 3_600_000, 1)])?.Fator);
        Assert.Equal(0.05, Calibracoes.Calibrar([new AmostraCalibracao(1, 3_600_000, 100_000)])?.Fator);
    }

    private static readonly AmostraComponentes Base = new(100, 3_600_000, 500, 50, 200_000, 100_000, 20);

    [Fact]
    public void Dano_pela_mediana_de_golpes_simulados_sobre_reais_e_tempos_somados()
    {
        var r = Calibracoes.CalibrarComponentes(
        [
            Base,
            Base with { GolpesReais = 200, GolpesSimulados = 50, DeslocamentoMs = 100_000, EsperaMs = 0, Ondas = 0 },
            Base with { GolpesReais = 100, GolpesSimulados = 100, AbatesReais = 100 },
        ]);
        Assert.Equal(new Componentes(0.25, 500d / 300, 200d / 40, 3), r);
    }

    [Fact]
    public void Ignora_amostras_curtas_ou_sem_golpes_e_devolve_nulo_sem_dados()
    {
        Assert.Null(Calibracoes.CalibrarComponentes([]));
        Assert.Null(Calibracoes.CalibrarComponentes([Base with { MsAtivo = Calibracoes.AmostraCalibracaoMs - 1 }]));
        var semGolpes = Calibracoes.CalibrarComponentes([Base with { GolpesReais = 0 }])!;
        Assert.Equal((null, 1), (semGolpes.FatorDano, semGolpes.Sessoes));
        Assert.Null(Calibracoes.CalibrarComponentes([Base with { Ondas = 0 }])!.EsperaPorOndaS);
    }

    [Fact]
    public void Nao_dilui_o_deslocamento_com_abates_de_sessoes_que_nao_mediram_fases()
    {
        var nova = new AmostraComponentes(311, 1_465_324, 851, 1244, 824_546, 94_181, 25);
        var antiga = new AmostraComponentes(652, 4_043_914, 0, 3912, 0, 0, 0);
        var r = Calibracoes.CalibrarComponentes([antiga, nova])!;
        Assert.Equal(824_546d / 311 / 1000, r.DeslocamentoPorAbateS!.Value, 6);
        Assert.Equal(94_181d / 25 / 1000, r.EsperaPorOndaS!.Value, 6);
        Assert.Equal(1244d / 851, r.FatorDano!.Value, 6);
    }

    [Fact]
    public void Monta_o_atacante_com_IVs_qualidade_potencia_shiny_refino_e_TMs()
    {
        var a = Atacantes.De(Pokemon("""
            {"id":1,"speciesId":4,"level":30,"ivs":{"hp":10,"atk":20,"def":5,"spAtk":32,"spDef":1,"speed":15},
             "quality":1.3,"potencia":4,"shiny":true,"refino":{"atk":5,"speed":9},"maxHp":900,
             "tmElemental":"WATER","tmFisico":true,"tmAoe":true}
            """), Especies)!;
        Assert.Equal((30d, 1.3, 1.25 * 3, (double?)900, "WATER", (bool?)true, (bool?)true), (a.Nivel, a.Qualidade, a.Mult, a.HpCombate, a.TmElemental, a.TmFisico, a.TmAoe));
        Assert.Equal((52d + 5, 65d), (a.Especie.Bases!.Atk, a.Especie.Bases.Speed));
        Assert.Null(a.StatsProntos);
    }

    [Fact]
    public void Usa_stats_do_servidor_so_quando_vem_completos_e_IV_medio_quando_faltam_IVs()
    {
        var completo = Atacantes.De(Pokemon("""{"id":1,"speciesId":4,"level":5,"stats":{"hp":1,"atk":2,"def":3,"spAtk":4,"spDef":5,"speed":6}}"""), Especies)!;
        Assert.Equal(new Bases(1, 2, 3, 4, 5, 6), completo.StatsProntos);
        Assert.Equal(Ivs.De(Combate.IvMedio), completo.Ivs);
        Assert.Equal(1, completo.Qualidade);
        var parcial = Atacantes.De(Pokemon("""{"id":1,"speciesId":4,"level":5,"stats":{"atk":2}}"""), Especies)!;
        Assert.Null(parcial.StatsProntos);
    }

    [Fact]
    public void Sem_especie_conhecida_ou_sem_stats_base_nao_monta()
    {
        Assert.Null(Atacantes.De(Pokemon("""{"id":1,"speciesId":999,"level":5}"""), Especies));
        Assert.Null(Atacantes.De(Pokemon("""{"id":1,"level":5}"""), Especies));
    }

    [Fact]
    public void Usa_primeiro_o_golpe_de_maior_dano_limitado_pela_recarga_e_pelo_intervalo_global()
    {
        var r = Simulador.AlocarDps([new GolpeAlocavel(100, 10_000), new GolpeAlocavel(10, 1_000)], 1_000);
        Assert.Equal(1, r.AcoesPorSeg, 10);
        Assert.Equal(100 * 0.1 + 10 * 0.9, r.Dps, 10);
    }

    [Fact]
    public void Sem_golpes_nao_causa_dano() => Assert.Equal((0d, 0d), Simulador.AlocarDps([], 900));

    [Fact]
    public void Um_abate_por_golpe_luta_de_uma_acao_mais_deslocamento_e_onda()
    {
        var r = Simular(Charmander(100, 1), HuntBellsprout);
        var e = r.PorEspecie[0];
        Assert.Equal(1, e.AcoesPorAbate);
        Assert.Equal(e.TLutaS + 2.6 + 2.6 / 3, e.TAbateS, 10);
        Assert.True(r.AbatesH <= FormulasJogo.AbatesPorHoraTeorico(HuntBellsprout) * 1.01);
    }

    [Fact]
    public void Pokemon_mais_fraco_ou_hunt_mais_forte_rende_menos_abates_por_hora()
    {
        var forte = Simular(Charmander(20), HuntGeodude);
        var fraco = Simular(Charmander(5), HuntGeodude);
        Assert.True(fraco.AbatesH < forte.AbatesH);
        Assert.True(fraco.PorEspecie[0].AcoesPorAbate > forte.PorEspecie[0].AcoesPorAbate);
        Assert.True(Simular(Charmander(5), HuntBellsprout).AbatesH > fraco.AbatesH);
    }

    [Fact]
    public void Vantagem_de_tipo_encurta_a_luta()
    {
        var squirtle = Charmander(8) with { Especie = Especies.Obter(7)! };
        Assert.True(Simular(squirtle, HuntGeodude).PorEspecie[0].TLutaS < Simular(Charmander(8), HuntGeodude).PorEspecie[0].TLutaS);
    }

    [Fact]
    public void TM_de_area_divide_a_luta_pelos_alvos_e_o_Z_Move_soma_dano()
    {
        var b = Simular(Charmander(5), HuntGeodude);
        Assert.True(Simular(Charmander(5) with { TmAoe = true }, HuntGeodude).AbatesH > b.AbatesH);
        Assert.True(Simular(Charmander(5) with { TmElemental = "WATER" }, HuntGeodude).PorEspecie[0].Dps > b.PorEspecie[0].Dps);
    }

    [Fact]
    public void Dia_sazonal_do_tipo_bate_x2_e_selvagem_do_tipo_apanha_quatro_vezes_menos_sem_escudo()
    {
        var b = Simular(Charmander(5), HuntGeodude).PorEspecie[0];
        var fogo = Simular(Charmander(5), HuntGeodude, P with { TipoSazonal = "FIRE" }).PorEspecie[0];
        Assert.Equal(b.Dps * 2, fogo.Dps, 6);
        Assert.Equal(b.DanoRecebidoPorSeg / 4, fogo.DanoRecebidoPorSeg, 6);
        var pedra = Simular(Charmander(5), HuntGeodude, P with { TipoSazonal = "ROCK" }).PorEspecie[0];
        Assert.Equal(b.Dps / 4, pedra.Dps, 6);
        Assert.Equal(b.DanoRecebidoPorSeg * 2, pedra.DanoRecebidoPorSeg, 6);
        var escudo = Simular(Charmander(5), HuntGeodude, P with { TipoSazonal = "ROCK", EscudoSazonal = true }).PorEspecie[0];
        Assert.Equal(b.Dps, escudo.Dps, 6);
    }

    [Fact]
    public void Usa_deslocamento_e_espera_de_onda_medidos_quando_informados()
    {
        var e = Simular(Charmander(100, 1), HuntBellsprout, P with { DeslocamentoPorAbateS = 1, EsperaPorOndaS = 3 }).PorEspecie[0];
        Assert.Equal(e.TLutaS + 1 + 3d / 3, e.TAbateS, 10);
    }

    [Fact]
    public void Usa_os_stats_prontos_do_servidor_quando_existem()
    {
        var r1 = Simular(Charmander(5), HuntGeodude);
        var r2 = Simular(Charmander(5) with { StatsProntos = new Bases(999, 999, 999, 999, 999, 999) }, HuntGeodude);
        Assert.True(r2.PorEspecie[0].Dps > r1.PorEspecie[0].Dps);
    }

    [Fact]
    public void Estima_o_dano_recebido_e_o_tempo_para_desmaiar_contra_um_selvagem()
    {
        var r = Simular(Charmander(5), HuntGeodude);
        Assert.True(r.PorEspecie[0].DanoRecebidoPorSeg > 0);
        Assert.True(r.SegundosParaDesmaiar > 0);
    }

    [Fact]
    public void Sem_stats_da_especie_nao_simula()
    {
        var semBase = Charmander(5) with { Especie = Especies.Obter(4)! with { Bases = null } };
        Assert.Null(Simulador.SimularHunt(semBase, HuntGeodude, Especies, Tabela, P));
        Assert.Null(Simulador.SimularHunt(Charmander(5), HuntGeodude with { Especies = [new EspecieHunt(999, 1)] }, Especies, Tabela, P));
    }

    [Fact]
    public void Hunt_sem_especies_ou_sem_bases_nao_simula()
    {
        Assert.Null(Simulador.SimularHunt(Charmander(5), HuntGeodude with { Especies = [] }, Especies, Tabela, P));
        Assert.Null(Simulador.SimularHunt(Charmander(5), HuntGeodude with { Especies = [new EspecieHunt(999, 0)] }, Especies, Tabela, P));
    }
}
