using PokeIdleDeck.Painel.Apresentacao;
using PokeIdleDeck.Painel.Automacao;
using PokeIdleDeck.Painel.Conta;

namespace PokeIdleDeck.Painel.Tests.Apresentacao;

public class VistaAutomacaoTests
{
    private const long Agora = 1_795_730_000_000;
    private static readonly PreferenciasAutomacao P0 = PreferenciasAutomacao.Padrao;
    private static readonly ResumoFaixa SemResumo = new(false, null, null, null, null);

    private static ModeloConta Modelo(PreferenciasAutomacao p, bool vip = false, IReadOnlyList<RegistroComando>? comandos = null, StatusViagem? viagem = null) =>
        new(null, null, null, null, SemResumo, 0, 0, [])
        {
            PreferenciasAutomacao = p,
            Automacao = new ModeloAutomacao(p.Ligada, vip, viagem, null, comandos ?? [], null, null),
            ItensCompraveis = new[]
            {
                new ItemCompravel(KindCompra.Ball, 1, "Poke Ball", 50, 150),
                new ItemCompravel(KindCompra.Item, 3, "Potion", 100, 4),
            },
        };

    private static string Tudo(VistaAutomacao v) => string.Join("\n", v.Textos());

    [Fact]
    public void Sem_vip_aparece_quando_nao_e_vip()
    {
        Assert.Contains("Sem VIP", VistaAutomacao.Montar(Modelo(P0), Agora).TextoCaptura);
        Assert.Contains("VIP:", VistaAutomacao.Montar(Modelo(P0, vip: true), Agora).TextoCaptura);
    }

    [Fact]
    public void Alternar_ligada()
    {
        Assert.True(VistaAutomacao.Alternar(P0, "ligada", true).Ligada);
        Assert.False(VistaAutomacao.Alternar(P0 with { Modo = ModoAutomacao.Recomendar }, "ligada", false).Ligada);
    }

    [Fact]
    public void Sem_parar_explica_o_modo_economia()
    {
        var p = VistaAutomacao.Alternar(P0, "bolaSemParar", true);
        Assert.True(p.BolaSemParar);
        var texto = Tudo(VistaAutomacao.Montar(Modelo(p), Agora));
        Assert.Contains("Lançar sem Parar", texto);
        Assert.Contains("modo economia", texto);
    }

    [Fact]
    public void Opcoes_da_bola_dos_caidos()
    {
        var v = VistaAutomacao.Montar(Modelo(P0), Agora);
        Assert.Equal(new[] { "A mais barata que você tiver", "Poke Ball (150)" }, v.OpcoesBolaCaidos.Select(o => o.Texto));
        Assert.Equal(new long?[] { null, 1 }, v.OpcoesBolaCaidos.Select(o => o.Id));
    }

    [Theory]
    [InlineData(ModoAutomacao.Manual, "Manual: o Deck não decide nada.")]
    [InlineData(ModoAutomacao.Recomendar, "Recomendar: a automação decide e registra, mas nada é enviado ao jogo.")]
    [InlineData(ModoAutomacao.Automatico, "Automático: as ações marcadas abaixo são enviadas ao jogo, no máximo uma por segundo de cada tipo.")]
    public void TextoModo_para_cada_modo(ModoAutomacao modo, string texto)
    {
        Assert.Equal(texto, VistaAutomacao.TextoModo(modo));
        Assert.Equal(texto, VistaAutomacao.Montar(Modelo(P0 with { Modo = modo }), Agora).TextoModoAtual);
    }

    [Fact]
    public void Segurado_aparece_com_o_motivo_e_como_recusado()
    {
        var c = new RegistroComando(1, Agora, "shop.buy", "3× ball 1", "reposicao", SituacaoComando.Segurado, "sem conexão");
        var linha = Assert.Single(VistaAutomacao.Montar(Modelo(P0 with { Modo = ModoAutomacao.Automatico }, comandos: new[] { c }), Agora).Comandos);
        Assert.Equal("segurado: sem conexão", linha.Situacao);
        Assert.True(linha.Recusado);
    }

    [Fact]
    public void TextoPausa_arredonda_para_cima_e_some_quando_vence()
    {
        Assert.Equal("Pausado · volta em 30 min", VistaAutomacao.TextoDaPausa(Agora + 1_800_000, Agora));
        Assert.Equal("Pausado · volta em 1 min", VistaAutomacao.TextoDaPausa(Agora + 1, Agora));
        Assert.Null(VistaAutomacao.TextoDaPausa(Agora, Agora));
        Assert.Null(VistaAutomacao.TextoDaPausa(null, Agora));
    }

    [Fact]
    public void Aviso_de_recuo_e_pausa_entram_nos_textos()
    {
        var m = Modelo(P0 with { Modo = ModoAutomacao.Recomendar });
        m = m with { Automacao = m.Automacao! with { PausaAte = Agora + 60_000, Aviso = "Voltei para Recomendar: teste." } };
        var v = VistaAutomacao.Montar(m, Agora);
        Assert.Equal("Pausado · volta em 1 min", v.TextoPausa);
        Assert.Equal("Voltei para Recomendar: teste.", v.Aviso);
        Assert.Contains("Voltei para Recomendar: teste.", Tudo(v));
    }

