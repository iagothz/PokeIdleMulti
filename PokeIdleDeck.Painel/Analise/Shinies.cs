using System.Globalization;
using System.Text.Json.Nodes;
using PokeIdleDeck.Painel.Dominio;

namespace PokeIdleDeck.Painel.Analise;

public sealed record SessaoShiny(string Id, long Inicio, long Fim, string HuntSlug, string HuntNome, int ShiniesVistos, int Shinies);

public sealed record ShinyDaSessao(string SessaoId, long Inicio, long Fim, string HuntSlug, string HuntNome, int Lancamentos, int Capturados, bool Escapou);

public sealed record ShinyNaDex(int SpeciesId, int Vistos, int Capturados);

public static class Shinies
{
    public static IReadOnlyList<ShinyDaSessao> DasSessoes(IEnumerable<SessaoShiny> sessoes) =>
        sessoes
            .Where(s => s.ShiniesVistos > 0 || s.Shinies > 0)
            .Select(s => new ShinyDaSessao(s.Id, s.Inicio, s.Fim, s.HuntSlug, s.HuntNome, s.ShiniesVistos, s.Shinies, s.ShiniesVistos > 0 && s.Shinies == 0))
            .OrderByDescending(s => s.Fim)
            .ToList();

    public static IReadOnlyList<ShinyNaDex> LerShinyDex(JsonNode? bruto)
    {
        if (bruto is not JsonObject o)
            return Array.Empty<ShinyNaDex>();
        var lista = new List<ShinyNaDex>();
        foreach (var (chave, entrada) in o.OrderBy(p => OrdemChave(p.Key)).ThenBy(p => p.Key, StringComparer.Ordinal))
        {
            if (!int.TryParse(chave, NumberStyles.None, CultureInfo.InvariantCulture, out var id) || id <= 0)
                continue;
            if (entrada is not JsonObject e)
                continue;
            var vistos = Contagem(e, "sv");
            var capturados = Contagem(e, "sc");
            if (vistos > 0 || capturados > 0)
                lista.Add(new ShinyNaDex(id, vistos, capturados));
        }
        return lista;
    }

    private static long OrdemChave(string k) => uint.TryParse(k, NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : long.MaxValue;

    private static int Contagem(JsonObject e, string chave)
    {
        var d = Json.CoagirCampo(e, chave);
        return double.IsFinite(d) ? (int)Math.Max(0, d) : 0;
    }

    public static IReadOnlyList<ShinyNaDex> NuncaCapturados(IReadOnlyList<ShinyNaDex> dex) =>
        dex.Where(d => d.Vistos > 0 && d.Capturados == 0).OrderByDescending(d => d.Vistos).ToList();
}
