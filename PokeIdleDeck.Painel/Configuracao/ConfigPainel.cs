using System.Text.Json;
using System.Text.Json.Nodes;
using PokeIdleDeck.Painel.Registro;

namespace PokeIdleDeck.Painel.Configuracao;

public sealed record ConfigJogo(Uri Origem, IReadOnlyList<string> AssetsEspecies, string AssetItens, string AssetOverrides, string AssetGolpes,
    string AssetElosEvolutivos, string AssetRamosEvolutivos, string AssetPedrasHoenn);

public sealed record ConfigLogs(long MaxBytesPorSegmento, int MaxSegmentos, int FlushMs);

public sealed record ConfigPainel(NivelLog NivelLog, long SessaoMinimaMs, long PausaMaximaMs, long AmostraMinimaMs, ConfigLogs Logs, ConfigJogo Jogo)
{
    public static ConfigPainel Padrao { get; } = new(
        NivelLog.Info,
        180_000,
        60_000,
        900_000,
        new ConfigLogs(5_242_880, 3, 2000),
        new ConfigJogo(
            new Uri("https://pokeidle.io"),
            new[] { "/assets/creatures.json", "/assets/creatures-novos.json", "/assets/creatures-outland-novos.json", "/assets/creatures-formas.json" },
            "/assets/items.json",
            "/assets/creatures-audit-overrides.json",
            "/shared/golpes-planilhas.mjs",
            "/shared/evolucoes-cruzadas.mjs",
            "/shared/evolucoes-ramificadas.mjs",
            "/shared/economia-hoenn.mjs"));

    public static (ConfigPainel Config, IReadOnlyList<string> Avisos) Carregar(string? caminhoJson)
    {
        if (caminhoJson is null || !File.Exists(caminhoJson))
            return (Padrao, Array.Empty<string>());
        try
        {
            return Mesclar(JsonNode.Parse(File.ReadAllText(caminhoJson)));
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException)
        {
            return (Padrao, new[] { $"Configuração \"{Path.GetFileName(caminhoJson)}\" ilegível: {e.Message}; usando o padrão." });
        }
    }

    public static (ConfigPainel Config, IReadOnlyList<string> Avisos) Mesclar(JsonNode? overrides)
    {
        if (overrides is null)
            return (Padrao, Array.Empty<string>());
        if (overrides is not JsonObject o)
            return (Padrao, new[] { "Configuração salva inválida; usando o padrão." });
        var avisos = new List<string>();
        var nivel = Padrao.NivelLog;
        if (o.ContainsKey("logLevel"))
        {
            NivelLog? lido = (o["logLevel"] as JsonValue)?.GetValueKind() == JsonValueKind.String
                ? o["logLevel"]!.GetValue<string>() switch
                {
                    "DEBUG" => NivelLog.Debug,
                    "INFO" => NivelLog.Info,
                    "WARN" => NivelLog.Warn,
                    "ERROR" => NivelLog.Error,
                    _ => null,
                }
                : null;
            if (lido is null)
                avisos.Add("Configuração \"logLevel\" inválida: esperado DEBUG, INFO, WARN ou ERROR");
            else
                nivel = lido.Value;
        }
        long Inteiro(string chave, long padrao, long min, long max)
        {
            if (!o.ContainsKey(chave))
                return padrao;
            if (o[chave] is JsonValue v && v.GetValueKind() == JsonValueKind.Number &&
                double.TryParse(v.ToJsonString(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var d) &&
                Math.Floor(d) == d && d >= min && d <= max)
                return (long)d;
            avisos.Add($"Configuração \"{chave}\" inválida: esperado inteiro entre {min} e {max}");
            return padrao;
        }
        var sessao = Inteiro("sessaoMinimaMs", Padrao.SessaoMinimaMs, 0, 3_600_000);
        var pausa = Inteiro("pausaMaximaMs", Padrao.PausaMaximaMs, 5_000, 600_000);
        var amostra = Inteiro("amostraMinimaMs", Padrao.AmostraMinimaMs, 0, 36_000_000);
        if (avisos.Count > 0)
            return (Padrao, avisos);
        return (Padrao with { NivelLog = nivel, SessaoMinimaMs = sessao, PausaMaximaMs = pausa, AmostraMinimaMs = amostra }, avisos);
    }
}
