using PokeIdleDeck.Painel.Dominio;

namespace PokeIdleDeck.Painel.Tests.Dominio;

public class TabelasDoJogoTests
{
    [Fact]
    public void Le_os_elos_das_duas_tabelas_e_ignora_a_de_niveis()
    {
        var elos = TabelasDoJogo.LerElos("""
            export const CADEIAS_TRUNCADAS = {
              288: { para: 289, nivel: 1_250 },
            };
            export const EVOLUCOES_ENTRE_GERACOES = {
              57: { para: 979, nivel: 114_800 },
              479: { para: 1479, nivel: 100 },
            };
            export const NIVEIS_POR_ONDE_O_ALVO_APARECE = {
                 82: 1_500,
            };
            """);
        Assert.Equal(new Dictionary<int, int> { [288] = 289, [57] = 979, [479] = 1479 }, elos);
    }

    [Fact]
    public void Le_os_ramos_em_uma_linha_ou_em_varias()
    {
        var ramos = TabelasDoJogo.LerRamos("""
            export const EVOLUCOES_RAMIFICADAS = {
              554: [{ para: 555, nivel: 100 }, { para: 8555, nivel: 100 }],
              133: [
                { para: 134, nivel: 80, fixo: true },
                { para: 470, nivel: 80, fixo: true },
              ],
            };
            export const TIPO_DA_PEDRA_POR_ESPECIE = {
              16: 'FLYING',
            };
            """);
        Assert.Equal([133, 554], ramos.Keys.Order());
        Assert.Equal([555, 8555], ramos[554]);
        Assert.Equal([134, 470], ramos[133]);
    }

    [Fact]
    public void Le_a_chance_de_pedra_de_Hoenn_em_fracao()
    {
        var chances = TabelasDoJogo.LerPedrasHoenn("""
            export const ECONOMIA_HOENN = new Map([
              [252, [3696, 200]],
              [254, [26_166, 500]],
            ]);
            """);
        Assert.Equal(2, chances.Count);
        Assert.Equal(0.002, chances[252], 10);
        Assert.Equal(0.005, chances[254], 10);
    }

    [Theory]
    [InlineData("")]
    [InlineData("lixo")]
    [InlineData("export const EVOLUCOES_RAMIFICADAS = {};")]
    public void Texto_desconhecido_da_tabelas_vazias(string texto)
    {
        Assert.Empty(TabelasDoJogo.LerElos(texto));
        Assert.Empty(TabelasDoJogo.LerRamos(texto));
        Assert.Empty(TabelasDoJogo.LerPedrasHoenn(texto));
    }
}
