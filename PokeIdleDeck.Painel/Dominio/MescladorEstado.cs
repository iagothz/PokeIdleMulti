using System.Text.Json;
using System.Text.Json.Nodes;

namespace PokeIdleDeck.Painel.Dominio;

public sealed class MescladorEstado
{
    private static readonly HashSet<string> Especiais = new() { "cheio", "pokemons", "pkMud", "pkFora", "dexMud", "dexFora" };
    private JsonObject? _campos;
    private List<KeyValuePair<string, JsonObject>> _pokemons = new();

    public JsonObject? Mesclar(JsonNode? parcial)
    {
        if (parcial is not JsonObject p)
            return Atual();
        var cheio = p["cheio"] is JsonNode c && Verdadeiro(c);
        if (cheio || _campos is null)
        {
            _campos = Resto(p);
            _pokemons = MapaDe(p["pokemons"]);
            return Atual();
        }
        foreach (var (k, v) in Resto(p).ToList())
            _campos[k] = v?.DeepClone();
        if (p.ContainsKey("pokemons"))
            _pokemons = MapaDe(p["pokemons"]);
        foreach (var pk in Json.Lista(p["pkMud"]))
            if (ComId(pk) is { } par)
                Definir(par.Key, par.Value);
        foreach (var id in Json.Lista(p["pkFora"]))
            if (Chave(id) is string chave)
                _pokemons.RemoveAll(x => x.Key == chave);
        if (p.ContainsKey("dexMud") || p.ContainsKey("dexFora"))
        {
            var fora = Json.Lista(p["dexFora"]).Select(TextoJs).ToHashSet();
            var dex = new JsonObject();
            if (_campos["pokedex"] is JsonObject antigo)
                foreach (var (k, v) in antigo)
                    dex[k] = v?.DeepClone();
            if (p["dexMud"] is JsonObject mud)
                foreach (var (k, v) in mud)
                    dex[k] = v?.DeepClone();
            foreach (var k in dex.Select(x => x.Key).Where(fora.Contains).ToList())
                dex.Remove(k);
            _campos["pokedex"] = dex;
        }
        return Atual();
    }

    public JsonObject? Atual()
    {
        if (_campos is null)
            return null;
        var o = _campos.DeepClone().AsObject();
        o["pokemons"] = new JsonArray(_pokemons.Select(x => (JsonNode?)x.Value.DeepClone()).ToArray());
        return o;
    }

    public void Limpar()
    {
        _campos = null;
        _pokemons.Clear();
    }

    private void Definir(string chave, JsonObject pokemon)
    {
        var i = _pokemons.FindIndex(x => x.Key == chave);
        var par = new KeyValuePair<string, JsonObject>(chave, pokemon);
        if (i >= 0)
            _pokemons[i] = par;
        else
            _pokemons.Add(par);
    }

    private static JsonObject Resto(JsonObject p)
    {
        var o = new JsonObject();
        foreach (var (k, v) in p)
            if (!Especiais.Contains(k))
                o[k] = v?.DeepClone();
        return o;
    }

    private List<KeyValuePair<string, JsonObject>> MapaDe(JsonNode? lista)
    {
        var anterior = _pokemons;
        _pokemons = new List<KeyValuePair<string, JsonObject>>();
        foreach (var pk in Json.Lista(lista))
            if (ComId(pk) is { } par)
                Definir(par.Key, par.Value);
        var novo = _pokemons;
        _pokemons = anterior;
        return novo;
    }

    private static KeyValuePair<string, JsonObject>? ComId(JsonNode? pk) =>
        pk is JsonObject o && Chave(o["id"]) is string chave ? new(chave, o.DeepClone().AsObject()) : null;

    private static string? Chave(JsonNode? id) => Json.Tipo(id) switch
    {
        JsonValueKind.String => "s:" + id!.GetValue<string>(),
        JsonValueKind.Number => "n:" + Json.Numero(id)!.Value.ToString("R", System.Globalization.CultureInfo.InvariantCulture),
        _ => null,
    };

    private static string TextoJs(JsonNode? no) => Json.Tipo(no) switch
    {
        JsonValueKind.String => no!.GetValue<string>(),
        JsonValueKind.Number => Json.Numero(no)!.Value.ToString("R", System.Globalization.CultureInfo.InvariantCulture),
        JsonValueKind.Null => "null",
        JsonValueKind.True => "true",
        JsonValueKind.False => "false",
        _ => no?.ToJsonString() ?? "undefined",
    };

    private static bool Verdadeiro(JsonNode c) => Json.Tipo(c) switch
    {
        JsonValueKind.True => true,
        JsonValueKind.False or JsonValueKind.Null => false,
        JsonValueKind.Number => Json.Numero(c) is double d && d != 0 && !double.IsNaN(d),
        JsonValueKind.String => c.GetValue<string>().Length > 0,
        _ => true,
    };
}
