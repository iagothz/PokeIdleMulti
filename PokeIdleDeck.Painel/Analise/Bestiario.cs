using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using PokeIdleDeck.Painel.Dominio;

namespace PokeIdleDeck.Painel.Analise;

public sealed record DegrauBestiario(double Abates, double Bp);

public sealed record SessaoRitmo(string HuntSlug, string HuntNome, double MsAtivo, double Abates, IReadOnlyDictionary<string, double> Spawns);

public sealed record RitmoEspecie(string Slug, string Nome, double AbatesH);

public sealed record EspecieBestiario(
    int Chave,
    int SpeciesId,
    IReadOnlyList<string> Tipos,
    double NivelHunt,
    double Abates,
    int Degrau,
    double Bp,
    DegrauBestiario? Proximo,
    double? Faltam,
    RitmoEspecie? Ritmo,
    double? EtaMs);

public sealed record TipoBestiario(string Tipo, double Bp, int Com, int Total);

public sealed record ResultadoBestiario(IReadOnlyList<TipoBestiario> Tipos, IReadOnlyList<EspecieBestiario> Especies, IReadOnlyList<EspecieBestiario> Proximos);

public sealed record EntradaBestiario(IReadOnlyList<Hunt> Hunts, CatalogoEspecies Catalogo, JsonNode? Pokedex, IEnumerable<SessaoRitmo> Sessoes);

public static class Bestiario
{
    public static readonly IReadOnlyList<DegrauBestiario> Degraus = [new(25_000, 5), new(50_000, 15), new(100_000, 50)];

    public static readonly IReadOnlyList<string> TiposBestiario =
    [
        "NORMAL", "FIRE", "WATER", "GRASS", "ELECTRIC", "ICE", "FIGHTING", "POISON", "GROUND",
        "FLYING", "PSYCHIC", "BUG", "ROCK", "GHOST", "DRAGON", "DARK", "STEEL", "FAIRY",
    ];

    private const double BpPorUnidade = 10_000;
    private const double MsPorHora = 3_600_000;
    private const string AreaOutland = "outland";
    private const int InicioFormasRegionais = 13_000;
    private const int ModuloForma = 1_000;

    public static int DegrauDoBestiario(double abates) => Degraus.Count(g => abates >= g.Abates);

    public static double BpDaEspecie(double abates) => DegrauDoBestiario(abates) is var d and > 0 ? Degraus[d - 1].Bp : 0;

    public static DegrauBestiario? ProximoDegrau(double abates) => Degraus.FirstOrDefault(g => abates < g.Abates);

    public static double MultBestiario(IReadOnlyDictionary<string, double> bpPorTipo, IEnumerable<string> tiposAlvo)
    {
        var bp = tiposAlvo.Distinct().Sum(t => bpPorTipo.TryGetValue(t, out var v) && double.IsFinite(v) ? v : 0);
        return bp > 0 ? 1 + bp / BpPorUnidade : 1;
    }

    public static double PctDoBp(double bp) => bp / BpPorUnidade * 100;

    public static int? ChaveBestiario(int pokeId) =>
        pokeId < 1 ? null : pokeId >= InicioFormasRegionais ? pokeId % ModuloForma : pokeId;

    public static IReadOnlyDictionary<int, double> LerAbatesDex(JsonNode? bruto)
    {
        var abates = new SortedDictionary<int, double>();
        if (bruto is not JsonObject o)
            return abates;
        foreach (var (chave, entrada) in o)
        {
            if (!int.TryParse(chave, NumberStyles.None, CultureInfo.InvariantCulture, out var id) || id <= 0)
                continue;
            if (entrada is not JsonObject e)
                continue;
            abates[id] = Math.Max(0, Numero(e["k"]));
        }
        return abates;
    }

    private static double Numero(JsonNode? n)
    {
        if (n is not JsonValue v)
            return 0;
        if (v.GetValueKind() == JsonValueKind.Number && v.TryGetValue<double>(out var d) && double.IsFinite(d))
            return d;
        if (v.GetValueKind() == JsonValueKind.String && double.TryParse(v.GetValue<string>(), NumberStyles.Float, CultureInfo.InvariantCulture, out var s) && double.IsFinite(s))
            return s;
        return 0;
    }

    private sealed record EspecieDaHunt(int Chave, int SpeciesId, IReadOnlyList<string> Tipos, double NivelHunt);

