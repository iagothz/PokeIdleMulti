using PokeIdleDeck.Painel.Analise;
using PokeIdleDeck.Painel.Dominio.Sessao;

namespace PokeIdleDeck.Painel.Tests.Analise;

public class CalibracaoCapturaTests
{
    private static int _sequencia;

    private static Sessao NovaSessao(string slug, Dictionary<string, int> bolas, int capturas, List<ConsumoRegistrado>? consumo = null)
    {
        var s = Sessao.NovaSessao(slug, slug, 0);
        s.Id = $"{slug}-{Interlocked.Increment(ref _sequencia)}";
        s.Bolas = bolas;
        s.Capturas = capturas;
        s.Consumo = consumo ?? [];
        return s;
    }

    private static void Perto(double esperado, double atual, int casas) =>
        Assert.True(Math.Abs(esperado - atual) < Math.Pow(10, -casas) / 2, $"esperado {esperado}, obtido {atual}");

    [Fact]
    public void Com_uma_bola_so_na_sessao_atribui_todas_as_capturas_a_ela()
    {
        var r = CalibracaoCaptura.AmostrasDeCaptura([
            NovaSessao("sunflora", new() { ["4"] = 151 }, 4),
            NovaSessao("sunflora", new() { ["4"] = 336 }, 6),
        ]);
        Assert.Equal([new AmostraCaptura("sunflora", 4, 487, 10)], r);
    }

    [Fact]
    public void Com_varias_bolas_usa_a_ultima_bola_antes_de_cada_captura_na_linha_do_tempo()
    {
        List<ConsumoRegistrado> consumo =
        [
            new(1, "bola", 1),
            new(2, "captura"),
            new(3, "bola", 4),
            new(4, "bola", 4),
            new(5, "captura"),
        ];
        var r = CalibracaoCaptura.AmostrasDeCaptura([NovaSessao("sunkern", new() { ["1"] = 1, ["4"] = 2 }, 2, consumo)]);
        Assert.Equal(
            [
                new AmostraCaptura("sunkern", 1, 1, 1),
                new AmostraCaptura("sunkern", 4, 2, 1),
            ],
            r);
    }

    [Fact]
    public void Ignora_sessoes_com_varias_bolas_e_sem_linha_do_tempo()
    {
        Assert.Empty(CalibracaoCaptura.AmostrasDeCaptura([NovaSessao("x", new() { ["1"] = 10, ["4"] = 10 }, 1)]));
    }

    [Fact]
    public void Da_um_intervalo_de_95_por_cento_em_volta_da_taxa_medida()
    {
        var (lo, hi) = CalibracaoCaptura.IntervaloWilson(10, 487) ?? new IntervaloConfianca(0, 0);
        Perto(0.0112, lo, 3);
        Perto(0.0373, hi, 3);
        Assert.Null(CalibracaoCaptura.IntervaloWilson(0, 0));
    }

    [Fact]
    public void Compara_capturas_observadas_com_as_esperadas_pela_formula_puxado_para_1_com_pouca_amostra()
    {
        AmostraCaptura[] amostras =
        [
            new("sunflora", 4, 487, 10),
            new("sunkern", 4, 170, 1),
        ];
        var f = CalibracaoCaptura.FatorGlobalCaptura(amostras, (slug, _) => slug == "sunflora" ? 0.0094 : 0.0117);
        var esperadas = 487 * 0.0094 + 170 * 0.0117;
        Perto(esperadas, f.Esperadas, 6);
        Assert.Equal(11, f.Capturas);
        Perto((11 + CalibracaoCaptura.CapturasPrior) / (esperadas + CalibracaoCaptura.CapturasPrior), f.Fator, 6);
    }

    [Fact]
    public void Sem_formula_ou_sem_amostra_o_fator_e_1()
    {
        Assert.Equal(1, CalibracaoCaptura.FatorGlobalCaptura([], (_, _) => 0.01).Fator);
        Assert.Equal(1, CalibracaoCaptura.FatorGlobalCaptura([new AmostraCaptura("a", 1, 10, 1)], (_, _) => null).Fator);
    }

    [Fact]
    public void Sem_amostra_usa_a_formula_corrigida_pelo_fator_global()
    {
        var c = CalibracaoCaptura.CalibrarChance(0.01, null, 1.5);
        Assert.Equal(0.01, c.Formula);
        Assert.Null(c.Medida);
        Assert.Null(c.Intervalo);
        Assert.Equal(0.015, c.Calibrada);
    }

    [Fact]
    public void Converge_para_a_taxa_medida_quando_a_amostra_cresce()
    {
        var pouco = CalibracaoCaptura.CalibrarChance(0.0094, new ContagemCaptura(100, 2), 1);
        var muito = CalibracaoCaptura.CalibrarChance(0.0094, new ContagemCaptura(50_000, 1_000), 1);
        Assert.True(pouco.Calibrada > 0.0094);
        Assert.True(pouco.Calibrada < 0.02);
        Perto(0.02, muito.Calibrada!.Value, 3);
        Assert.Equal(0.02, muito.Medida);
    }

    [Fact]
    public void Com_a_amostra_do_Sunflora_fica_entre_a_formula_e_a_medida()
    {
        var c = CalibracaoCaptura.CalibrarChance(0.0094, new ContagemCaptura(487, 10), 1);
        Perto((10 + CalibracaoCaptura.CapturasPrior) / (487 + CalibracaoCaptura.CapturasPrior / 0.0094), c.Calibrada!.Value, 6);
        Assert.True(c.Calibrada > 0.0094);
        Assert.True(c.Calibrada < 10.0 / 487);
    }

    [Fact]
    public void Respeita_chance_garantida_e_formula_ausente()
    {
        Assert.Equal(1, CalibracaoCaptura.CalibrarChance(1, new ContagemCaptura(10, 10), 2).Calibrada);
        Assert.Equal(0.05, CalibracaoCaptura.CalibrarChance(null, new ContagemCaptura(100, 5), 1).Calibrada);
    }
}
