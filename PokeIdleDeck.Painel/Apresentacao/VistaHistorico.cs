using System.Globalization;
using PokeIdleDeck.Painel.Analise;
using PokeIdleDeck.Painel.Dominio;

namespace PokeIdleDeck.Painel.Apresentacao;

public sealed record MetricaVista(string Rotulo, string Valor, double? Nota = null);

public sealed record LinhaHistoricoVista(string Id, string Hunt, string Sub, string? Shiny, string? Bonus, string XpH, string? XpExtra, double XpNota, string LucroH, double? LucroNota, bool Aberta);

public sealed record ListaDetalheVista(string Titulo, IReadOnlyList<string> Itens);

public sealed record DetalheVista(string Id, string Periodo, IReadOnlyList<MetricaVista> Pares, string? Combate, string Ativo, IReadOnlyList<ListaDetalheVista> Listas)
{
    public IEnumerable<string> Textos()
    {
        yield return Periodo;
        foreach (var p in Pares)
            yield return $"{p.Rotulo} {p.Valor}";
        if (Combate is not null)
            yield return Combate;
        yield return Ativo;
        foreach (var l in Listas)
        {
            yield return l.Titulo;
            foreach (var i in l.Itens)
                yield return i;
        }
    }
}

public sealed record VistaHistorico(
    string? Vazio,
    IReadOnlyList<OpcaoVista> Hunts,
    IReadOnlyList<MetricaVista>? Resumo,
    IReadOnlyList<LinhaHistoricoVista> Linhas,
    string? MostrarMais,
    DetalheVista? Detalhe)
{
    public const int Pagina = 50;
    public const string TextoSemSessoes = "Nenhuma sessão salva ainda. Uma sessão é salva ao trocar de hunt depois de 3 min ativos.";
    public const string DicaLinha = "Clique para ver os detalhes da sessão";
    private const int MaxSpawns = 12;
    private const double ParadoMinimoMs = 60_000;
    private static readonly CultureInfo Pt = CultureInfo.GetCultureInfo("pt-BR");

    public IEnumerable<string> Textos()
    {
        if (Vazio is not null)
        {
            yield return Vazio;
            yield break;
        }
        foreach (var m in Resumo ?? [])
            yield return $"{m.Rotulo} {m.Valor}";
        foreach (var l in Linhas)
        {
            yield return $"{l.Hunt} {l.Sub} {l.Shiny} {l.Bonus} {l.XpH} {l.XpExtra} {l.LucroH}";
            if (l.Aberta && Detalhe is not null)
                foreach (var t in Detalhe.Textos())
                    yield return t;
        }
        if (MostrarMais is not null)
            yield return MostrarMais;
    }

    public static string Data(long ms, TimeZoneInfo fuso) =>
        TimeZoneInfo.ConvertTime(DateTimeOffset.FromUnixTimeMilliseconds(ms), fuso).ToString("dd/MM HH:mm", Pt);

    private static string RotuloRaridade(Raridade r) => r switch
    {
        Raridade.Comum => "comum",
        Raridade.Incomum => "incomum",
        Raridade.Rara => "rara",
        Raridade.Mitica => "mítica",
        _ => "lendária",
    };

    private static string TextoBonus(IReadOnlyList<string> bonus) => bonus.Count > 0 ? $"bônus: {string.Join(" · ", bonus)}" : "sem bônus";

    public static VistaHistorico Montar(ResultadoHistorico h, ResultadoDetalheSessao? detalhe, TimeZoneInfo fuso)
    {
        if (h.Hunts.Count == 0)
            return new VistaHistorico(TextoSemSessoes, [], null, [], null, null);
        var hunts = h.Hunts.Select(x => new OpcaoVista(x.Slug, x.Nome)).Prepend(new OpcaoVista("", "Todas as hunts")).ToList();
        var resumo = h.Resumo is { } r
            ? new List<MetricaVista>
            {
                new(r.Sessoes == 1 ? "1 sessão" : $"{Formatar.Numero(r.Sessoes)} sessões", Formatar.Duracao(r.MsAtivo)),
                new("XP pokémon/h", Formatar.Curto(r.XpPokemonH)),
                new("Lucro líquido/h", Formatar.ComSinal(r.LucroH), Tons.NotaSinal(r.LucroH)),
                new("Vendas auto/h", Formatar.Curto(r.VendasAutoH)),
            }
            : null;
        var xps = h.Linhas.Select(l => l.XpPokemonH).ToList();
        var linhas = h.Linhas.Select(l =>
        {
            var sub = $"{Data(l.Inicio, fuso)} · {Formatar.Duracao(l.MsAtivo)}"
                + (l.Desmaios > 0 ? $" · {Formatar.Numero(l.Desmaios)} desmaios" : "")
                + (l.TipoSazonal is { } t ? $" · dia {t}" : "");
            var extras = new List<string>();
            if (l.XpCruH is double cru && Math.Abs(cru - l.XpPokemonH) > 1)
                extras.Add($"cru {Formatar.Curto(cru)}");
            if (l.Projecao is { } p)
                extras.Add($"hoje ~{Formatar.Curto(p.XpCruH)}"
                    + (p.NivelEpoca is double ne && p.NivelAgora is double na ? $" (nv {Formatar.Numero(ne)} → {Formatar.Numero(na)})" : "")
                    + (p.Reconstruida ? " · reconstruída" : ""));
            return new LinhaHistoricoVista(
                l.Id,
                l.HuntNome,
                sub,
                l.Shiny switch
                {
                    ShinyNaSessao.Capturado => "✨ shiny capturado",
                    ShinyNaSessao.Avistado => "✨ shiny avistado",
                    _ => null,
                },
                l.Bonus is { } b ? TextoBonus(b) : null,
                Formatar.Curto(l.XpPokemonH),
                extras.Count > 0 ? string.Join(" · ", extras) : null,
                Tons.NotaPercentil(l.XpPokemonH, xps),
                Formatar.ComSinal(l.LucroH),
                Tons.NotaSinal(l.LucroH),
                detalhe?.Id == l.Id);
        }).ToList();
        var restantes = h.Total - h.Linhas.Count;
        return new VistaHistorico(
            null,
            hunts,
            resumo,
            linhas,
            restantes > 0 ? $"Mostrar mais ({Formatar.Numero(restantes)} restantes)" : null,
            detalhe is null ? null : Detalhar(detalhe, fuso));
    }

    public static DetalheVista Detalhar(ResultadoDetalheSessao d, TimeZoneInfo fuso)
    {
        var t = d.Taxas;
        var c = d.Contagens;
        var k = d.Combate;
        var pausado = Math.Max(0, d.MsTotal - d.MsAtivo);
        var periodo = $"{Data(d.Inicio, fuso)} → {Data(d.Fim, fuso)} · {Formatar.Duracao(d.MsAtivo)} ativos"
            + (pausado > ParadoMinimoMs ? $" · {Formatar.Duracao(pausado)} parado" : "");
        var pares = new List<MetricaVista>
        {
            new("XP treinador", $"{Formatar.Curto(d.Totais.XpTreinador)} ({Formatar.Curto(t.XpTreinadorH)}/h)"),
            new("XP pokémon", $"{Formatar.Curto(d.Totais.XpPokemon)} ({Formatar.Curto(t.XpPokemonH)}/h)"),
            new("Gold", $"{Formatar.Curto(d.Totais.Gold)} ({Formatar.Curto(t.GoldH)}/h)"),
            new("Gasto", $"{Formatar.Curto(d.Totais.Custo)} ({Formatar.Curto(t.CustoH)}/h)"),
            new("Lucro real", $"{Formatar.ComSinal(d.Totais.Lucro)} ({Formatar.ComSinal(t.LucroRealH)}/h)"),
        };
        if (d.Totais.VendasAuto != 0)
            pares.Add(new("Vendas auto", Formatar.Curto(d.Totais.VendasAuto)));
        pares.Add(new("Abates", $"{Formatar.Numero(c.Abates)} ({Formatar.Numero(Math.Round(t.AbatesH, MidpointRounding.AwayFromZero))}/h)"));
        pares.Add(new("Capturas", Formatar.Numero(c.Capturas)));
        if (c.Fugas != 0)
            pares.Add(new("Fugas", Formatar.Numero(c.Fugas)));
        if (c.Desmaios != 0)
            pares.Add(new("Desmaios", Formatar.Numero(c.Desmaios)));
        if (c.XpPerdido != 0)
            pares.Add(new("XP perdido", Formatar.Curto(c.XpPerdido)));
        if (c.ShiniesVistos != 0 || c.Shinies != 0)
            pares.Add(new("Shiny", $"{Formatar.Numero(c.ShiniesVistos)} bolas · {Formatar.Numero(c.Shinies)} capturado"));
        var combate = k.GolpesDados != 0 || k.GolpesRecebidos != 0
            ? $"Combate: {Formatar.Numero(k.GolpesDados)} golpes dados ({Formatar.Curto(k.DanoCausado)} de dano) · {Formatar.Numero(k.GolpesRecebidos)} recebidos ({Formatar.Curto(k.DanoRecebido)}{(k.GolpesSuperEfetivos != 0 ? $", {Formatar.Numero(k.GolpesSuperEfetivos)} super efetivos" : "")})"
            : null;
        var ativo = (d.Pokemon is { } p
                ? $"Ativo: {p.Nome}" + (p.NivelInicial is double ni ? $" nv {Formatar.Numero(ni)}{(p.NivelFinal is double nf && nf != ni ? $" → {Formatar.Numero(nf)}" : "")}" : "")
                : "Ativo não registrado")
            + (d.Sazonal is { } s ? $" · dia {s}" : "")
            + (d.Bicicleta is { } bike ? $" · bike {RotuloRaridade(bike)}" : "")
            + (d.Bonus is { } b ? $" · {TextoBonus(b)}" : "");
        static IReadOnlyList<string> Itens(IEnumerable<LinhaQuantidade> l, bool comValor) =>
            l.Select(i => $"{Formatar.Numero(i.Qtd)}× {i.Nome}" + (comValor && i.Valor is double v && v != 0 ? $" · {Formatar.Curto(v)}" : "")).ToList();
        var listas = new List<ListaDetalheVista>();
        if (d.Consumo.Count > 0)
            listas.Add(new("Consumo", Itens(d.Consumo, true)));
        if (d.Drops.Count > 0)
            listas.Add(new("Drops", Itens(d.Drops, true)));
        if (d.Spawns.Count > 0)
            listas.Add(new("Apareceram", Itens(d.Spawns.Take(MaxSpawns), false)));
        return new DetalheVista(d.Id, periodo, pares, combate, ativo, listas);
    }
}
