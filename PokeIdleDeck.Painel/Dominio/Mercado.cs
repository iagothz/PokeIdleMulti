using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace PokeIdleDeck.Painel.Dominio;

public enum Moeda
{
    Ouro,
    Outra,
}

public record FichaMercado
{
    public int EspecieId { get; init; }

    public string Nome { get; init; } = "";

    public string Forma { get; init; } = "";

    public int Nivel { get; init; }

    public double? Nota { get; init; }

    public double? IvTotal { get; init; }

    public double? Qualidade { get; init; }

    public bool Shiny { get; init; }

    public bool P5 { get; init; }

    public double? Refino { get; init; }

    public bool Lendario { get; init; }

    public bool Mitico { get; init; }
}

public record AnuncioMercado : FichaMercado
{
    public AnuncioMercado()
    {
    }

    public AnuncioMercado(FichaMercado ficha)
        : base(ficha)
    {
    }

    public string Id { get; init; } = "";

    public double Preco { get; init; }

    public Moeda Moeda { get; init; } = Moeda.Ouro;

    public long Qtd { get; init; } = 1;

    public double? RetidoAte { get; init; }

    public double? ExpiraEm { get; init; }

    public bool Meu { get; init; }

    public long VistoEm { get; init; }
}

public sealed record VendaMercado : FichaMercado
{
    public VendaMercado()
    {
    }

    public VendaMercado(FichaMercado ficha)
        : base(ficha)
    {
    }

    public string Chave { get; init; } = "";

    public string? PokemonId { get; init; }

    public double Preco { get; init; }

    public Moeda Moeda { get; init; } = Moeda.Ouro;

    public double Em { get; init; }
}

public abstract record RespostaMercado(int Pagina);

public sealed record RespostaVitrine(int Pagina, int? TotalPaginas, IReadOnlyList<AnuncioMercado> Anuncios, int Invalidos, int Linhas, string? Ordem)
    : RespostaMercado(Pagina);

public sealed record RespostaHistoricoGlobal(int Pagina, bool TemMais, long? Seq, IReadOnlyList<VendaMercado> Vendas, int Invalidos)
    : RespostaMercado(Pagina);

public static class JsonMercado
{
    public static JsonSerializerOptions Opcoes { get; } = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };
}

public static class LeituraMercado
{
    private const string MoedaOuro = "gold";
    private const int PotenciaP5 = 5;
    private const double InteiroSeguroMax = 9_007_199_254_740_991;

    public static RespostaMercado? LerRespostaMercado(JsonNode? dados, long agora, string? nick)
    {
        if (dados is not JsonObject o || Json.Texto(o["t"]) != "market")
            return null;
        var aba = Json.Texto(o["aba"]);
        if (aba is not ("vitrine" or "historicoGlobal"))
            return null;
        var pagina = InteiroSeguro(o["pagina"]) is double p && p >= 0 && p <= int.MaxValue ? (int)p : 0;
        var linhas = o["linhas"] as JsonArray ?? [];
        if (aba == "vitrine")
            return LerVitrine(o, pagina, linhas, agora, nick);
        var (vendas, invalidosVendas) = LerLinhas(linhas, LerVenda);
        long? seq = InteiroSeguro(o["seq"]) is double s ? (long)s : null;
        return new RespostaHistoricoGlobal(pagina, Json.Booleano(o["temMais"]) ?? false, seq, vendas, invalidosVendas);
    }

    private static RespostaVitrine LerVitrine(JsonObject o, int pagina, JsonArray linhas, long agora, string? nick)
    {
        var (anuncios, invalidos) = LerLinhas(linhas, l => LerAnuncio(l, agora, nick));
        double? total = InteiroSeguro(o["total"]) is double t && t >= 0 ? t : null;
        double? porPagina = InteiroSeguro(o["porPagina"]) is double pp && pp > 0 ? pp : null;
        int? totalPaginas = total is double tt && porPagina is double ppp ? (int)Math.Max(1, Math.Ceiling(tt / ppp)) : null;
        var ordem = Json.Texto(o["ordem"]) is { Length: <= 40 } ord ? ord : null;
        return new RespostaVitrine(pagina, totalPaginas, anuncios, invalidos, linhas.Count, ordem);
    }

