using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace PokeIdleDeck.Painel.Dominio;

public readonly record struct IdJogo(string Texto, bool Numerico)
{
    public override string ToString() => Texto;

    public static IdJogo? Ler(JsonNode? no) => Json.Tipo(no) switch
    {
        JsonValueKind.String => new IdJogo(no!.GetValue<string>(), false),
        JsonValueKind.Number => new IdJogo(Esquemas.TextoJs(Json.Numero(no)!.Value), true),
        _ => null,
    };
}

public sealed record EspecieHunt(int PokeId, double Pontos);

public sealed record Hunt(string Slug, string Nome, double Nivel, string? Area, string? Regiao, IReadOnlyList<EspecieHunt> Especies);

public sealed record Bola(long Id, string? Name, string? Nome, double? PriceGold, bool? Compravel, double? CatchRate);

public sealed record Item(long Id, string Name, string? Category, double? NpcPrice);

public sealed record Stats(double? Hp, double? Atk, double? Def, double? SpAtk, double? SpDef, double? Speed);

public sealed record PokemonJogador(
    IdJogo Id,
    int? SpeciesId,
    double? Level,
    string? Nome,
    string? Nick,
    IReadOnlyList<string>? Tipos,
    bool? Shiny,
    double? Xp,
    double? XpNivel,
    double? XpProximo,
    Stats? Ivs,
    double? Quality,
    double? Potencia,
    Stats? Refino,
    Stats? Stats,
    double? MaxHp,
    string? TmElemental,
    bool? TmFisico,
    double? Slot,
    long? HeldItemId,
    bool? TmAoe,
    double? Hp = null);

public sealed record AutomacaoJogo(
    bool AutoBallAteCapturar,
    bool AutoBallSemParar,
    bool AutoBall,
    IReadOnlyList<long> BallIds,
    bool AutoRevive,
    IReadOnlyList<long> ReviveIds,
    bool AutoPotion,
    IReadOnlyList<long> PotionIds,
    double? HpLimiar,
    bool AutoVoltarHunt,
    bool PvpAutoFila,
    bool AutoVendaDepot = false);

public sealed record TipoBoost(string Chave, double Mult);

public sealed record ParteBonusXp(string Id, double Tr, double Pk, double? Ate);

public static partial class Esquemas
{
    [GeneratedRegex(@"^\d{1,9}$")]
    private static partial Regex IdTexto();

    public static string TextoJs(double d)
    {
        if (double.IsNaN(d))
            return "NaN";
        if (double.IsPositiveInfinity(d))
            return "Infinity";
        if (double.IsNegativeInfinity(d))
            return "-Infinity";
        return d.ToString("R", CultureInfo.InvariantCulture);
    }

    internal static double? Opcional(JsonNode? objeto, string chave, Func<double, bool>? regra = null)
    {
        if (!Json.Tem(objeto, chave))
            return null;
        var d = Json.CoagirCampo(objeto, chave);
        return double.IsFinite(d) && (regra is null || regra(d)) ? d : null;
    }

    internal static string? TextoOpcional(JsonNode? objeto, string chave) => Json.Texto(Json.Campo(objeto, chave));

    public static long? IdPositivo(string chave) =>
        IdTexto().IsMatch(chave) && long.TryParse(chave, NumberStyles.None, CultureInfo.InvariantCulture, out var n) && n > 0 && n < 1_000_000_000 ? n : null;

    public static long? IdPositivo(double? d) => d is double v && Json.Inteiro(v) && v > 0 && v < 1e9 ? (long)v : null;

    public static long? IdPositivo(IdJogo? id) => id switch
    {
        { Numerico: true } n => IdPositivo(double.Parse(n.Texto, CultureInfo.InvariantCulture)),
        { } t => IdPositivo(t.Texto),
        null => null,
    };

    public static long? IdPositivo(JsonNode? no) => Json.Tipo(no) switch
    {
        JsonValueKind.String => IdPositivo(no!.GetValue<string>()),
        JsonValueKind.Number => Json.Numero(no) is double d && Json.Inteiro(d) && d > 0 && d < 1e9 ? (long)d : null,
        _ => null,
    };

