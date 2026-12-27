using PokeIdleDeck.Painel.Dominio;

namespace PokeIdleDeck.Painel.Tests.Dominio;

public class GolpesPlanilhasTests
{
    internal const string Texto = """

        import { cooldownDoPoder } from './cooldown-golpes.mjs';
        export const GOLPES_A = {};
        export const GOLPES_B = {
          69: [
            ['Vine Whip',   'GRASS',  'PHYSICAL', 45],
            ["Land's Wrath", 'GROUND', 'PHYSICAL', 600],
          ],
          74: [
            ['Rock Throw', 'ROCK', 'PHYSICAL', 50],
          ],
        };
        const MEGA = 'MEGA';
        export const GOLPES_C = {
          69: [
            ['Leaf Storm', 'GRASS', 'SPECIAL', 130],
            ['Mega Bloom', 'GRASS', 'SPECIAL', 900, MEGA],
          ],
        };
        export const GOLPES_FORA = {
          1: [['Ignorado', 'NORMAL', 'PHYSICAL', 10]],
        };
        const TABELAS = [
          GOLPES_A,
          GOLPES_B,
          GOLPES_C,
        ];
        const TABELAS_FECHADAS = new Set([
          GOLPES_B,
        ]);

        """;

    [Fact]
    public void Aplica_as_tabelas_na_ordem_de_TABELAS_a_ultima_vence_por_especie()
    {
        var r = GolpesPlanilhas.Ler(Texto.Replace("\r\n", "\n"));
        Assert.Equal(new[] { 74 }, r.Fechadas.ToArray());
        Assert.Equal(new[] { 69, 74 }, r.Golpes.Keys.Order());
        Assert.Equal(new[] { new Golpe("Rock Throw", "ROCK", Categoria.Physical, 50, 18200, 1) }, r.Golpes[74]);
        Assert.Equal(new[] { "Leaf Storm", "Mega Bloom" }, r.Golpes[69].Select(g => g.Nome));
        Assert.Equal((900d, 30000d), (r.Golpes[69][1].Poder, r.Golpes[69][1].CooldownMs));
    }

    [Fact]
    public void Calcula_a_recarga_pelo_poder_como_o_jogo()
    {
        var r = GolpesPlanilhas.Ler(Texto.Replace("\r\n", "\n").Replace("'Rock Throw', 'ROCK', 'PHYSICAL', 50", "'X', 'ROCK', 'PHYSICAL', 600"));
        Assert.Equal(60000, r.Golpes[74][0].CooldownMs);
    }

    [Fact]
    public void Texto_sem_TABELAS_ou_invalido_devolve_mapa_vazio()
    {
        Assert.Empty(GolpesPlanilhas.Ler("lixo").Golpes);
        Assert.Empty(GolpesPlanilhas.Ler("").Fechadas);
    }
}
