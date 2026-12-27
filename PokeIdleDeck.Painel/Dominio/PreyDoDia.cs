using System.Globalization;
using System.Text.Json.Nodes;

namespace PokeIdleDeck.Painel.Dominio;

public sealed record CartelaPrey(IReadOnlyList<int> Lista, int? Pk, string? Bonus, int? Estrelas, int RoletadasDeLista)
{
    private static readonly IReadOnlyDictionary<string, int> ValorPorEstrela = new Dictionary<string, int>
    {
        ["dano"] = 10,
        ["defesa"] = 10,
        ["captura"] = 3,
        ["spawn"] = 1,
    };

    public int? Valor => Bonus is not null && Estrelas is int e && ValorPorEstrela.TryGetValue(Bonus, out var v) ? v * e : null;

    public static bool BonusValido(string? bonus) => bonus is not null && ValorPorEstrela.ContainsKey(bonus);
}

public sealed record PreyDoDia(string Dia, IReadOnlyList<CartelaPrey?> Cartelas, int Liberadas)
{
    public const int TotalCartelas = 2;
    public const int Opcoes = 9;
    private const long AntecipacaoMs = 3 * 3_600_000;
    private const int HoennAntigoMin = 13_000;
    private const int HoennAntigoMax = 14_000;

    public static string ChaveDoDia(long agoraMs) =>
        DateTimeOffset.FromUnixTimeMilliseconds(agoraMs + AntecipacaoMs).UtcDateTime.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    public static PreyDoDia Ler(JsonNode? automacao, long agoraMs)
    {
        var dia = ChaveDoDia(agoraMs);
        var o = automacao as JsonObject;
        var liberadas = Json.CoagirCampo(o, "preyCartela2") > 0 ? TotalCartelas : 1;
        var prey = Json.Campo(o, "prey") as JsonObject;
        var cartelas = Json.Texto(Json.Campo(prey, "dia")) == dia && Json.Campo(prey, "cartelas") is JsonArray a ? a : [];
        return new PreyDoDia(dia, Enumerable.Range(0, TotalCartelas).Select(i => i < cartelas.Count ? LerCartela(cartelas[i]) : null).ToList(), liberadas);
    }

    private static CartelaPrey? LerCartela(JsonNode? no)
    {
        if (no is not JsonObject o || Json.Campo(o, "lista") is not JsonArray bruta)
            return null;
        var ids = bruta.Select(LerEspecie).Distinct().ToList();
        if (ids.Count is 0 or > Opcoes || ids.Any(i => i is null))
            return null;
        var lista = ids.Select(i => i!.Value).ToList();
        var pk = LerEspecie(Json.Campo(o, "pk"));
        var bonus = Json.Texto(Json.Campo(o, "bonus"));
        var estrelas = Esquemas.Opcional(o, "est", d => Json.Inteiro(d) && d is >= 1 and <= 5);
        var temResultado = CartelaPrey.BonusValido(bonus) && estrelas is not null;
        var n = Json.Campo(o, "n") is JsonArray { Count: > 0 } c ? Json.Coagir(c[0]) : 0;
        return new CartelaPrey(
            lista,
            pk is int p && lista.Contains(p) ? p : null,
            temResultado ? bonus : null,
            temResultado ? (int)estrelas!.Value : null,
            double.IsFinite(n) && n >= 1 ? (int)Math.Min(n, 1000) : 0);
    }

    private static int? LerEspecie(JsonNode? no)
    {
        var d = Json.Tipo(no) is System.Text.Json.JsonValueKind.Number or System.Text.Json.JsonValueKind.String ? Json.Coagir(no) : double.NaN;
        if (!Json.Inteiro(d) || d <= 0 || d > int.MaxValue)
            return null;
        var id = (int)d;
        return id is > HoennAntigoMin and < HoennAntigoMax ? id - HoennAntigoMin : id;
    }
}
