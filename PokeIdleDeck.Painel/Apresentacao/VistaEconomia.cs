using PokeIdleDeck.Painel.Analise;
using PokeIdleDeck.Painel.Conta;

namespace PokeIdleDeck.Painel.Apresentacao;

public sealed record LinhaCapturaEconomiaVista(string Nome, string Chance, string Bolas, string GoldPorCaptura, bool Especie, bool Melhor, bool SemEstoque);

public sealed record LinhaChanceVista(string Bola, string Formula, string Medida, string Usada, string BolasPorCaptura, bool TemMedida);

public sealed record LinhaParVista(string Rotulo, string Valor);

public sealed record VistaAutocatch(string? Veredito, double? NotaGold, IReadOnlyList<LinhaParVista> Linhas, IReadOnlyList<string> Pendencias);

public sealed record VistaEconomia(
    string? Vazio,
    string? Titulo,
    VistaAutocatch? Autocatch,
    IReadOnlyList<LinhaChanceVista> Chances,
    string? NotaChances,
    IReadOnlyList<LinhaCapturaEconomiaVista> Capturas,
    string? TaxaReal,
    string? Shiny,
    IReadOnlyList<LinhaParVista> Pedras,
    string? OvoShiny)
{
    public const string TextoSemHunt = "Entre numa hunt para ver captura, shiny e drops dela.";
    public const string TituloAutocatch = "Vale ligar o autocatch e vender?";
    public const string TituloChances = "Chance real de captura nesta hunt";
    public const string TituloCaptura = "Captura (corpo caído, sem boosts)";
    public const string TituloPedras = "Pedras de evolução por hora";
    private const double HoraMs = 3_600_000;

    public IEnumerable<string> Textos()
    {
        if (Vazio is not null)
        {
            yield return Vazio;
            yield break;
        }
        yield return Titulo!;
        if (Autocatch is { } a)
        {
            yield return TituloAutocatch;
            yield return a.Veredito ?? "Ainda sem dados para o veredito.";
            foreach (var l in a.Linhas)
                yield return $"{l.Rotulo} {l.Valor}";
            foreach (var p in a.Pendencias)
                yield return p;
        }
        if (Chances.Count > 0)
        {
            yield return TituloChances;
            foreach (var c in Chances)
                yield return $"{c.Bola} {c.Formula} {c.Medida} {c.Usada} {c.BolasPorCaptura}";
            if (NotaChances is not null)
                yield return NotaChances;
        }
        yield return TituloCaptura;
        foreach (var c in Capturas)
            yield return $"{c.Nome} {c.Chance} {c.Bolas} {c.GoldPorCaptura}";
        foreach (var t in new[] { TaxaReal, Shiny })
            if (t is not null)
                yield return t;
        yield return TituloPedras;
        foreach (var p in Pedras)
            yield return $"{p.Rotulo} {p.Valor}";
        if (OvoShiny is not null)
            yield return OvoShiny;
    }

    public static string Pct(double v) => double.IsFinite(v) ? $"{Formatar.Fracao(v * 100)}%" : Formatar.Vazio;

    public static string Tempo(double? ms) => ms is double m && double.IsFinite(m) ? $"~{Formatar.Duracao(m)}" : "sem ritmo";

    private static string TextoRitmo(RitmoProgresso r) => r switch
    {
        RitmoProgresso.Sessao => "abates/h medidos nesta sessão",
        RitmoProgresso.Simulado => "abates/h simulados para o seu ativo",
        _ => "sem ritmo ainda",
    };

    private static string TextoPendencia(PendenciaAutocatch p) => p switch
    {
        PendenciaAutocatch.SemBolas => "Ligue o autocatch por um tempo nesta hunt para medir bolas por abate e por captura.",
        PendenciaAutocatch.PoucasCapturas => "Poucas capturas ainda: bolas por captura vem da fórmula do jogo até juntar 3.",
        PendenciaAutocatch.SemVenda => "Ligue a Auto Venda do Depot para o helper medir o gold de cada captura; sem ela não há valor de venda.",
        _ => "Ainda não dá para medir quanto o autocatch atrasa os abates (faltam trechos com e sem bola do ativo); por ora assume zero.",
    };

    private static string OuTraco(double? v, Func<double, string> f) => v is double d ? f(d) : Formatar.Vazio;

    public static VistaAutocatch MontarAutocatch(AnaliseAutocatch a)
    {
        var g = a.Gold;
        var linhas = new List<LinhaParVista>
        {
            new("Bolas por captura", OuTraco(a.BolasPorCaptura, v => Formatar.Numero(v)) + a.FonteBolasPorCaptura switch
            {
                FonteBolasPorCaptura.Medido => $" medido ({Formatar.Numero(a.Amostra.Capturas)} capturas em {Formatar.Numero(a.Amostra.Bolas)} bolas)",
                FonteBolasPorCaptura.Estimado => " fórmula calibrada",
                _ => "",
            }),
            new("Bolas por abate", OuTraco(a.BolasPorAbate, v => Formatar.Fracao(v))),
            new("Custo por bola", Formatar.Numero(a.CustoPorBola)),
            new("Venda por captura", OuTraco(a.ValorPorCaptura, v => Formatar.Numero(v))
                + (a.Amostra.CapturasVendidas > 0 ? $" média de {Formatar.Numero(a.Amostra.CapturasVendidas)} vendas automáticas" : "")),
            new("Atraso por abate", OuTraco(a.SegundosExtrasPorAbate, v => $"{Formatar.Fracao(v)} s")
                + $" {Formatar.Numero(a.AbatesHSem)} → {Formatar.Numero(a.AbatesHCom)} abates/h"),
        };
        if (g is not null)
        {
            linhas.Add(new("Vendas", $"{Formatar.ComSinal(g.VendasH)}/h"));
            linhas.Add(new("Bolas gastas", $"{Formatar.ComSinal(-g.BolasH)}/h"));
            linhas.Add(new("Gold de abates perdidos", $"{Formatar.ComSinal(-g.AbatesPerdidosH)}/h"));
        }
        return new VistaAutocatch(
            g is null ? null : $"Gold líquido: {Formatar.ComSinal(g.LiquidoH)}/h · XP/h: {Formatar.ComSinal(a.DeltaXpH)}/h",
            g is null ? null : g.LiquidoH > 0 ? 1 : 0,
            linhas,
            a.Pendencias.Select(TextoPendencia).ToList());
    }

    public static VistaEconomia Montar(EconomiaHunt? e)
    {
        if (e is null)
            return new VistaEconomia(TextoSemHunt, null, null, [], null, [], null, null, [], null);
        var chances = e.ChancesNaHunt.Select(c => new LinhaChanceVista(
            c.Nome,
            OuTraco(c.Chance.Formula, Pct),
            OuTraco(c.Chance.Medida, Pct) + (c.Chance.Intervalo is { } i ? $" ({Pct(i.Inferior)}–{Pct(i.Superior)} · {Formatar.Numero(c.Chance.Capturas)}/{Formatar.Numero(c.Chance.Arremessos)})" : ""),
            OuTraco(c.Chance.Calibrada, Pct),
            c.Chance.Calibrada is double cal && cal != 0 ? Formatar.Numero(Math.Round(1 / cal, MidpointRounding.AwayFromZero)) : Formatar.Vazio,
            c.Chance.Arremessos > 0)).ToList();
        var f = e.FatorCaptura;
        var nota = "\"Usada\" junta a medida com a fórmula: com pouca amostra fica perto da fórmula, com muita vira a medida. Faixa de 95% abaixo da medida."
            + (f is { Esperadas: > 0 } ? $" Em todas as hunts: {Formatar.Numero(f.Capturas)} capturas contra {Formatar.Fracao(f.Esperadas)} esperadas pela fórmula (fator {Formatar.Fracao(f.Fator)}×, usado onde ainda não há medida)." : "");
        var capturas = e.Capturas.SelectMany(c =>
        {
            var melhor = c.PorBola.FirstOrDefault(b => b.BolaId == c.MelhorBolaId);
            return c.PorBola.Select(b => new LinhaCapturaEconomiaVista(
                    b.Nome + (e.BolasNoInventario.Contains(b.BolaId) ? "" : " (sem estoque)"),
                    Pct(b.Chance),
                    Formatar.Numero(Math.Round(b.BolasPorCaptura, MidpointRounding.AwayFromZero)),
                    Formatar.Numero(b.CustoPorCaptura),
                    false,
                    b.BolaId == c.MelhorBolaId,
                    !e.BolasNoInventario.Contains(b.BolaId)))
                .Prepend(new LinhaCapturaEconomiaVista($"{c.Nome} · {Pct(c.Peso)} da hunt{(melhor is not null ? $" · melhor: {melhor.Nome}" : "")}", "", "", "", true, false, false));
        }).ToList();
        var shiny = e.Shiny is { } s
            ? $"1 shiny a cada {Formatar.Numero(Math.Round(s.ArremessosPorShiny, MidpointRounding.AwayFromZero))} arremessos{(s.MsAteShiny is double ms ? $" ({Tempo(ms)} no seu ritmo de bolas)" : "")}. Shiny Boost dobra a chance."
            : null;
        var pedras = e.PedrasH.Select(p => new LinhaParVista(p.Nome, $"{Formatar.Fracao(p.PorHora)}/h · {(p.PorHora > 0 ? $"1 a cada {Formatar.Duracao(HoraMs / p.PorHora)}" : Formatar.Vazio)}")).ToList();
        var ovo = e.OvoShiny is { } o && o.ChancePorAbate > 0
            ? $"Fragmento de ovo shiny: 1 a cada {Formatar.Numero(Math.Round(1 / o.ChancePorAbate, MidpointRounding.AwayFromZero))} abates. Você tem {Formatar.Numero(o.Fragmentos)}; faltam {Formatar.Numero(o.Faltam)} para o próximo ovo ({Tempo(o.MsAte)})."
            : null;
        return new VistaEconomia(
            null,
            $"Economia em {e.HuntNome} · {Formatar.Numero(e.AbatesH)} {TextoRitmo(e.FonteRitmo)}",
            e.Autocatch is { } a ? MontarAutocatch(a) : null,
            chances,
            chances.Count > 0 ? nota : null,
            capturas,
            e.TaxaRealCaptura is double tr ? $"Sua taxa real nesta sessão: {Pct(tr)} dos arremessos." : null,
            shiny,
            pedras,
            ovo);
    }
}