    public static Hunt? LerHunt(JsonNode? no)
    {
        if (no is not JsonObject o || Json.Texto(o["slug"]) is not { Length: > 0 } slug)
            return null;
        var nome = Json.Texto(o["nome"]) ?? "";
        var nivel = Json.CoagirCampo(o, "nivel");
        var especies = new List<EspecieHunt>();
        if (o["especies"] is JsonArray lista)
        {
            foreach (var e in lista)
            {
                var pokeId = e is JsonObject eo ? Json.CoagirCampo(eo, "pokeId") : double.NaN;
                if (!double.IsFinite(pokeId))
                {
                    especies.Clear();
                    break;
                }
                var pontos = Json.CoagirCampo(e, "pontos");
                especies.Add(new EspecieHunt((int)pokeId, double.IsFinite(pontos) ? pontos : 1));
            }
        }
        return new Hunt(slug, nome, double.IsFinite(nivel) ? nivel : 1, Json.Texto(o["area"]), Json.Texto(o["regiao"]), especies);
    }

    public static Bola? LerBola(JsonNode? no)
    {
        if (no is not JsonObject o)
            return null;
        var id = Json.CoagirCampo(o, "id");
        if (!double.IsFinite(id))
            return null;
        if ((o.ContainsKey("name") && Json.Tipo(o["name"]) != JsonValueKind.String) || (o.ContainsKey("nome") && Json.Tipo(o["nome"]) != JsonValueKind.String))
            return null;
        return new Bola((long)id, Json.Texto(o["name"]), Json.Texto(o["nome"]), Opcional(o, "priceGold"), Json.Booleano(o["compravel"]), Opcional(o, "catchRate"));
    }

    public static Item? LerItem(JsonNode? no)
    {
        if (no is not JsonObject o)
            return null;
        var id = Json.CoagirCampo(o, "id");
        if (!double.IsFinite(id))
            return null;
        return new Item((long)id, Json.Texto(o["name"]) ?? "", Json.Texto(o["category"]), Opcional(o, "npcPrice"));
    }

    public static Stats? LerStats(JsonNode? no)
    {
        if (no is not JsonObject o)
            return null;
        double? Ler(string k)
        {
            var d = Json.CoagirCampo(o, k);
            return double.IsFinite(d) && d >= 0 ? d : null;
        }
        var s = new Stats(Ler("hp"), Ler("atk"), Ler("def"), Ler("spAtk"), Ler("spDef"), Ler("speed"));
        return s is { Hp: null, Atk: null, Def: null, SpAtk: null, SpDef: null, Speed: null } ? null : s;
    }

    public static PokemonJogador? LerPokemon(JsonNode? no)
    {
        if (no is not JsonObject o || IdJogo.Ler(o["id"]) is not IdJogo id)
            return null;
        IReadOnlyList<string>? tipos = o["tipos"] is JsonArray ta && ta.All(t => Json.Tipo(t) == JsonValueKind.String)
            ? ta.Select(t => t!.GetValue<string>()).ToList()
            : null;
        double? slot = Json.Tipo(o["slot"]) == JsonValueKind.Null ? null : Opcional(o, "slot");
        var held = Opcional(o, "heldItemId", d => Json.Inteiro(d) && d > 0);
        bool? tmAoe = o.ContainsKey("tmAoe") && Json.Tipo(o["tmAoe"]) != JsonValueKind.Null ? Verdadeiro(o["tmAoe"]) : null;
        return new PokemonJogador(
            id,
            Opcional(o, "speciesId") is double sp ? (int)sp : null,
            Opcional(o, "level"),
            TextoOpcional(o, "nome"),
            TextoOpcional(o, "nick"),
            tipos,
            Json.Booleano(o["shiny"]),
            Opcional(o, "xp"),
            Opcional(o, "xpNivel"),
            Opcional(o, "xpProximo"),
            o.ContainsKey("ivs") ? LerStats(o["ivs"]) : null,
            Opcional(o, "quality", d => d > 0),
            Opcional(o, "potencia"),
            o.ContainsKey("refino") ? LerStats(o["refino"]) : null,
            o.ContainsKey("stats") ? LerStats(o["stats"]) : null,
            Opcional(o, "maxHp", d => d > 0),
            TextoOpcional(o, "tmElemental")?.ToUpperInvariant(),
            Json.Booleano(o["tmFisico"]),
            slot,
            held is double h ? (long)h : null,
            tmAoe,
            Opcional(o, "hp", d => d >= 0));
    }

