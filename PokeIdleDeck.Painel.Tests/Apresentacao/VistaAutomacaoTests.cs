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
        Assert.False(VistaAutomacao.Alternar(P0 with { Ligada = true }, "ligada", false).Ligada);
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

    [Fact]
    public void Aviso_de_simulacao_sempre_presente()
    {
        Assert.Equal(
            "Modo simulação: a automação decide e registra, mas nada é enviado ao jogo até a próxima versão do Deck.",
            VistaAutomacao.Montar(Modelo(P0), Agora).AvisoSimulacao);
        Assert.Equal(VistaAutomacao.TextoSimulacao, VistaAutomacao.Montar(Modelo(P0 with { Ligada = true }), Agora).AvisoSimulacao);
    }

    [Fact]
    public void Comando_simulado_aparece_como_simulado()
    {
        var c = new RegistroComando(1, Agora, "hunt.select", "slug geodude", "viagem", SituacaoComando.Simulado, null);
        var linha = Assert.Single(VistaAutomacao.Montar(Modelo(P0 with { Ligada = true }, comandos: new[] { c }), Agora).Comandos);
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
        var v = VistaAutomacao.Montar(Modelo(P0 with { Ligada = true }, viagem: new StatusViagem("geodude", Agora, 2)), Agora);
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
}
