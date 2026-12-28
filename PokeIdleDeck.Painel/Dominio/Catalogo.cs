using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace PokeIdleDeck.Painel.Dominio;

public enum Categoria
{
    Physical,
    Special,
}

public sealed record Golpe(string Nome, string Tipo, Categoria Categoria, double Poder, double CooldownMs, double NivelAprende);

public sealed record Bases(double Hp, double Atk, double Def, double SpAtk, double SpDef, double Speed);

public sealed record Especie(
    int PokeId,
    string Nome,
    IReadOnlyList<string> Tipos,
    IReadOnlyList<string> TiposAtaque,
    double? HuntLevel,
    Bases? Bases,
    IReadOnlyList<Golpe> Golpes,
    int EvolvesToId,
    double EvolveLevel,
    double PriceNpc);

internal sealed record GolpeBruto(string? Name, string? Type, string? Category, double? Power, double? CooldownMs, double? LearnLevel);

public sealed class CatalogoEspecies
{
    private const double PoderEspecial = 600;
    private const double CooldownEspecialMs = 60_000;

    private static readonly HashSet<string> TiposElemento = new()
    {
        "NORMAL", "FIRE", "WATER", "GRASS", "ELECTRIC", "ICE", "FIGHTING", "POISON", "GROUND",
        "FLYING", "PSYCHIC", "BUG", "ROCK", "GHOST", "DRAGON", "DARK", "STEEL", "FAIRY",
    };

    private const int OutlandMin = 2001;
    private const int OutlandMax = 2058;

    private readonly Dictionary<int, Especie> _especies = new();
    private IReadOnlyDictionary<int, int> _elos = new Dictionary<int, int>();
    private IReadOnlyDictionary<int, IReadOnlyList<int>> _ramos = new Dictionary<int, IReadOnlyList<int>>();
    private IReadOnlyDictionary<int, double> _chancesPedra = new Dictionary<int, double>();

    public int Tamanho => _especies.Count;

    internal static IEnumerable<JsonNode?> ListaDe(JsonNode? json, string chave) => json switch
    {
        JsonArray a => a,
        JsonObject o when o[chave] is JsonArray interna => interna,
        _ => Enumerable.Empty<JsonNode?>(),
    };

    private static double? Opc(JsonNode? o, string k) => Esquemas.Opcional(o, k);

    private static List<GolpeBruto>? LerGolpesBrutos(JsonNode? no)
    {
        if (no is not JsonArray a)
            return null;
        var lista = new List<GolpeBruto>();
        foreach (var g in a)
        {
            if (g is not JsonObject o)
                return null;
            string? name = o.ContainsKey("name") ? Json.Texto(o["name"]) ?? "" : null;
            lista.Add(new GolpeBruto(name, Json.Texto(o["type"]), Json.Texto(o["category"]), Opc(o, "power"), Opc(o, "cooldownMs"), Opc(o, "learnLevel")));
        }
        return lista;
    }

    private static Golpe? GolpeDe(GolpeBruto g)
    {
        if (string.IsNullOrEmpty(g.Name) || string.IsNullOrEmpty(g.Type) || g.Power is not double poder || !(poder > 0))
            return null;
        return new Golpe(g.Name, g.Type.ToUpperInvariant(), g.Category?.ToUpperInvariant() == "PHYSICAL" ? Categoria.Physical : Categoria.Special,
            poder, g.CooldownMs ?? 0, g.LearnLevel ?? 1);
    }

    private static List<string> TiposDosGolpes(IEnumerable<string?> tipos) =>
        tipos.Where(t => !string.IsNullOrEmpty(t)).Select(t => t!.ToUpperInvariant()).Distinct().ToList();

    private static Bases? BasesDe(JsonNode o)
    {
        var v = new[] { Opc(o, "baseHp"), Opc(o, "baseAtk"), Opc(o, "baseDef"), Opc(o, "baseSpAtk"), Opc(o, "baseSpDef"), Opc(o, "baseSpeed") };
        if (v.Any(x => x is null))
            return null;
        return new Bases(v[0]!.Value, v[1]!.Value, v[2]!.Value, v[3]!.Value, v[4]!.Value, v[5]!.Value);
    }