    public static bool Verdadeiro(JsonNode? no) => Json.Tipo(no) switch
    {
        JsonValueKind.True => true,
        JsonValueKind.False or JsonValueKind.Null or JsonValueKind.Undefined => false,
        JsonValueKind.Number => Json.Numero(no) is double d && d != 0 && !double.IsNaN(d),
        JsonValueKind.String => no!.GetValue<string>().Length > 0,
        _ => true,
    };

    public static IReadOnlySet<int> LerEspeciesCapturadas(JsonNode? bruto)
    {
        var capturadas = new HashSet<int>();
        if (bruto is not JsonObject o)
            return capturadas;
        foreach (var (chave, entrada) in o)
        {
            if (IdPositivo(chave) is not long id || entrada is not (JsonObject or JsonArray))
                continue;
            if (Json.CoagirCampo(entrada, "c") > 0)
                capturadas.Add((int)id);
        }
        return capturadas;
    }

    public static AutomacaoJogo LerAutomacao(JsonNode? bruto)
    {
        var o = bruto as JsonObject;
        bool B(string k) => Json.Booleano(Json.Campo(o, k)) ?? false;
        IReadOnlyList<long> Ids(string k) => Json.Campo(o, k) is JsonArray a
            ? a.Select(v => Json.Coagir(v)).Where(d => Json.Inteiro(d) && d > 0).Select(d => (long)d).ToList()
            : Array.Empty<long>();
        double? hp = Json.Numero(Json.Campo(o, "hpLimiar")) is double h && h >= 0 && h <= 1 ? h : null;
        return new AutomacaoJogo(B("autoBallAteCapturar"), B("autoBallSemParar"), B("autoBall"), Ids("ballIds"), B("autoRevive"), Ids("reviveIds"),
            B("autoPotion"), Ids("potionIds"), hp, B("autoVoltarHunt"), B("pvpAutoFila"), B("autoVendaDepot"));
    }

    public static IReadOnlyDictionary<string, long> LerQuantidades(JsonNode? bruto)
    {
        var saida = new Dictionary<string, long>();
        if (bruto is not JsonObject o)
            return saida;
        foreach (var (chave, valor) in o)
        {
            var qtd = Json.Coagir(valor);
            if (IdPositivo(chave) is not long id || !double.IsFinite(qtd) || qtd < 0)
                continue;
            saida[id.ToString(CultureInfo.InvariantCulture)] = (long)Math.Floor(qtd);
        }
        return saida;
    }

    public static IReadOnlyDictionary<string, IReadOnlyDictionary<string, double>> LerTabelaTipos(JsonNode? bruto)
    {
        var vazia = new Dictionary<string, IReadOnlyDictionary<string, double>>();
        if (bruto is not JsonObject o)
            return vazia;
        var tabela = new Dictionary<string, IReadOnlyDictionary<string, double>>();
        foreach (var (tipo, linha) in o)
        {
            if (linha is not JsonObject lo)
                return vazia;
            var mapa = new Dictionary<string, double>();
            foreach (var (alvo, valor) in lo)
            {
                if (Json.Numero(valor) is not double d)
                    return vazia;
                mapa[alvo] = d;
            }
            tabela[tipo] = mapa;
        }
        return tabela;
    }

    public static TipoBoost? LerTipoBoost(JsonNode? no)
    {
        if (no is not JsonObject o || Json.Texto(o["chave"]) is not { Length: > 0 } chave)
            return null;
        return Opcional(o, "mult", d => d > 0) is double mult && o.ContainsKey("mult") ? new TipoBoost(chave, mult) : null;
    }

    public static ParteBonusXp? LerParteBonusXp(JsonNode? no)
    {
        if (no is not JsonObject o || Json.Texto(o["id"]) is not { Length: > 0 } id)
            return null;
        double Fator(string k) => Json.CoagirCampo(o, k) is var d && double.IsFinite(d) && d > 0 ? d : 1;
        return new ParteBonusXp(id, Fator("tr"), Fator("pk"), Opcional(o, "ate"));
    }
}
