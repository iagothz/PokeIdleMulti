using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using PokeIdleDeck.Painel.Dominio.Sessao;
using SessaoJogo = PokeIdleDeck.Painel.Dominio.Sessao.Sessao;

namespace PokeIdleDeck.Painel.Dominio;

public sealed record LeituraBackup(IReadOnlyList<SessaoJogo> Sessoes, int Invalidas, bool FormatoValido);

public sealed record ResultadoMescla(int Novas, int Atualizadas, int Mantidas);

public static partial class Backup
{
    public const string Formato = "pokeidle-helper-backup";
    public const int MaxBytesPorParte = 1_400_000;
    public const string PastaRaiz = "pokeidle-helper";
    private const int MaxCaracteresConta = 32;

    [GeneratedRegex("[^A-Za-z0-9_-]")]
    private static partial Regex ForaDaPasta();

    public static string? PastaDaConta(string? nick)
    {
        if (string.IsNullOrEmpty(nick))
            return null;
        var pasta = ForaDaPasta().Replace(nick, "_");
        return pasta.Length > MaxCaracteresConta ? pasta[..MaxCaracteresConta] : pasta;
    }

    public static string NomeDaParte(int indice) =>
        indice == 0 ? "pokeidle-helper-backup.json" : $"pokeidle-helper-backup-parte-{indice + 1}.json";

    public static IReadOnlyList<IReadOnlyList<SessaoJogo>> Particionar(IReadOnlyList<SessaoJogo> sessoes, int maxBytes)
    {
        var partes = new List<IReadOnlyList<SessaoJogo>>();
        var atual = new List<SessaoJogo>();
        long bytes = 0;
        foreach (var s in sessoes)
        {
            var tamanho = JsonSessao.Serializar(s).Length + 1;
            if (atual.Count > 0 && bytes + tamanho > maxBytes)
            {
                partes.Add(atual);
                atual = [];
                bytes = 0;
            }
            atual.Add(s);
            bytes += tamanho;
        }
        partes.Add(atual);
        return partes;
    }

    public static IReadOnlyList<string> Partes(IReadOnlyList<SessaoJogo> sessoes, string versao, long agora, int maxBytes = MaxBytesPorParte)
    {
        var grupos = Particionar(sessoes, maxBytes);
        return grupos.Select((grupo, i) => new JsonObject
        {
            ["formato"] = Formato,
            ["versao"] = versao,
            ["geradoEm"] = agora,
            ["sessoes"] = new JsonArray(grupo.Select(s => JsonNode.Parse(JsonSessao.Serializar(s))).ToArray()),
            ["parte"] = i + 1,
            ["partes"] = grupos.Count,
        }.ToJsonString()).ToList();
    }

    private static JsonArray? ListaDe(JsonNode? json) => json switch
    {
        JsonArray a => a,
        JsonObject o when o["sessoes"] is JsonArray a => a,
        _ => null,
    };

    private static bool NaoNegativo(JsonNode? v) =>
        v is JsonValue valor
        && (valor.GetValueKind() == System.Text.Json.JsonValueKind.Number ? valor.ToJsonString() : valor.TryGetValue<string>(out var t) ? t : null) is { } texto
        && double.TryParse(texto, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var d)
        && double.IsFinite(d) && d >= 0;

    private static bool Texto(JsonNode? v) => v is JsonValue valor && valor.TryGetValue<string>(out var t) && t.Length > 0;

    private static SessaoJogo? LerSessao(JsonNode? bruta)
    {
        if (bruta is not JsonObject o || !Texto(o["id"]) || !Texto(o["huntSlug"]))
            return null;
        if (!NaoNegativo(o["inicio"]) || !NaoNegativo(o["fim"]) || !NaoNegativo(o["msAtivo"]))
            return null;
        var s = JsonSessao.Desserializar(o.ToJsonString());
        if (s is null)
            return null;
        s.Aberta = false;
        return SessaoJogo.Normalizar(s);
    }

    public static LeituraBackup Ler(JsonNode? json)
    {
        if (ListaDe(json) is not { } lista)
            return new LeituraBackup([], 0, false);
        var sessoes = new List<SessaoJogo>();
        var invalidas = 0;
        foreach (var bruta in lista)
        {
            if (LerSessao(bruta) is { } s)
                sessoes.Add(s);
            else
                invalidas++;
        }
        return new LeituraBackup(sessoes, invalidas, true);
    }

    public static ResultadoMescla Mesclar(IDictionary<string, SessaoJogo> atuais, IEnumerable<SessaoJogo> importadas)
    {
        int novas = 0, atualizadas = 0, mantidas = 0;
        foreach (var s in importadas)
        {
            if (!atuais.TryGetValue(s.Id, out var atual))
            {
                atuais[s.Id] = s;
                novas++;
            }
            else if (s.MsAtivo > atual.MsAtivo)
            {
                atuais[s.Id] = s;
                atualizadas++;
            }
            else
            {
                mantidas++;
            }
        }
        return new ResultadoMescla(novas, atualizadas, mantidas);
    }
}
