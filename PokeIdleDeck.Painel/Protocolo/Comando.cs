using System.Text.Json.Nodes;

namespace PokeIdleDeck.Painel.Protocolo;

public sealed class Comando
{
    private readonly JsonObject _corpo;

    internal Comando(string t, JsonObject corpo)
    {
        T = t;
        _corpo = corpo;
    }

    public string T { get; }

    public string ParaJson() => _corpo.ToJsonString();

    public JsonObject Corpo() => _corpo.DeepClone().AsObject();

    public static Comando? HuntSelect(string slug) => Montar("hunt.select", ("slug", slug));

    public static Comando? TeamActive(string pokemonId) => Montar("team.active", ("pokemonId", pokemonId));

    public static Comando? TeamActive(long pokemonId) => Montar("team.active", ("pokemonId", pokemonId));

    public static Comando? OutlandTier(int tier) => Montar("outland.tier", ("tier", tier));

    public static Comando TopCatchPedir() => Montar("topcatch.pedir")!;

    public static Comando RankingPedir() => Montar("ranking.pedir", ("aba", "capturas"))!;

    public static Comando WikiEconomia() => Montar("wiki.economia")!;

    public static Comando PasseResgatar() => Montar("passe.resgatar")!;

    public static Comando? PreyRoletarGratis(int cartela, string dia) =>
        Montar("prey.roletar", ("cartela", cartela), ("categoria", "tudo"), ("dia", dia), ("n", 0));

    public static Comando? PreyEscolher(int cartela, string dia, int pk) =>
        Montar("prey.escolher", ("cartela", cartela), ("dia", dia), ("pk", pk));

    public static Comando? MarketAnuncio(long id) => Montar("market.anuncio", ("id", id));

    public static Comando? MarketHistoricoCompras(int seq) => Montar("market.historicoCompras", ("pagina", 0), ("seq", seq));

    public static Comando? MarketComprarPokemon(long id, long preco) =>
        Montar("market.comprar", ("id", id), ("qtd", 1), ("preco", preco), ("moeda", "gold"), ("sorteioUi", 1));

    public static Comando ShopAutoVendaDepot(bool ativo) => Montar("shop.autoVendaDepot", ("ativo", ativo))!;

    public static Comando? MarketHistoricoGlobal(int pagina, int seq, string? busca = null) =>
        Montar("market.historicoGlobal", ("pagina", pagina), ("seq", seq), ("tipo", "pokemon"), ("moeda", "gold"), ("busca", busca));

    public static Comando? MarketListar(JsonObject campos)
    {
        var o = campos.DeepClone().AsObject();
        o.Remove("t");
        var corpo = new JsonObject { ["t"] = "market.listar" };
        foreach (var (k, v) in o)
            corpo[k] = v?.DeepClone();
        return Comandos.Ler(corpo);
    }

    private static Comando? Montar(string t, params (string chave, object? valor)[] campos)
    {
        var o = new JsonObject { ["t"] = t };
        foreach (var (chave, valor) in campos)
        {
            switch (valor)
            {
                case null:
                    break;
                case JsonNode no:
                    o[chave] = no;
                    break;
                case string s:
                    o[chave] = s;
                    break;
                case bool b:
                    o[chave] = b;
                    break;
                case int i:
                    o[chave] = i;
                    break;
                case long l:
                    o[chave] = l;
                    break;
                case double d:
                    o[chave] = d;
                    break;
                default:
                    throw new ArgumentException("tipo de campo não suportado: " + valor.GetType().Name, chave);
            }
        }
        return Comandos.Ler(o);
    }
}
