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

    private static readonly System.Text.Json.JsonSerializerOptions OpcoesBackup = new(JsonSessao.Opcoes)
    {
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public static IReadOnlyList<IReadOnlyList<SessaoJogo>> Particionar(IReadOnlyList<SessaoJogo> sessoes, int maxBytes) =>
        Agrupar(sessoes.Select(s => (Sessao: s, Texto: Texto(s))).ToList(), maxBytes)
            .Select(g => (IReadOnlyList<SessaoJogo>)g.Select(x => x.Sessao).ToList())
            .ToList();

    public static IReadOnlyList<string> Partes(IReadOnlyList<SessaoJogo> sessoes, string versao, long agora, int maxBytes = MaxBytesPorParte)
    {
        var grupos = Agrupar(sessoes.Select(s => (Sessao: s, Texto: Texto(s))).ToList(), maxBytes);
        var versaoJson = System.Text.Json.JsonSerializer.Serialize(versao, OpcoesBackup);
        var formatoJson = System.Text.Json.JsonSerializer.Serialize(Formato, OpcoesBackup);
        var geradoEm = agora.ToString(System.Globalization.CultureInfo.InvariantCulture);
        return grupos.Select((grupo, i) =>
            $"{{\"formato\":{formatoJson},\"versao\":{versaoJson},\"geradoEm\":{geradoEm},\"sessoes\":[{string.Join(",", grupo.Select(x => x.Texto))}],\"parte\":{i + 1},\"partes\":{grupos.Count}}}")
            .ToList();
    }

    private static string Texto(SessaoJogo s) => System.Text.Json.JsonSerializer.Serialize(s, OpcoesBackup);

    private static List<List<(SessaoJogo Sessao, string Texto)>> Agrupar(IReadOnlyList<(SessaoJogo Sessao, string Texto)> itens, int maxBytes)
    {
        var partes = new List<List<(SessaoJogo, string)>>();
        var atual = new List<(SessaoJogo, string)>();
        long bytes = 0;
        foreach (var item in itens)
        {
            var tamanho = item.Texto.Length + 1;
            if (atual.Count > 0 && bytes + tamanho > maxBytes)
            {
                partes.Add(atual);
                atual = [];
                bytes = 0;
            }
            atual.Add(item);
            bytes += tamanho;
        }
        partes.Add(atual);
        return partes;
    }

    private static JsonArray? ListaDe(JsonNode? json) => json switch
    {
        JsonArray a => a,
        JsonObject o when o["sessoes"] is JsonArray a => a,
        _ => null,
    };

    private static readonly string[] Obrigatorios = ["inicio", "fim", "msAtivo"];
    private static readonly string[] Contadores = ["xpTreinador", "xpPokemon", "gold", "abates", "capturas", "shiniesVistos", "shinies"];
    private static readonly string[] Mapas = ["bolas", "pocoes", "revives", "spawns"];

    private static double? NaoNegativo(JsonObject o, string chave)
    {
        var d = Json.CoagirCampo(o, chave);
        return double.IsFinite(d) && d >= 0 ? d : null;
    }

    private static bool Texto(JsonNode? v) => Json.Texto(v) is { Length: > 0 };

    private static bool MapaDeNumeros(JsonNode? v) =>
        v is JsonObject o && o.All(p => Json.Tipo(p.Value) == System.Text.Json.JsonValueKind.Number);

    private static bool MapaDeDrops(JsonNode? v) =>
        v is JsonObject o && o.All(p => p.Value is JsonObject d
            && Json.Tipo(d["qtd"]) == System.Text.Json.JsonValueKind.Number
            && (!d.ContainsKey("nome") || Json.Tipo(d["nome"]) == System.Text.Json.JsonValueKind.String));

    private static SessaoJogo? LerSessao(JsonNode? bruta)
    {
        if (bruta is not JsonObject original || !Texto(original["id"]) || !Texto(original["huntSlug"]))
            return null;
        var o = original.DeepClone().AsObject();
        foreach (var chave in Obrigatorios)
        {
            if (NaoNegativo(o, chave) is not double d)
                return null;
            o[chave] = d;
        }
        foreach (var chave in Contadores)
            o[chave] = NaoNegativo(o, chave) ?? 0;
        foreach (var chave in Mapas)
        {
            if (!MapaDeNumeros(o[chave]))
                o[chave] = new JsonObject();
        }
        if (Json.Tipo(o["huntNome"]) != System.Text.Json.JsonValueKind.String)
            o["huntNome"] = "";
        if (!MapaDeDrops(o["drops"]))
            o["drops"] = new JsonObject();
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
