using System.Globalization;
using PokeIdleDeck.Painel.Dominio.Sessao;

namespace PokeIdleDeck.Painel.Analise;

public enum ShinyNaSessao
{
    Capturado,
    Avistado,
}

public sealed record ProjecaoNoHistorico(double XpCruH, double? NivelEpoca, double? NivelAgora, bool Reconstruida);

public sealed record LinhaHistorico(
    string Id,
    string HuntSlug,
    string HuntNome,
    long Inicio,
    long MsAtivo,
    double XpPokemonH,
    double LucroH,
    double VendasAutoH,
    int Desmaios,
    IReadOnlyList<string>? Bonus,
    double? XpCruH,
    string? TipoSazonal,
    ProjecaoNoHistorico? Projecao,
    ShinyNaSessao? Shiny);

public sealed record ResumoHistorico(int Sessoes, long MsAtivo, double XpPokemonH, double LucroH, double VendasAutoH);

public sealed record HuntDoHistorico(string Slug, string Nome);

public sealed record ResultadoHistorico(IReadOnlyList<LinhaHistorico> Linhas, IReadOnlyList<HuntDoHistorico> Hunts, ResumoHistorico? Resumo, int Total);

public static class Historico
{
    public const int Limite = 50;

    public static ResultadoHistorico Montar(IReadOnlyList<Sessao> sessoes, Precos precos, string? filtroSlug = null, int limite = Limite, Func<Sessao, ProjecaoNoHistorico?>? projetar = null)
    {
        var nomes = new Dictionary<string, string>();
        foreach (var s in sessoes)
            nomes.TryAdd(s.HuntSlug, s.HuntNome);
        var cultura = StringComparer.Create(CultureInfo.GetCultureInfo("pt-BR"), false);
        var hunts = nomes.Select(kv => new HuntDoHistorico(kv.Key, kv.Value)).OrderBy(h => h.Nome, cultura).ToList();
        var filtradas = sessoes
            .Where(s => string.IsNullOrEmpty(filtroSlug) || s.HuntSlug == filtroSlug)
            .OrderByDescending(s => s.Inicio)
            .ToList();
        if (filtradas.Count == 0)
            return new ResultadoHistorico([], hunts, null, 0);
        var linhas = filtradas.Take(Math.Max(1, limite)).Select(s =>
        {
            var t = Taxas.De(s, precos);
            return new LinhaHistorico(
                s.Id,
                s.HuntSlug,
                s.HuntNome,
                s.Inicio,
                s.MsAtivo,
                t.XpPokemonH,
                t.LucroLiquidoH,
                t.VendasAutoH,
                s.Desmaios,
                s.Bonus is { } b ? b.Ativos.ToList() : null,
                s.Bonus is { XpPokemon: > 0 } bx ? t.XpPokemonH / bx.XpPokemon : null,
                s.Sazonal?.Tipo,
                projetar?.Invoke(s),
                s.Shinies > 0 ? ShinyNaSessao.Capturado : s.ShiniesVistos > 0 ? ShinyNaSessao.Avistado : null);
        }).ToList();
        var total = Taxas.De(Taxas.Agregar(filtradas), precos);
        return new ResultadoHistorico(linhas, hunts, new ResumoHistorico(filtradas.Count, total.MsAtivo, total.XpPokemonH, total.LucroLiquidoH, total.VendasAutoH), filtradas.Count);
    }
}