    private static string? TipoNulavel(JsonNode? o, string k) => Json.Texto(Json.Campo(o, k));

    public (int Adicionadas, int Invalidas) AdicionarJson(JsonNode? json)
    {
        int adicionadas = 0, invalidas = 0;
        foreach (var bruto in ListaDe(json, "creatures"))
        {
            var pokeId = bruto is JsonObject ? Json.CoagirCampo(bruto, "pokeId") : double.NaN;
            if (!double.IsFinite(pokeId))
            {
                invalidas++;
                continue;
            }
            var o = (JsonObject)bruto!;
            var tipos = new[] { TipoNulavel(o, "type1"), TipoNulavel(o, "type2") }
                .Where(t => !string.IsNullOrEmpty(t)).Select(t => t!.ToUpperInvariant()).Distinct().ToList();
            var brutos = o.ContainsKey("attacks") ? LerGolpesBrutos(o["attacks"]) ?? new List<GolpeBruto>() : new List<GolpeBruto>();
            var golpes = brutos.Select(GolpeDe).OfType<Golpe>().ToList();
            var tiposAtaque = TiposDosGolpes(brutos.Select(b => b.Type));
            var id = (int)pokeId;
            _especies[id] = new Especie(
                id,
                Json.Texto(o["name"]) ?? "",
                tipos,
                tiposAtaque.Count > 0 ? tiposAtaque : tipos,
                Opc(o, "huntLevel"),
                BasesDe(o),
                golpes,
                (int)(Opc(o, "evolvesToId") ?? 0),
                Opc(o, "evolveLevel") ?? 0,
                Opc(o, "priceNpc") ?? 0);
            adicionadas++;
        }
        return (adicionadas, invalidas);
    }

    public int AplicarOverridesJson(JsonNode? json)
    {
        var n = 0;
        foreach (var bruto in ListaDe(json, "overrides"))
        {
            var pokeId = bruto is JsonObject ? Json.CoagirCampo(bruto, "pokeId") : double.NaN;
            if (!double.IsFinite(pokeId) || !_especies.TryGetValue((int)pokeId, out var e))
                continue;
            var o = bruto!;
            var bases = e.Bases is null
                ? null
                : new Bases(Opc(o, "baseHp") ?? e.Bases.Hp, Opc(o, "baseAtk") ?? e.Bases.Atk, Opc(o, "baseDef") ?? e.Bases.Def,
                    Opc(o, "baseSpAtk") ?? e.Bases.SpAtk, Opc(o, "baseSpDef") ?? e.Bases.SpDef, Opc(o, "baseSpeed") ?? e.Bases.Speed);
            var brutos = Json.Tem(o, "attacks") ? LerGolpesBrutos(o["attacks"]) : null;
            var golpes = brutos is null ? e.Golpes : brutos.Select(GolpeDe).OfType<Golpe>().ToList();
            _especies[e.PokeId] = e with { Bases = bases, Golpes = golpes };
            n++;
        }
        return n;
    }

    public void CompletarGolpesEspeciais(IReadOnlySet<int> fechadas)
    {
        foreach (var e in _especies.Values.ToList())
        {
            if (e.EvolvesToId != 0 || fechadas.Contains(e.PokeId))
                continue;
            _especies[e.PokeId] = e with { Golpes = CompletarGolpes600(e) };
        }
    }

