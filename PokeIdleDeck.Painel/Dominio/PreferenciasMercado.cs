using System.Text.Json.Nodes;

namespace PokeIdleDeck.Painel.Dominio;

public sealed record PreferenciasMercado(
    double MargemMinimaPct,
    int DiasAnuncio,
    int AmostrasMinimas,
    int DiasVendas,
    long? PrecoMin,
    long? PrecoMax,
    int PaginasMax,
    bool CompraAutomatica = false,
    double MargemCompraPct = PreferenciasMercado.MargemCompraPadrao,
    long? PrecoMaxCompra = null,
    long? GastoMaxDia = null,
    long? ReservaGold = null)
{
    public const string Chave = "pokeidleHelper.mercado";
    public const int DiasAnuncioMin = 1;
    public const int DiasAnuncioMax = 30;
    public const int PaginasMaxMin = 1;
    public const int PaginasMaxMax = 200;
    public const long PrecoMaximo = 999_999_999_999_999;
    public const int AmostrasMin = 1;
    public const int AmostrasMax = 100;
    public const int DiasVendasMin = 1;
    public const int DiasVendasMax = 60;
    public const double MargemCompraPadrao = 30;
    private const double MargemMax = 1000;

    public static PreferenciasMercado Padrao { get; } = new(15, 1, 5, 14, null, null, 60);

    public static PreferenciasMercado Ler(JsonNode? bruto)
    {
        var o = bruto as JsonObject;
        var p = Padrao;
        return new PreferenciasMercado(
            Json.NumeroFinito(Json.Campo(o, "margemMinimaPct")) is double m && m >= 0 && m <= MargemMax ? m : p.MargemMinimaPct,
            InteiroLimitado(o, "diasAnuncio", DiasAnuncioMin, DiasAnuncioMax, p.DiasAnuncio),
            InteiroLimitado(o, "amostrasMinimas", AmostrasMin, AmostrasMax, p.AmostrasMinimas),
            InteiroLimitado(o, "diasVendas", DiasVendasMin, DiasVendasMax, p.DiasVendas),
            Preco(o, "precoMin"),
            Preco(o, "precoMax"),
            InteiroLimitado(o, "paginasMax", PaginasMaxMin, PaginasMaxMax, p.PaginasMax),
            Json.Booleano(Json.Campo(o, "compraAutomatica")) ?? false,
            Json.NumeroFinito(Json.Campo(o, "margemCompraPct")) is double mc && mc > 0 ? Math.Min(mc, MargemMax) : MargemCompraPadrao,
            Preco(o, "precoMaxCompra"),
            Preco(o, "gastoMaxDia"),
            PrecoOuZero(o, "reservaGold"));
    }

    private static int InteiroLimitado(JsonObject? o, string chave, int min, int max, int padrao) =>
        Json.NumeroFinito(Json.Campo(o, chave)) is double d ? (int)Math.Min(max, Math.Max(min, Math.Floor(d + 0.5))) : padrao;

    private static long? PrecoOuZero(JsonObject? o, string chave) =>
        Json.NumeroFinito(Json.Campo(o, chave)) is double d && d >= 0 ? (long)Math.Min(PrecoMaximo, Math.Floor(d)) : null;

    private static long? Preco(JsonObject? o, string chave) =>
        Json.NumeroFinito(Json.Campo(o, chave)) is double d && d > 0 ? (long)Math.Min(PrecoMaximo, Math.Floor(d)) : null;
}