    [Fact]
    public void Comando_simulado_aparece_como_simulado()
    {
        var c = new RegistroComando(1, Agora, "hunt.select", "slug geodude", "viagem", SituacaoComando.Simulado, null);
        var linha = Assert.Single(VistaAutomacao.Montar(Modelo(P0 with { Modo = ModoAutomacao.Recomendar }, comandos: new[] { c }), Agora).Comandos);
        Assert.Equal("hunt.select · slug geodude", linha.Acao);
        Assert.Equal("simulado", linha.Situacao);
        Assert.Equal("viagem", linha.Origem);
    }

    [Fact]
    public void Ligar_farm_desliga_topcatch()
    {
        var p = P0 with { TopCatch = new PreferenciasTopCatch(true, 20), Farm = new PreferenciasFarm(false, "70013", "Bike") };
        var novo = VistaAutomacao.Alternar(p, "farm", true);
        Assert.True(novo.Farm.Ligado);
        Assert.False(novo.TopCatch.Ligado);
    }

    [Fact]
    public void Ligar_topcatch_desliga_farm()
    {
        var p = P0 with { Farm = new PreferenciasFarm(true, "70013", "Bike") };
        var novo = VistaAutomacao.Alternar(p, "topCatch", true);
        Assert.True(novo.TopCatch.Ligado);
        Assert.False(novo.Farm.Ligado);
    }

    [Fact]
    public void Alternar_regra_acrescenta_padrao_e_remove()
    {
        var com = VistaAutomacao.AlternarRegra(P0, KindCompra.Ball, 1, true);
        Assert.Equal(new[] { PreferenciasAutomacao.RegraPadrao(KindCompra.Ball, 1) }, com.Reposicao.Regras);
        Assert.Empty(VistaAutomacao.AlternarRegra(com, KindCompra.Ball, 1, false).Reposicao.Regras);
        var linha = VistaAutomacao.Montar(Modelo(com), Agora).LinhasReposicao.First(l => l.Id == 1);
        Assert.True(linha.Ligada);
        Assert.Equal("200", linha.Minimo);
    }

    [Fact]
    public void Viagem_em_andamento_mostra_tentativas()
    {
        var v = VistaAutomacao.Montar(Modelo(P0 with { Modo = ModoAutomacao.Recomendar }, viagem: new StatusViagem("geodude", Agora, 2)), Agora);
        Assert.Equal("Indo para geodude · tentativa 2", v.TextoViagem);
        Assert.True(v.PodeCancelarViagem);
    }

    [Fact]
    public void Texto_da_rotacao_segue_as_preferencias()
    {
        var v = VistaAutomacao.Montar(Modelo(P0), Agora);
        Assert.Contains("a cada 15 min", v.TextoRotacao);
        Assert.Contains("vence a de maior XP/h", v.TextoRotacao);
    }

    [Theory]
    [InlineData("12", 3, 12)]
    [InlineData("-1", 3, 3)]
    [InlineData("abc", 3, 3)]
    [InlineData("7.9", 3, 7)]
    public void Inteiro_aceita_so_nao_negativos(string texto, int padrao, int esperado) =>
        Assert.Equal(esperado, VistaAutomacao.Inteiro(texto, padrao));

    [Theory]
    [InlineData("2.5", 5, 2.5)]
    [InlineData("2,5", 5, 2.5)]
    [InlineData("-1", 5, 5)]
    public void Decimal_aceita_virgula_e_ponto(string texto, double padrao, double esperado) =>
        Assert.Equal(esperado, VistaAutomacao.Decimal(texto, padrao));

    [Theory]
    [InlineData("", null)]
    [InlineData("máximo", null)]
    [InlineData("150", 150)]
    [InlineData("99", 101)]
    [InlineData("500", 200)]
    public void Tier_da_outland_vazio_e_maximo_e_numero_fica_na_faixa(string texto, int? esperado) =>
        Assert.Equal(esperado, VistaAutomacao.DefinirTier(PreferenciasAutomacao.Padrao with { OutlandTier = 120 }, texto).OutlandTier);

    [Fact]
    public void Regra_nao_passa_do_limite_que_o_banco_aceita()
    {
        var com = VistaAutomacao.AlternarRegra(P0, KindCompra.Ball, 1, true);
        var r = VistaAutomacao.DefinirRegra(com, KindCompra.Ball, 1, 2_000_000, 5_000_000).Reposicao.Regras[0];
        Assert.Equal(PreferenciasAutomacao.MaximoQuantidadeRegra, r.Alvo);
        Assert.True(r.Minimo < r.Alvo);
    }

