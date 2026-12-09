using PokeIdleDeck.Painel.Analise;
using PokeIdleDeck.Painel.Dominio.Sessao;

namespace PokeIdleDeck.Painel.Tests.Analise;

public class AutocatchTests
{
    private const double PrecoBola = 50;

    private static double GolpesDoNivel(double lv) => 1 + Math.Exp(3.6 - 0.015 * lv);

    private static Trecho NovoTrecho(int lv, double extraS = 0)
    {
        const int abates = 100;
        var g = GolpesDoNivel(lv);
        return new Trecho(
            lv * 10_000_000L,
            lv * 10_000_000L + 1_000_000,
            "9",
            lv,
            Talvez<string?>.De(null),
            (long)Js.Round((2.9 + 0.65 * g + extraS) * abates * 1000),
            abates,
            (int)Js.Round(g * abates),
            0,
            40_000.0 * abates,
            1_000.0 * abates,
            0,
            Fases.Zeradas);
    }

    private static Sessao NovaSessao(string id, List<Trecho> trechos, int bolasPorTrecho, List<ConsumoRegistrado> capturas)
    {
        var bolas = trechos
            .SelectMany(t => Enumerable.Range(0, bolasPorTrecho).Select(i => new ConsumoRegistrado(t.Inicio + 1 + i, "bola", 4)))
            .ToList();
        var total = bolas.Count;
        var s = Sessao.NovaSessao("sunkern", "Sunkern", 0);
        s.Id = id;
        s.Aberta = false;
        s.MsAtivo = trechos.Sum(t => t.MsAtivo);
        s.Abates = trechos.Sum(t => t.Abates);
        s.Bolas = total > 0 ? new() { ["4"] = total } : new();
        s.Capturas = capturas.Count;
        s.VendasAuto = capturas.Sum(c => c.V ?? 0);
        s.Trechos = trechos;
        s.Consumo = [.. bolas, .. capturas];
        return s;
    }

    private static ConsumoRegistrado Captura(long t, double? v = null) => new(t, "captura", Sp: 191, V: v);

    private static readonly Sessao SemBola = NovaSessao("sem", new[] { 200, 201, 202, 203, 204, 205 }.Select(lv => NovoTrecho(lv)).ToList(), 0, []);

    private static readonly Sessao ComBola = NovaSessao(
        "com",
        new[] { 206, 207, 208 }.Select(lv => NovoTrecho(lv, 0.4)).ToList(),
        60,
        [Captura(1, 27_000), Captura(2, 29_000), Captura(3, 28_000)]);

    private static EntradaAutocatch Entrada(IReadOnlyList<Sessao> sessoes, double? chanceCalibrada = null) =>
        new(sessoes, id => id == 4 ? PrecoBola : 0, 40_000, 1_000, 900, chanceCalibrada);

    private static void Perto(double esperado, double atual, int casas) =>
        Assert.True(Math.Abs(esperado - atual) < Math.Pow(10, -casas) / 2, $"esperado {esperado}, obtido {atual}");

    [Fact]
    public void Mede_bolas_por_captura_por_abate_custo_e_valor_medio_de_venda()
    {
        var a = Autocatch.Analisar(Entrada([SemBola, ComBola]));
        Assert.Equal(180, a.Amostra.Bolas);
        Assert.Equal(3, a.Amostra.Capturas);
        Assert.Equal(3, a.Amostra.CapturasVendidas);
        Assert.Equal(60, a.BolasPorCaptura);
        Assert.Equal(FonteBolasPorCaptura.Medido, a.FonteBolasPorCaptura);
        Perto(180.0 / 300, a.BolasPorAbate!.Value, 6);
        Assert.Equal(PrecoBola, a.CustoPorBola);
        Assert.Equal(28_000, a.ValorPorCaptura);
    }

    [Fact]
    public void Mede_o_tempo_extra_por_abate_dos_trechos_com_bola_contra_o_ciclo_sem_bola()
    {
        var a = Autocatch.Analisar(Entrada([SemBola, ComBola]));
        Perto(0.4, a.SegundosExtrasPorAbate!.Value, 1);
        var ciclo = 3600.0 / 900;
        Perto(3600 / (ciclo + a.SegundosExtrasPorAbate!.Value), a.AbatesHCom, 3);
    }

    [Fact]
    public void Calcula_gold_liquido_por_hora_e_variacao_de_XP_por_hora()
    {
        var a = Autocatch.Analisar(Entrada([SemBola, ComBola]));
        var com = a.AbatesHCom;
        var bolasH = com * a.BolasPorAbate!.Value;
        var vendasH = bolasH / 60 * 28_000;
        var custoH = bolasH * PrecoBola;
        var ouroPerdidoH = (900 - com) * 1_000;
        Assert.NotNull(a.Gold);
        Perto(vendasH, a.Gold.VendasH, 3);
        Perto(custoH, a.Gold.BolasH, 3);
        Perto(ouroPerdidoH, a.Gold.AbatesPerdidosH, 3);
        Perto(vendasH - custoH - ouroPerdidoH, a.Gold.LiquidoH, 3);
        Perto((com - 900) * 40_000, a.DeltaXpH, 3);
        Assert.Empty(a.Pendencias);
    }

    [Fact]
    public void Sem_capturas_suficientes_usa_a_chance_estimada_e_pede_mais_amostra()
    {
        var pouco = NovaSessao("pouco", [NovoTrecho(206, 0.4)], 50, [Captura(1, 28_000)]);
        var a = Autocatch.Analisar(Entrada([SemBola, pouco], 0.005));
        Assert.Equal(200, a.BolasPorCaptura);
        Assert.Equal(FonteBolasPorCaptura.Estimado, a.FonteBolasPorCaptura);
        Assert.Contains(PendenciaAutocatch.PoucasCapturas, a.Pendencias);
    }

    [Fact]
    public void Sem_vendas_automaticas_nao_calcula_gold_e_pede_a_Auto_Venda()
    {
        var semVenda = NovaSessao("sv", new[] { 206, 207, 208 }.Select(lv => NovoTrecho(lv, 0.4)).ToList(), 60, [Captura(1), Captura(2), Captura(3)]);
        var a = Autocatch.Analisar(Entrada([SemBola, semVenda]));
        Assert.Null(a.ValorPorCaptura);
        Assert.Null(a.Gold);
        Assert.Contains(PendenciaAutocatch.SemVenda, a.Pendencias);
    }

    [Fact]
    public void Sem_trechos_sem_bola_suficientes_assume_tempo_extra_zero_e_avisa()
    {
        var a = Autocatch.Analisar(Entrada([ComBola]));
        Assert.Null(a.SegundosExtrasPorAbate);
        Assert.Equal(900, a.AbatesHCom);
        Assert.Equal(0, a.DeltaXpH);
        Assert.Contains(PendenciaAutocatch.SemTempo, a.Pendencias);
    }

    [Fact]
    public void Sem_nenhuma_bola_jogada_pede_para_ligar_o_autocatch()
    {
        var a = Autocatch.Analisar(Entrada([SemBola]));
        Assert.Equal(0, a.Amostra.Bolas);
        Assert.Null(a.BolasPorAbate);
        Assert.Null(a.BolasPorCaptura);
        Assert.Null(a.Gold);
        Assert.Contains(PendenciaAutocatch.SemBolas, a.Pendencias);
    }
}
