using PokeIdleDeck.Painel.Analise;
using PokeIdleDeck.Painel.Apresentacao;
using PokeIdleDeck.Painel.Automacao;
using PokeIdleDeck.Painel.Conta;

namespace PokeIdleDeck.Painel.Tests.Apresentacao;

public class VistaAutomacaoTests
{
    private const long Agora = 1_795_730_000_000;
    private static readonly PreferenciasAutomacao P0 = PreferenciasAutomacao.Padrao;
    private static readonly ResumoFaixa SemResumo = new(false, null, null, null, null);

    private static ModeloConta Modelo(PreferenciasAutomacao p, IReadOnlyList<RegistroComando>? comandos = null, StatusViagem? viagem = null) =>
        new(null, null, null, null, SemResumo, 0, 0, [])
        {
            PreferenciasAutomacao = p,
            Automacao = new ModeloAutomacao(viagem, null, comandos ?? []),
        };

    private static string Tudo(VistaAutomacao v) => string.Join("\n", v.Textos());

    [Fact]
    public void Diz_que_so_envia_o_que_a_pessoa_clica_e_o_que_ficou_com_o_jogo()
    {
        var texto = Tudo(VistaAutomacao.Montar(Modelo(P0)));
        Assert.Contains("não joga por você", texto);
        Assert.Contains(VistaAutomacao.TextoNoJogo, texto);
    }

    [Theory]
    [InlineData(SituacaoComando.Segurado, "sem conexão", "segurado: sem conexão", true)]
    [InlineData(SituacaoComando.Recusado, "limite", "recusado (limite)", true)]
    [InlineData(SituacaoComando.Confirmado, null, "confirmado", false)]
    [InlineData(SituacaoComando.Enviado, null, "enviado", false)]
    public void Ultimas_acoes_dizem_a_situacao_e_o_motivo(SituacaoComando situacao, string? motivo, string texto, bool destaque)
    {
        var c = new RegistroComando(1, Agora, "hunt.select", "geodude", "usuario", situacao, motivo);
        var linha = Assert.Single(VistaAutomacao.Montar(Modelo(P0, comandos: [c])).Comandos);
        Assert.Equal(("hunt.select · geodude", "usuario", texto, destaque), (linha.Acao, linha.Origem, linha.Situacao, linha.Recusado));
    }

    [Fact]
    public void Viagem_em_andamento_pode_ser_cancelada_e_a_ultima_diz_como_acabou()
    {
        var indo = VistaAutomacao.Montar(Modelo(P0, viagem: new StatusViagem("geodude", Agora)));
        Assert.Equal("Pedido enviado: indo para geodude", indo.TextoViagem);
        Assert.True(indo.PodeCancelarViagem);
        var m = Modelo(P0);
        var fim = VistaAutomacao.Montar(m with { Automacao = m.Automacao! with { UltimaViagem = new ResultadoViagem("geodude", FimViagem.TempoEsgotado, Agora) } });
        Assert.Equal("Última viagem: geodude · o jogo não trocou em 60 s", fim.UltimaViagem);
        Assert.False(fim.PodeCancelarViagem);
    }

    [Fact]
    public void Texto_da_recomendacao_segue_as_preferencias()
    {
        Assert.Contains("maior lucro/h", VistaAutomacao.Montar(Modelo(P0)).TextoRecomendacao);
        var v = VistaAutomacao.Montar(Modelo(new PreferenciasAutomacao(Criterio.Xp, 7.5, null)));
        Assert.Contains("maior XP/h", v.TextoRecomendacao);
        Assert.Contains("mais de 7,5%", v.TextoRecomendacao);
    }

    [Theory]
    [InlineData("2.5", 2.5)]
    [InlineData("2,5", 2.5)]
    [InlineData("-1", 5)]
    [InlineData("abc", 5)]
    [InlineData("90", 50)]
    public void Margem_aceita_virgula_e_ponto_e_fica_na_faixa(string texto, double esperado) =>
        Assert.Equal(esperado, VistaAutomacao.Margem(texto, 5));

    private static VistaAutomacao ComDiario(PokeIdleDeck.Painel.Dominio.EstadoPasse? passe, StatusPrey? prey)
    {
        var m = Modelo(P0);
        return VistaAutomacao.Montar(m with { Automacao = m.Automacao! with { Passe = passe, Prey = prey, NivelTreinador = 50 } });
    }

    [Fact]
    public void Estado_do_passe()
    {
        Assert.Equal("Passe: dia 7 de 30 · já coletado hoje", ComDiario(new(1, 7, true, false, false), null).TextoPasse);
        Assert.Equal("Passe: dia 8 de 30 · falta coletar hoje", ComDiario(new(1, 8, false, false, false), null).TextoPasse);
        Assert.Equal("Passe: dia 7 de 30 · falta o prêmio VIP", ComDiario(new(1, 7, true, false, true), null).TextoPasse);
        Assert.Equal("Passe: dia 1 de 30 · a sequência zerou · falta coletar hoje", ComDiario(new(1, 1, false, true, false), null).TextoPasse);
        Assert.Equal("O estado do Passe aparece depois do login no jogo.", ComDiario(null, null).TextoPasse);
    }

    [Fact]
    public void Estado_das_cartelas_do_prey()
    {
        var dia = new PokeIdleDeck.Painel.Dominio.PreyDoDia("2026-12-11", [new([4, 7], 4, "captura", 2, 0), new([1], null, "spawn", 3, 0)], 2);
        var v = ComDiario(null, new StatusPrey(dia, ["Charmander", null]));
        Assert.Equal("Cartela 1: Charmander · +6% de captura · 2★\nCartela 2: +3 pokémon extras · 3★ · falta escolher o pokémon", v.TextoPrey);
        var vazia = new PokeIdleDeck.Painel.Dominio.PreyDoDia("2026-12-11", [null, null], 1);
        Assert.Equal("Cartela 1: roleta grátis disponível", ComDiario(null, new StatusPrey(vazia, [null, null])).TextoPrey);
    }

    [Theory]
    [InlineData("defesa", 2, "−20% de dano recebido")]
    [InlineData("dano", 1, "+10% de dano")]
    [InlineData("spawn", 1, "+1 pokémon extra ")]
    public void Texto_do_bonus_igual_ao_do_jogo(string bonus, int estrelas, string esperado)
    {
        var dia = new PokeIdleDeck.Painel.Dominio.PreyDoDia("2026-12-11", [new([4], 4, bonus, estrelas, 0), null], 1);
        Assert.Contains(esperado, ComDiario(null, new StatusPrey(dia, ["X", null])).TextoPrey);
    }
}