    private static List<EspecieDaHunt> EspeciesDasHunts(IReadOnlyList<Hunt> hunts, CatalogoEspecies catalogo)
    {
        var nivelDe = new Dictionary<int, double>();
        foreach (var h in hunts)
        {
            if (h.Area == AreaOutland)
                continue;
            foreach (var e in h.Especies)
                if (!nivelDe.TryGetValue(e.PokeId, out var atual) || h.Nivel < atual)
                    nivelDe[e.PokeId] = h.Nivel;
        }
        var vistas = new HashSet<int>();
        var lista = new List<EspecieDaHunt>();
        foreach (var speciesId in nivelDe.Keys.Order())
        {
            if (ChaveBestiario(speciesId) is not int chave || vistas.Contains(chave))
                continue;
            if (catalogo.Obter(speciesId) is not { } esp)
                continue;
            var tipos = esp.Tipos.Select(t => t.ToUpperInvariant()).Distinct().Where(TiposBestiario.Contains).ToList();
            if (tipos.Count == 0)
                continue;
            vistas.Add(chave);
            lista.Add(new EspecieDaHunt(chave, speciesId, tipos, nivelDe[speciesId]));
        }
        return lista;
    }

    private sealed class TotaisHunt(string nome)
    {
        public string Nome { get; } = nome;
        public double Ms { get; set; }
        public double Abates { get; set; }
        public double Spawns { get; set; }
        public Dictionary<int, double> PorChave { get; } = new();
    }

    private static Dictionary<string, TotaisHunt> TotaisPorHunt(IEnumerable<SessaoRitmo> sessoes)
    {
        var porHunt = new Dictionary<string, TotaisHunt>();
        foreach (var s in sessoes)
        {
            if (!(s.MsAtivo > 0) || !(s.Abates > 0))
                continue;
            if (!porHunt.TryGetValue(s.HuntSlug, out var t))
                porHunt[s.HuntSlug] = t = new TotaisHunt(string.IsNullOrEmpty(s.HuntNome) ? s.HuntSlug : s.HuntNome);
            t.Ms += s.MsAtivo;
            t.Abates += s.Abates;
            foreach (var (id, qtd) in s.Spawns)
            {
                if (!int.TryParse(id, NumberStyles.None, CultureInfo.InvariantCulture, out var n) || ChaveBestiario(n) is not int chave || !(qtd > 0))
                    continue;
                t.Spawns += qtd;
                t.PorChave[chave] = t.PorChave.GetValueOrDefault(chave) + qtd;
            }
        }
        return porHunt;
    }

    private static RitmoEspecie? MelhorRitmo(int chave, Dictionary<string, TotaisHunt> porHunt)
    {
        RitmoEspecie? melhor = null;
        foreach (var (slug, t) in porHunt)
        {
            var vistos = t.PorChave.GetValueOrDefault(chave);
            if (vistos == 0 || t.Spawns == 0)
                continue;
            var abatesH = vistos / t.Spawns * t.Abates / (t.Ms / MsPorHora);
            if (melhor is null || abatesH > melhor.AbatesH)
                melhor = new RitmoEspecie(slug, t.Nome, abatesH);
        }
        return melhor;
    }

    public static ResultadoBestiario Montar(EntradaBestiario e)
    {
        var abatesDex = LerAbatesDex(e.Pokedex);
        var porHunt = TotaisPorHunt(e.Sessoes);
        var tipos = TiposBestiario.ToDictionary(t => t, t => new TipoBestiario(t, 0, 0, 0));
        var especies = EspeciesDasHunts(e.Hunts, e.Catalogo).Select(b =>
        {
            var abates = abatesDex.GetValueOrDefault(b.Chave);
            var bp = BpDaEspecie(abates);
            var proximo = ProximoDegrau(abates);
            double? faltam = proximo is null ? null : proximo.Abates - abates;
            var ritmo = proximo is null ? null : MelhorRitmo(b.Chave, porHunt);
            foreach (var tipo in b.Tipos)
                if (tipos.TryGetValue(tipo, out var t))
                    tipos[tipo] = t with { Total = t.Total + 1, Bp = t.Bp + bp, Com = t.Com + (bp > 0 ? 1 : 0) };
            return new EspecieBestiario(
                b.Chave, b.SpeciesId, b.Tipos, b.NivelHunt, abates, DegrauDoBestiario(abates), bp, proximo, faltam, ritmo,
                faltam is double f && ritmo is not null ? f / ritmo.AbatesH * MsPorHora : null);
        }).ToList();
        var proximos = especies.Where(x => x.Faltam is not null)
            .OrderBy(x => x.Faltam ?? 0)
            .ThenByDescending(x => x.Abates)
            .ToList();
        return new ResultadoBestiario(TiposBestiario.Select(t => tipos[t]).ToList(), especies, proximos);
    }
}
