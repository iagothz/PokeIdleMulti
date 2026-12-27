using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace PokeIdleDeck.Painel.Dominio;

public enum SiteLive
{
    Twitch,
    Kick,
}

public enum BonusLive
{
    Xp,
    Captura,
    Shiny,
}

public enum OfertaBonus
{
    Desconhecida,
    Tem,
    SemEste,
    SemPokeIdle,
}

public sealed record DetalheCanal(bool? NoAr, int? Espectadores, Uri? Foto, string? Nome)
{
    public static DetalheCanal Desconhecido { get; } = new(null, null, null, null);
}

public sealed record SaldoCanal(DateTime Em, int? Pontos, int? Custo, int? Horas, string? Titulo, bool Pausado, OfertaBonus Oferta, string? Problema);

public sealed record CanalLive(string Canal)
{
    public string? Nome { get; init; }
    public bool Aberta { get; init; }
    public bool? NoAr { get; init; }
    public bool FechadaPorVoce { get; init; }
    public int? Espectadores { get; init; }
    public Uri? Foto { get; init; }
    public SaldoCanal? Saldo { get; init; }
    public int GanhoHora { get; init; }
    public int? SemRenderMin { get; init; }
    public bool Resgatando { get; init; }
}

public sealed record SiteLives(SiteLive Site)
{
    public int Vagas { get; init; }
    public IReadOnlyList<CanalLive> Canais { get; init; } = [];
    public BonusLive? Bonus { get; init; }
    public bool? Vinculado { get; init; }
    public IReadOnlyDictionary<BonusLive, int>? Restam { get; init; }
    public string? Problema { get; init; }
}

public sealed record MomentoLives(int Conta, string NomeConta)
{
    public bool Ligada { get; init; }
    public bool ContaParada { get; init; }
    public bool Guarda { get; init; }
    public bool BauTwitch { get; init; }
    public string? Mensagem { get; init; }
    public IReadOnlyList<SiteLives> Sites { get; init; } = [];
    public IReadOnlyList<string> Resgates { get; init; } = [];
}

public static partial class LeituraLives
{
    public const string RespostaEstranha = "resposta estranha do site";
    private const int MaxNome = 40;
    private const int MaxTitulo = 80;
    private const int MaxMotivo = 120;
    private static readonly string[] HostsDeFoto = ["static-cdn.jtvnw.net", "files.kick.com"];

    public static IReadOnlyDictionary<string, DetalheCanal> Twitch(IReadOnlyList<string> canais, string json)
    {
        var resultado = canais.Distinct().ToDictionary(c => c, _ => DetalheCanal.Desconhecido);
        Ler(json, raiz =>
        {
            if (Campo(Campo(raiz, "data"), "users") is not { ValueKind: JsonValueKind.Array } usuarios)
                return;
            var achados = new Dictionary<string, DetalheCanal>(StringComparer.OrdinalIgnoreCase);
            foreach (var u in usuarios.EnumerateArray())
            {
                if (Cadeia(u, "login") is not { } login)
                    continue;
                var live = Campo(u, "stream");
                var noAr = live is { ValueKind: JsonValueKind.Object };
                achados[login] = new DetalheCanal(noAr, noAr ? Inteiro(live, "viewersCount") : null, Foto(Cadeia(u, "profileImageURL")), Texto(Cadeia(u, "displayName"), MaxNome));
            }
            foreach (var canal in resultado.Keys.ToList())
                resultado[canal] = achados.GetValueOrDefault(canal) ?? new DetalheCanal(false, null, null, null);
        });
        return resultado;
    }

    public static DetalheCanal Kick(string json)
    {
        var resultado = DetalheCanal.Desconhecido;
        Ler(json, raiz =>
        {
            var live = Campo(raiz, "livestream");
            bool? noAr = live switch
            {
                null => null,
                { ValueKind: JsonValueKind.Object } => Campo(live, "is_live") is not { ValueKind: JsonValueKind.False },
                _ => false,
            };
            var usuario = Campo(raiz, "user");
            resultado = new DetalheCanal(noAr, noAr == true ? Inteiro(live, "viewer_count") : null, Foto(Cadeia(usuario, "profile_pic")), Texto(Cadeia(usuario, "username"), MaxNome));
        });
        return resultado;
    }

