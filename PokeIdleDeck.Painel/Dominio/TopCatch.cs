using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace PokeIdleDeck.Painel.Dominio;

public enum TipoBoostTopCatch
{
    Xp,
    Pokexp,
    Shiny,
}

public abstract record PremioMarco;

public sealed record PremioBoost(TipoBoostTopCatch Boost, double Horas) : PremioMarco;

public sealed record PremioBola(long Id, long Qtd) : PremioMarco;

public sealed record MarcoTopCatch(int Marco, IReadOnlyList<PremioMarco> Premios);

public sealed record LinhaRankingCapturas(string Nick, double Valor, double Level);

public sealed record PosicaoTopCatch(int Pos, bool Dentro, double? Corte, double? FaltaParaEntrar, LinhaRankingCapturas? Acima);

public sealed record RankingTopCatch(string Semana, IReadOnlyList<LinhaRankingCapturas> Linhas, long Em);

public sealed record SituacaoTopCatch(string Semana, int N, int MarcoPago, bool Estreia, IReadOnlySet<string>? Especies, RankingTopCatch? Ranking, long? AtualizadoEm);

public static partial class TopCatch
{
    private const long MinutoMs = 60_000;
    public const long SemanaMs = 7 * 24 * 60 * MinutoMs;
    public const long FusoBrasiliaMs = 3 * 60 * MinutoMs;
    public const int MaxEspeciesSemana = 3000;
    public const int MaxLinhasRanking = 500;
    public const int PremiadosTopCatch = 100;

    private static PremioMarco B(TipoBoostTopCatch b, double h) => new PremioBoost(b, h);

    private static PremioMarco[] Tres(double h) => new[] { B(TipoBoostTopCatch.Xp, h), B(TipoBoostTopCatch.Pokexp, h), B(TipoBoostTopCatch.Shiny, h) };

    public static IReadOnlyList<MarcoTopCatch> MarcosTopCatch { get; } = new[]
    {
        new MarcoTopCatch(10, new[] { B(TipoBoostTopCatch.Xp, 0.5) }),
        new MarcoTopCatch(25, new[] { B(TipoBoostTopCatch.Pokexp, 0.5) }),
        new MarcoTopCatch(50, new[] { B(TipoBoostTopCatch.Xp, 1), B(TipoBoostTopCatch.Pokexp, 1) }),
        new MarcoTopCatch(100, new[] { B(TipoBoostTopCatch.Shiny, 0.5) }),
        new MarcoTopCatch(150, Tres(0.5)),
        new MarcoTopCatch(200, Tres(1)),
        new MarcoTopCatch(300, Tres(2)),
        new MarcoTopCatch(400, new[] { B(TipoBoostTopCatch.Shiny, 12) }),
        new MarcoTopCatch(600, new PremioMarco[] { new PremioBola(5, 1000), B(TipoBoostTopCatch.Shiny, 24) }),
    };

    public static IReadOnlyList<(int Ate, int Diamantes)> FaixasTopCatch { get; } = new[] { (1, 50), (10, 20), (100, 5) };

    [GeneratedRegex(@"^\d{4}-\d{2}-\d{2}$")]
    private static partial Regex SemanaRe();

    [GeneratedRegex(@"^[1-9]\d{0,6}$")]
    internal static partial Regex ChaveRe();

    public static string SemanaDe(long t)
    {
        var b = DateTimeOffset.FromUnixTimeMilliseconds(t - FusoBrasiliaMs).UtcDateTime.Date;
        return b.AddDays(-(int)b.DayOfWeek).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    }

    public static long InicioDaSemana(string s) =>
        new DateTimeOffset(DateTime.ParseExact(s, "yyyy-MM-dd", CultureInfo.InvariantCulture), TimeSpan.Zero).ToUnixTimeMilliseconds() + FusoBrasiliaMs;

    public static long FimDaSemana(string s) => InicioDaSemana(s) + SemanaMs;

    public static bool EhSemana(string? s) =>
        s is not null && SemanaRe().IsMatch(s)
        && DateTime.TryParseExact(s, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d)
        && d.DayOfWeek == DayOfWeek.Sunday;

    public static MarcoTopCatch? ProximoMarco(int n) => MarcosTopCatch.FirstOrDefault(m => m.Marco > n);

    public static int? PremioDaPosicao(int pos)
    {
        if (pos < 1)
            return null;
        foreach (var (ate, diamantes) in FaixasTopCatch)
            if (pos <= ate)
                return diamantes;
        return null;
    }

    public static PosicaoTopCatch PosicaoNoRanking(int n, IReadOnlyList<LinhaRankingCapturas> linhas, string? nick, double nivel)
    {
        var acima = linhas.Where(l => l.Nick != nick).Where(l => l.Valor > n || (l.Valor == n && l.Level >= nivel)).ToList();
        var pos = acima.Count + 1;
        double? corte = linhas.Count >= PremiadosTopCatch ? linhas[PremiadosTopCatch - 1].Valor : null;
        var dentro = pos <= PremiadosTopCatch;
        return new PosicaoTopCatch(pos, dentro, corte,
            dentro || corte is null ? null : Math.Max(1, corte.Value - n + 1),
            acima.Count > 0 ? acima[^1] : null);
    }

    internal static string Textual(JsonNode? no) => Json.Tipo(no) switch
    {
        JsonValueKind.String => no!.GetValue<string>(),
        JsonValueKind.Number => no!.ToJsonString(),
        JsonValueKind.True => "true",
        JsonValueKind.False => "false",
        JsonValueKind.Null => "null",
        _ => "",
    };
}