    private static (List<T> Validos, int Invalidos) LerLinhas<T>(JsonArray linhas, Func<JsonNode?, T?> converter)
        where T : class
    {
        var validos = new List<T>();
        var invalidos = 0;
        foreach (var linha in linhas)
        {
            if (converter(linha) is { } valido)
                validos.Add(valido);
            else
                invalidos++;
        }
        return (validos, invalidos);
    }

    private static AnuncioMercado? LerAnuncio(JsonNode? no, long agora, string? nick)
    {
        if (no is not JsonObject a || !Pokemon(a) || Id(a["id"]) is not string id)
            return null;
        if (Json.NumeroFinito(a["preco"]) is not double preco || preco <= 0 || LerFicha(a["ficha"]).Ficha is not { } ficha)
            return null;
        var qtd = InteiroSeguro(a["qtd"]) is double q && q > 0 ? (long)q : 1;
        var vendedor = Json.Texto(a["vendedor"]);
        return new AnuncioMercado(ficha)
        {
            Id = id,
            Preco = preco,
            Moeda = Moeda.Ouro,
            Qtd = qtd,
            RetidoAte = Json.NumeroFinito(a["compravelEm"]),
            ExpiraEm = Json.NumeroFinito(a["expiraEm"]),
            Meu = nick is not null && vendedor == nick,
            VistoEm = agora,
        };
    }

    private static VendaMercado? LerVenda(JsonNode? no)
    {
        if (no is not JsonObject v || !Pokemon(v))
            return null;
        if (Json.NumeroFinito(v["bruto"]) is not double bruto || bruto <= 0 || Json.NumeroFinito(v["em"]) is not double em || em <= 0)
            return null;
        var (lida, pokemonId) = LerFicha(v["ficha"]);
        if (lida is not { } ficha)
            return null;
        var chave = Id(v["id"]) ?? $"{ficha.EspecieId}:{NumeroJs(bruto)}:{NumeroJs(em)}:{ficha.Nivel}";
        return new VendaMercado(ficha) { Chave = chave, PokemonId = pokemonId, Preco = bruto, Moeda = Moeda.Ouro, Em = em };
    }

    private static bool Pokemon(JsonObject o) => Json.Texto(o["tipo"]) == "pokemon" && Json.Texto(o["moeda"]) == MoedaOuro;

    private static (FichaMercado? Ficha, string? Id) LerFicha(JsonNode? no)
    {
        if (no is not JsonObject f)
            return (null, null);
        if (InteiroSeguro(f["speciesId"]) is not double especie || especie <= 0 || especie > int.MaxValue)
            return (null, null);
        if (InteiroSeguro(f["level"]) is not double nivel || nivel <= 0 || nivel > int.MaxValue)
            return (null, null);
        var ficha = new FichaMercado
        {
            EspecieId = (int)especie,
            Nome = Json.Texto(f["nome"]) is { Length: <= 60 } nome ? nome : "",
            Forma = "",
            Nivel = (int)nivel,
            Nota = Json.NumeroFinito(f["nota"]),
            IvTotal = TotalDeIvs(f),
            Qualidade = Json.NumeroFinito(f["quality"]),
            Shiny = Json.Booleano(f["shiny"]) ?? false,
            P5 = InteiroSeguro(f["potencia"]) == PotenciaP5,
            Refino = Json.NumeroFinito(f["refinoTotal"]),
            Lendario = false,
            Mitico = false,
        };
        return (ficha, Id(f["id"]));
    }

    private static double? TotalDeIvs(JsonObject f)
    {
        if (Json.NumeroFinito(f["ivTotal"]) is double total)
            return total;
        if (f["ivs"] is not JsonObject ivs || ivs.Count == 0)
            return null;
        var soma = 0.0;
        foreach (var (_, valor) in ivs)
        {
            if (Json.NumeroFinito(valor) is not double d)
                return null;
            soma += d;
        }
        return soma;
    }

    private static string? Id(JsonNode? no)
    {
        if (InteiroSeguro(no) is double d)
            return NumeroJs(d);
        return Json.Texto(no) is { Length: >= 1 and <= 40 } s ? s : null;
    }

    private static double? InteiroSeguro(JsonNode? no) =>
        Json.NumeroFinito(no) is double d && Json.Inteiro(d) && Math.Abs(d) <= InteiroSeguroMax ? d : null;

    private static string NumeroJs(double d) =>
        Json.Inteiro(d) && Math.Abs(d) < 1e21 ? d.ToString("F0", CultureInfo.InvariantCulture) : Esquemas.TextoJs(d);
}