    [Fact]
    public void Assinatura_das_regras_ignora_o_estoque()
    {
        var a = new LinhaReposicaoVista(KindCompra.Ball, 1, "Poke Ball", "50", "150", true, "100", "300");
        Assert.Equal(VistaAutomacao.AssinaturaRegras([a], true), VistaAutomacao.AssinaturaRegras([a with { Estoque = "149" }], true));
        Assert.NotEqual(VistaAutomacao.AssinaturaRegras([a], true), VistaAutomacao.AssinaturaRegras([a with { Alvo = "400" }], true));
    }

    [Fact]
    public void Viagem_simulada_tem_rotulo_proprio()
    {
        Assert.Equal("simulada", VistaAutomacao.TextoFim(FimViagem.Simulada));
        Assert.Equal("cancelada (troca manual)", VistaAutomacao.TextoFim(FimViagem.TrocaManual));
    }

    [Fact]
    public void Alternar_cura_e_revive()
    {
        Assert.True(VistaAutomacao.Alternar(P0, "cura", true).Cura.Ligada);
        Assert.False(VistaAutomacao.Alternar(P0, "curaRevive", false).Cura.Revive);
    }

    [Theory]
    [InlineData("30", 30)]
    [InlineData("2", 5)]
    [InlineData("99", 95)]
    [InlineData("abc", 50)]
    public void DefinirLimiarCura_limita_entre_5_e_95(string texto, int esperado)
    {
        Assert.Equal(esperado, VistaAutomacao.DefinirLimiarCura(P0, texto).Cura.HpLimiarPct);
    }

    private static VistaAutomacao ComDiario(PokeIdleDeck.Painel.Dominio.EstadoPasse? passe, StatusPrey? prey)
    {
        var m = Modelo(P0);
        return VistaAutomacao.Montar(m with { Automacao = m.Automacao! with { Passe = passe, Prey = prey, NivelTreinador = 50 } }, Agora);
    }

    [Fact]
    public void Estado_do_passe()
    {
        Assert.Equal("Dia 7 de 30 · já coletado hoje", ComDiario(new(1, 7, true, false, false), null).TextoPasse);
        Assert.Equal("Dia 8 de 30 · pronto para coletar", ComDiario(new(1, 8, false, false, false), null).TextoPasse);
        Assert.Equal("Dia 7 de 30 · falta o prêmio VIP", ComDiario(new(1, 7, true, false, true), null).TextoPasse);
        Assert.Equal("Dia 1 de 30 · a sequência zerou · pronto para coletar", ComDiario(new(1, 1, false, true, false), null).TextoPasse);
        Assert.Equal("O estado do Passe aparece depois do login no jogo.", ComDiario(null, null).TextoPasse);
    }

    [Fact]
    public void Estado_das_cartelas_do_prey()
    {
        var dia = new PokeIdleDeck.Painel.Dominio.PreyDoDia("2026-12-11", [new([4, 7], 4, "captura", 2, 0), new([1], null, "spawn", 3, 0)], 2);
        var v = ComDiario(null, new StatusPrey(dia, ["Charmander", null], [null, PreyAutomatico.MotivoNenhumServe]));
        Assert.Equal("Cartela 1: Charmander · +4% de captura · 2★\nCartela 2: +3 pokémon extras · 3★ · " + PreyAutomatico.MotivoNenhumServe, v.TextoPrey);
        var vazia = new PokeIdleDeck.Painel.Dominio.PreyDoDia("2026-12-11", [null, null], 1);
        Assert.Equal("Cartela 1: roleta grátis disponível", ComDiario(null, new StatusPrey(vazia, [null, null], [null, null])).TextoPrey);
    }

    [Fact]
    public void Chaves_do_passe_e_do_prey()
    {
        Assert.True(VistaAutomacao.Alternar(P0, "passe", true).Passe);
        Assert.True(VistaAutomacao.Alternar(P0, "prey", true).Prey);
    }

    [Fact]
    public void Passe_pendente_na_torre_continua_pronto_para_coletar()
    {
        var m = Modelo(P0 with { Passe = true });
        var v = VistaAutomacao.Montar(m with { Automacao = m.Automacao! with { Passe = new(1, 8, false, false, false), NivelTreinador = 50, NaTorre = true } }, Agora);
        Assert.Equal("Dia 8 de 30 · pronto para coletar", v.TextoPasse);
    }

    [Theory]
    [InlineData("defesa", 2, "−20% de dano recebido")]
    [InlineData("dano", 1, "+10% de dano")]
    [InlineData("spawn", 1, "+1 pokémon extra ")]
    public void Texto_do_bonus_igual_ao_do_jogo(string bonus, int estrelas, string esperado)
    {
        var dia = new PokeIdleDeck.Painel.Dominio.PreyDoDia("2026-12-11", [new([4], 4, bonus, estrelas, 0), null], 1);
        Assert.Contains(esperado, ComDiario(null, new StatusPrey(dia, ["X", null], [null, null])).TextoPrey);
    }

    [Fact]
    public void Ajuda_do_passe_avisa_da_janela_do_jogo() =>
        Assert.Contains("janela", VistaAutomacao.TextoAjudaPasse);
}
