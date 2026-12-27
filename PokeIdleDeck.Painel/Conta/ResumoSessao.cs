using PokeIdleDeck.Painel.Analise;
using PokeIdleDeck.Painel.Dominio;
using PokeIdleDeck.Painel.Dominio.Sessao;

namespace PokeIdleDeck.Painel.Conta;

public sealed record EntradaResumo(
    Sessao Sessao,
    double? HuntNivel,
    Especie? Especie,
    Taxas Taxas,
    ResultadoSimulacao? Simulado,
    Calibracao? Calibracao,
    ParametrosCombate Parametros,
    Multiplicadores Multiplicadores);

public static class ResumoSessao
{
    private static double Arred(double v, int casas = 2)
    {
        var f = Math.Pow(10, casas);
        return Js.Round(v * f) / f;
    }

    private static double? PorAbate(double total, int abates) => abates > 0 ? Arred(total / abates) : null;

    private static Dictionary<string, object?> Pokemon(PokemonDaSessao p, Especie? especie)
    {
        var d = new Dictionary<string, object?> { ["id"] = p.Id };
        if (p.SpeciesId is double sp)
            d["speciesId"] = sp;
        if (p.Level is double lv)
            d["level"] = lv;
        if (p.LevelFinal is double lf)
            d["levelFinal"] = lf;
        if (especie is not null)
            d["nome"] = especie.Nome;
        return d;
    }

    public static Dictionary<string, object?> Montar(EntradaResumo e)
    {
        var s = e.Sessao;
        var f = s.Fases ?? Fases.Zeradas;
        var t = e.Taxas;
        return new Dictionary<string, object?>
        {
            ["hunt"] = s.HuntSlug,
            ["huntNivel"] = e.HuntNivel,
            ["pokemon"] = s.Pokemon is { } p ? Pokemon(p, e.Especie) : null,
            ["minutosAtivos"] = Arred(s.MsAtivo / 60_000.0, 1),
            ["abates"] = s.Abates,
            ["abatesH"] = Js.Round(t.AbatesH),
            ["xpPokemonH"] = Js.Round(t.XpPokemonH),
            ["xpTreinadorH"] = Js.Round(t.XpTreinadorH),
            ["goldH"] = Js.Round(t.GoldH),
            ["lucroLiquidoH"] = Js.Round(t.LucroLiquidoH),
            ["lucroRealH"] = Js.Round(t.LucroRealH),
            ["golpesPorAbate"] = PorAbate(s.GolpesDados, s.Abates),
            ["danoMedioCausado"] = s.GolpesDados > 0 ? Js.Round(s.DanoCausado / s.GolpesDados) : null,
            ["golpesRecebidos"] = s.GolpesRecebidos,
            ["danoMedioRecebido"] = s.GolpesRecebidos > 0 ? Js.Round(s.DanoRecebido / s.GolpesRecebidos) : null,
            ["fases"] = new Dictionary<string, object?>
            {
                ["lutaS"] = Arred(f.LutaMs / 1000.0, 1),
                ["deslocamentoS"] = Arred(f.DeslocamentoMs / 1000.0, 1),
                ["esperaS"] = Arred(f.EsperaMs / 1000.0, 1),
                ["ondas"] = f.Ondas,
                ["lutaPorAbateS"] = PorAbate(f.LutaMs / 1000.0, s.Abates),
                ["deslocamentoPorAbateS"] = PorAbate(f.DeslocamentoMs / 1000.0, s.Abates),
                ["esperaPorOndaS"] = f.Ondas > 0 ? Arred(f.EsperaMs / 1000.0 / f.Ondas) : null,
            },
            ["porNivel"] = (s.Trechos ?? []).Select(tr => new Dictionary<string, object?>
            {
                ["level"] = tr.Level,
                ["minutos"] = Arred(tr.MsAtivo / 60_000.0, 1),
                ["abates"] = tr.Abates,
                ["golpesPorAbate"] = PorAbate(tr.GolpesDados, tr.Abates),
                ["lutaPorAbateS"] = PorAbate(tr.Fases.LutaMs / 1000.0, tr.Abates),
                ["xpPokemonH"] = tr.MsAtivo > 0 ? Js.Round(tr.XpPokemon / (tr.MsAtivo / 3_600_000.0)) : null,
            }).ToList(),
            ["abatesDetalhados"] = s.AbatesDetalhe?.Count ?? 0,
            ["consumosDetalhados"] = s.Consumo?.Count ?? 0,
            ["simulado"] = e.Simulado is { } sim
                ? new Dictionary<string, object?>
                {
                    ["abatesH"] = Js.Round(sim.AbatesH),
                    ["golpesPorAbate"] = Arred(sim.AcoesPorAbateMedio),
                    ["tAbateS"] = Arred(sim.TAbateMedioS),
                }
                : null,
            ["calibracao"] = e.Calibracao is { } c
                ? new Dictionary<string, object?>
                {
                    ["fator"] = Arred(c.Fator, 3),
                    ["sessoes"] = c.Sessoes,
                    ["fatorDano"] = c.Componentes?.FatorDano,
                    ["deslocamentoPorAbateS"] = c.Componentes?.DeslocamentoPorAbateS,
                    ["esperaPorOndaS"] = c.Componentes?.EsperaPorOndaS,
                }
                : null,
            ["tipoSazonal"] = e.Parametros.TipoSazonal,
            ["escudoSazonal"] = e.Parametros.EscudoSazonal,
            ["bonus"] = e.Multiplicadores.Ativos.Select(b => new Dictionary<string, object?> { ["rotulo"] = b.Rotulo, ["mult"] = b.Mult, ["pct"] = b.Pct, ["ate"] = b.Ate }).ToList(),
            ["capturas"] = s.Capturas,
            ["fugas"] = s.Fugas,
            ["desmaios"] = s.Desmaios,
        };
    }
}