    private static List<Golpe> CompletarGolpes600(Especie e)
    {
        var categoria = (e.Bases?.Atk ?? 0) >= (e.Bases?.SpAtk ?? 0) ? Categoria.Physical : Categoria.Special;
        var golpes = e.Golpes.Select(g => g.Poder >= PoderEspecial ? g with { Categoria = categoria, CooldownMs = CooldownEspecialMs } : g).ToList();
        Golpe Especial(string tipo, int n) =>
            new($"{tipo} {PoderEspecial.ToString(CultureInfo.InvariantCulture)}{(n > 1 ? $" {n}" : "")}", tipo, categoria, PoderEspecial, CooldownEspecialMs, 1);
        foreach (var tipo in e.Tipos.Where(TiposElemento.Contains))
            if (!golpes.Any(g => g.Poder >= PoderEspecial && g.Tipo == tipo))
                golpes.Add(Especial(tipo, 1));
        var de600 = golpes.Where(g => g.Poder >= PoderEspecial && TiposElemento.Contains(g.Tipo)).ToList();
        if (de600.Count == 1)
            golpes.Add(Especial(de600[0].Tipo, 2));
        return golpes;
    }

    public int SubstituirGolpes(IReadOnlyDictionary<int, IReadOnlyList<Golpe>> porEspecie)
    {
        var n = 0;
        foreach (var (id, golpes) in porEspecie)
        {
            if (!_especies.TryGetValue(id, out var e) || golpes.Count == 0)
                continue;
            var tiposAtaque = TiposDosGolpes(golpes.Select(g => g.Tipo));
            _especies[id] = e with { Golpes = golpes, TiposAtaque = tiposAtaque.Count > 0 ? tiposAtaque : e.Tipos };
            n++;
        }
        return n;
    }

    public void DefinirElos(IReadOnlyDictionary<int, int> elos) => _elos = elos;

    public void DefinirRamos(IReadOnlyDictionary<int, IReadOnlyList<int>> ramos) => _ramos = ramos;

    public void DefinirChancesPedra(IReadOnlyDictionary<int, double> chances) => _chancesPedra = chances;

    public double? ChancePedra(int pokeId) => _chancesPedra.TryGetValue(pokeId, out var chance) ? chance : null;

    public IReadOnlyList<int> Destinos(int pokeId)
    {
        if (pokeId is >= OutlandMin and <= OutlandMax || Obter(pokeId) is not { } e)
            return [];
        var padrao = e.EvolvesToId != 0 ? e.EvolvesToId : _elos.GetValueOrDefault(pokeId);
        return _ramos.GetValueOrDefault(pokeId, []).Append(padrao)
            .Where(d => d != pokeId && _especies.ContainsKey(d))
            .Distinct()
            .ToList();
    }

    public Especie? Obter(int? pokeId) => pokeId is int id && _especies.TryGetValue(id, out var e) ? e : null;

    public IEnumerable<Especie> Todas() => _especies.Values;

    public int? IdPorNome(string nome)
    {
        var alvo = nome.Trim().ToLowerInvariant();
        int? menor = null;
        foreach (var e in _especies.Values)
            if (e.Nome.ToLowerInvariant() == alvo && (menor is null || e.PokeId < menor))
                menor = e.PokeId;
        return menor;
    }
}

public sealed class CatalogoItens
{
    private readonly Dictionary<long, Item> _itens = new();

    public int AdicionarJson(JsonNode? json)
    {
        var n = 0;
        foreach (var bruto in CatalogoEspecies.ListaDe(json, "items"))
            if (Esquemas.LerItem(bruto) is { } item)
            {
                _itens[item.Id] = item;
                n++;
            }
        return n;
    }

    public void Adicionar(IEnumerable<Item> itens)
    {
        foreach (var i in itens)
            _itens[i.Id] = i;
    }

    public Item? Obter(long id) => _itens.TryGetValue(id, out var i) ? i : null;

    public IEnumerable<Item> Todos() => _itens.Values;

    public Item? PorNome(string nome)
    {
        var alvo = nome.Trim().ToLowerInvariant();
        return _itens.Values.FirstOrDefault(i => i.Name.ToLowerInvariant() == alvo);
    }

    public string Nome(string chave)
    {
        if (chave.StartsWith("nome:", StringComparison.Ordinal))
            return chave[5..];
        var nome = double.TryParse(chave, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) && Json.Inteiro(d) ? Obter((long)d)?.Name : null;
        return string.IsNullOrEmpty(nome) ? $"Item {chave}" : nome;
    }
}