    public static SaldoCanal Saldo(string json, DateTime agora)
    {
        var resultado = new SaldoCanal(agora, null, null, null, null, false, OfertaBonus.Desconhecida, RespostaEstranha);
        Ler(json, raiz =>
        {
            if (raiz.ValueKind != JsonValueKind.Object)
                return;
            var pontos = Inteiro(raiz, "points");
            var erro = Texto(Cadeia(raiz, "error"), MaxMotivo);
            if (pontos is null)
            {
                resultado = resultado with { Problema = erro ?? RespostaEstranha };
                return;
            }
            var custo = Inteiro(raiz, "cost");
            var titulo = Cadeia(raiz, "title");
            var oferta = custo is not null ? OfertaBonus.Tem
                : Campo(raiz, "pokeidle") is not { } outro ? OfertaBonus.Desconhecida
                : outro.ValueKind == JsonValueKind.True ? OfertaBonus.SemEste
                : OfertaBonus.SemPokeIdle;
            var problema = custo is null && oferta == OfertaBonus.Desconhecida ? erro : null;
            resultado = new SaldoCanal(agora, pontos, custo, custo is null ? null : Horas(titulo, Cadeia(raiz, "about")), Texto(titulo, MaxTitulo),
                Campo(raiz, "paused") is { ValueKind: JsonValueKind.True }, oferta, problema);
        });
        return resultado;
    }

    public static Uri? Foto(string? endereco) =>
        Uri.TryCreate(endereco, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps && uri.IsDefaultPort && uri.UserInfo.Length == 0
        && HostsDeFoto.Contains(uri.Host, StringComparer.OrdinalIgnoreCase) ? uri : null;

    public static int? Horas(string? titulo, string? descricao)
    {
        foreach (var texto in new[] { titulo, descricao })
            if (texto is not null && DuracaoEmHoras().Match(texto) is { Success: true } m && int.TryParse(m.Groups[1].Value, CultureInfo.InvariantCulture, out var horas) && horas > 0)
                return horas;
        return null;
    }

    public static bool CanalValido(string? nome) => nome is not null && NomeDeCanal().IsMatch(nome);

    public static string? Texto(string? bruto, int maximo)
    {
        if (bruto is null)
            return null;
        var limpo = new StringBuilder();
        foreach (var runa in bruto.EnumerateRunes())
            if (Rune.GetUnicodeCategory(runa) is not (UnicodeCategory.Control or UnicodeCategory.Format or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator))
                limpo.Append(runa);
        var texto = limpo.ToString().Trim();
        if (texto.Length == 0)
            return null;
        if (texto.Length <= maximo)
            return texto;
        var corte = maximo - 1;
        if (char.IsHighSurrogate(texto[corte - 1]))
            corte--;
        return texto[..corte] + "…";
    }

    private static void Ler(string json, Action<JsonElement> usar)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            usar(doc.RootElement);
        }
        catch (Exception erro) when (erro is JsonException or InvalidOperationException)
        {
            return;
        }
    }

    private static JsonElement? Campo(JsonElement? pai, string nome) =>
        pai is { ValueKind: JsonValueKind.Object } objeto && objeto.TryGetProperty(nome, out var valor) ? valor : null;

    private static string? Cadeia(JsonElement? pai, string nome) =>
        Campo(pai, nome) is { ValueKind: JsonValueKind.String } valor ? valor.GetString() : null;

    private static int? Inteiro(JsonElement? pai, string nome) =>
        Campo(pai, nome) is { ValueKind: JsonValueKind.Number } valor && valor.TryGetInt32(out var n) && n >= 0 ? n : null;

    [GeneratedRegex(@"\b(\d{1,3})\s*h(?:oras?)?\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex DuracaoEmHoras();

    [GeneratedRegex(@"^[A-Za-z0-9_\-]{1,50}\z", RegexOptions.CultureInvariant)]
    private static partial Regex NomeDeCanal();
}
