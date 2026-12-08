using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Web.WebView2.Core;

namespace PokeIdleMulti;

internal sealed record VoteState(bool LoggedIn, bool Active, DateTime? NextVoteAt, string? Url, string? Nick,
    int Votes = 0, int InPair = 0, int PerPair = 0, int VotesPerReward = 0)
{
    public bool Ready => LoggedIn && Active && (NextVoteAt is not DateTime at || at <= DateTime.Now);
}

internal static class IdleHub
{
    public const string Base = "https://idlehub.io";
    public const string Game = "pokeidle-io";

    private static readonly Regex PlayerPattern = new("^[A-Za-z0-9_-]{1,64}$");

    private const string StateScript = """
        (async () => {
          if (location.hostname !== 'pokeidle.io') return { erro: 'pagina' };
          let s = null;
          try { s = JSON.parse(localStorage.getItem('sessao') ?? 'null'); } catch {}
          if (!s?.token) return { erro: 'login' };
          const r = await fetch('/idlehub/me', {
            method: 'POST',
            headers: { 'content-type': 'application/json' },
            body: JSON.stringify({ token: s.token }),
          });
          return { status: r.status, nick: s.nick ?? null, dados: await r.json().catch(() => null) };
        })()
        """;

    public static async Task<VoteState?> GetStateAsync(CoreWebView2 core)
    {
        var raw = await core.CallDevToolsProtocolMethodAsync("Runtime.evaluate",
            JsonSerializer.Serialize(new { expression = StateScript, awaitPromise = true, returnByValue = true }));
        using var doc = JsonDocument.Parse(raw);
        return doc.RootElement.TryGetProperty("result", out var result) && result.TryGetProperty("value", out var value)
            ? ParseState(value)
            : null;
    }

    public static VoteState? ParseState(JsonElement value)
    {
        if (value.ValueKind != JsonValueKind.Object)
            return null;
        var error = Text(value, "erro");
        int status = value.TryGetProperty("status", out var s) && s.ValueKind == JsonValueKind.Number ? s.GetInt32() : 0;
        if (error == "login" || status == 401)
            return new VoteState(false, false, null, null, null);
        if (error is not null || status is < 200 or >= 300
            || !value.TryGetProperty("dados", out var data) || data.ValueKind != JsonValueKind.Object)
            return null;
        var nick = Text(data, "identificador") ?? Text(value, "nick");
        var url = Text(data, "url");
        double wait = Number(data, "esperaMs");
        return new VoteState(
            true,
            data.TryGetProperty("ativo", out var active) && active.ValueKind == JsonValueKind.True,
            wait > 0 ? DateTime.Now.AddMilliseconds(wait) : null,
            url is not null && IsIdleHubLink(url) ? url : VoteUrl(nick),
            nick,
            (int)Number(data, "votos"),
            (int)Number(data, "noPar"),
            (int)Number(data, "porPar"),
            (int)Number(data, "votosPorDiamante"));
    }

    public static string VoteUrl(string? player) =>
        $"{Base}/votar/{Game}" + (player is not null && PlayerPattern.IsMatch(player) ? $"?jogador={Uri.EscapeDataString(player)}" : "");

    public static bool IsVoteResponse(string method, string uri, int status) =>
        method == "POST" && status is >= 200 and < 300
        && Uri.TryCreate(uri, UriKind.Absolute, out var parsed) && IsIdleHubHost(parsed.Host)
        && !parsed.AbsolutePath.StartsWith("/api/auth/") && !parsed.AbsolutePath.StartsWith("/api/painel/");

    public static bool TryParseVoted(string body, out DateTime? next)
    {
        next = null;
        try
        {
            using var doc = JsonDocument.Parse(body);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("ok", out var ok) || ok.ValueKind != JsonValueKind.True)
                return false;
            double at = Number(root, "proximoEm");
            if (at > 0)
                next = DateTimeOffset.FromUnixTimeMilliseconds((long)at).LocalDateTime;
            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    public static bool IsIdleHubLink(string uri) =>
        Uri.TryCreate(uri, UriKind.Absolute, out var parsed) && parsed.Scheme == "https" && IsIdleHubHost(parsed.Host);

    public static string? ParseNick(string scriptResult)
    {
        try
        {
            var value = JsonSerializer.Deserialize<string?>(scriptResult);
            if (value is not null && value.StartsWith('"'))
                value = JsonSerializer.Deserialize<string?>(value);
            value = value?.Trim();
            return value is not null && PlayerPattern.IsMatch(value) ? value : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static bool IsIdleHubHost(string host) => host is "idlehub.io" or "www.idlehub.io";

    private static string? Text(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static double Number(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number ? value.GetDouble() : 0;
}