public sealed class RastreadorTopCatch
{
    private string? _semana;
    private int _n;
    private int _marcoPago;
    private bool _estreia;
    private HashSet<string>? _especies;
    private RankingTopCatch? _ranking;
    private long? _atualizadoEm;

    public int Versao { get; private set; }

    private static string? Semana(JsonNode? no) => Json.Texto(no) is string s && TopCatch.EhSemana(s) ? s : null;

    private static int Contagem(JsonNode? o, string chave)
    {
        var d = Json.CoagirCampo(o, chave);
        return double.IsFinite(d) ? (int)Math.Max(0, d) : 0;
    }

    private void Virar(string s)
    {
        if (_semana is not null && string.CompareOrdinal(s, _semana) <= 0)
            return;
        _semana = s;
        _n = 0;
        _marcoPago = 0;
        _estreia = false;
        _especies = null;
        if (_ranking is not null && string.CompareOrdinal(_ranking.Semana, s) < 0)
            _ranking = null;
    }

    private bool Velha(string s) => _semana is not null && string.CompareOrdinal(s, _semana) < 0;

    public bool AoEstado(JsonNode? bruto, long em)
    {
        if (bruto is not JsonObject o || Semana(o["s"]) is not string s || Velha(s))
            return false;
        Virar(s);
        _n = Contagem(o, "n");
        _marcoPago = Contagem(o, "r");
        _estreia = Json.Booleano(o["ini"]) == true;
        _atualizadoEm = em;
        Versao++;
        return true;
    }

    public bool AoResposta(JsonNode? bruto, long em)
    {
        if (bruto is not JsonObject o || Semana(o["s"]) is not string s || Velha(s))
            return false;
        Virar(s);
        _especies = new HashSet<string>(LerChaves(o["e"]));
        var n = Json.CoagirCampo(o, "n");
        if (double.IsFinite(n))
            _n = (int)Math.Max(0, n);
        if (o.ContainsKey("ini"))
            _estreia = Json.Booleano(o["ini"]) == true;
        _atualizadoEm = em;
        Versao++;
        return true;
    }

    public bool AoCapturaNova(JsonNode? bruto, long em)
    {
        if (bruto is not JsonObject o || Json.Texto(o["k"]) != "topCatchNova")
            return false;
        var chave = o["chave"] is null ? "" : TopCatch.Textual(o["chave"]);
        if (!TopCatch.ChaveRe().IsMatch(chave))
            return false;
        var s = Semana(o["s"]) ?? _semana ?? TopCatch.SemanaDe(em);
        if (Velha(s))
            return false;
        Virar(s);
        if (_especies is not null && _especies.Count < TopCatch.MaxEspeciesSemana)
            _especies.Add(chave);
        var n = Json.CoagirCampo(o, "n");
        _n = double.IsFinite(n) ? (int)Math.Max(_n, n) : _n + (Json.Booleano(o["pontua"]) == false ? 0 : 1);
        _atualizadoEm = em;
        Versao++;
        return true;
    }

    public bool AoRanking(JsonNode? bruto, long em)
    {
        if (bruto is not JsonObject o || Json.Texto(o["aba"]) != "capturas")
            return false;
        var semana = Semana(o["semana"]) ?? _semana ?? TopCatch.SemanaDe(em);
        if (Velha(semana))
            return false;
        _ranking = new RankingTopCatch(semana, LerLinhas(o["linhas"]), em);
        Versao++;
        return true;
    }

    public bool VerificarVirada(long agora)
    {
        var s = TopCatch.SemanaDe(agora);
        if (_semana is null || string.CompareOrdinal(s, _semana) <= 0)
            return false;
        Virar(s);
        Versao++;
        return true;
    }

    public SituacaoTopCatch? Situacao() =>
        _semana is null ? null : new SituacaoTopCatch(_semana, _n, _marcoPago, _estreia, _especies?.ToHashSet(), _ranking, _atualizadoEm);

    private static List<string> LerChaves(JsonNode? bruto)
    {
        var chaves = new List<string>();
        void Adicionar(string s)
        {
            if (TopCatch.ChaveRe().IsMatch(s) && chaves.Count < TopCatch.MaxEspeciesSemana)
                chaves.Add(s);
        }
        if (bruto is JsonArray a)
            foreach (var item in a)
                Adicionar(item is JsonArray par ? (par.Count > 0 ? TopCatch.Textual(par[0]) : "") : TopCatch.Textual(item));
        else if (bruto is JsonObject o)
            foreach (var (k, _) in o)
                Adicionar(k);
        return chaves;
    }

    private static List<LinhaRankingCapturas> LerLinhas(JsonNode? bruto)
    {
        var linhas = new List<LinhaRankingCapturas>();
        if (bruto is not JsonArray a)
            return linhas;
        foreach (var l in a.Take(TopCatch.MaxLinhasRanking))
        {
            if (l is not JsonObject o || Json.Texto(o["nick"]) is not string nick)
                continue;
            var valor = Json.CoagirCampo(o, "valor");
            if (!double.IsFinite(valor))
                continue;
            var level = Json.CoagirCampo(o, "level");
            linhas.Add(new LinhaRankingCapturas(nick.Length > 40 ? nick[..40] : nick, valor, double.IsFinite(level) ? level : 0));
        }
        return linhas;
    }
}
