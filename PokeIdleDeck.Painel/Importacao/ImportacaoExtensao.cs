using System.Text.Json.Nodes;

namespace PokeIdleDeck.Painel.Importacao;

public static class ImportacaoExtensao
{
    public const string NomeBanco = "pokeidle-helper";
    public const string NomeExtensao = "PokeIdle Helper";

    public static readonly IReadOnlyList<string> Lojas = ["sessoes", "logs", "meta", "anunciosMercado", "vendasMercado"];

    public const int MaxBytesPorPagina = 4_000_000;

    public const string ChaveDono = "pokeidle-deck.importadoPor";

    public static int TamanhoPagina(string loja) => loja == "sessoes" ? 20 : 500;

    public const string ScriptExiste = """
        (async () => {
          const existe = indexedDB.databases ? (await indexedDB.databases()).some(b => b.name === "pokeidle-helper") : false;
          let dono = null;
          try { dono = localStorage.getItem("pokeidle-deck.importadoPor"); } catch { dono = null; }
          return JSON.stringify({ origem: location.origin, existe, dono });
        })()
        """;

    public static bool LerExistencia(JsonNode? resposta, IReadOnlyCollection<string> origensDoJogo)
    {
        if (resposta is not JsonValue texto || texto.GetValueKind() != System.Text.Json.JsonValueKind.String)
            throw new InvalidOperationException("resposta fora do formato");
        JsonNode? lido;
        try
        {
            lido = JsonNode.Parse(texto.GetValue<string>());
        }
        catch (System.Text.Json.JsonException erro)
        {
            throw new InvalidOperationException("resposta fora do formato", erro);
        }
        if (lido is not JsonObject o || o["origem"] is not JsonValue origem || !origem.TryGetValue<string>(out var nome) || !origensDoJogo.Contains(nome))
            throw new InvalidOperationException("a página aberta não é a do jogo");
        return o["existe"]?.GetValueKind() switch
        {
            System.Text.Json.JsonValueKind.True => true,
            System.Text.Json.JsonValueKind.False => false,
            _ => throw new InvalidOperationException("resposta fora do formato"),
        };
    }

    public static string? LerDono(JsonNode? resposta)
    {
        if (resposta is not JsonValue texto || !texto.TryGetValue<string>(out var bruto))
            return null;
        try
        {
            return JsonNode.Parse(bruto) is JsonObject o && o["dono"] is JsonValue d && d.TryGetValue<string>(out var dono) && dono.Length > 0 ? dono : null;
        }
        catch (System.Text.Json.JsonException)
        {
            return null;
        }
    }

    public static bool PodeImportar(string? dono, string nick) =>
        dono is null || string.Equals(dono, nick, StringComparison.OrdinalIgnoreCase);

    public static string ScriptMarcarDono(string nick) =>
        $"(() => {{ localStorage.setItem({JsonValue.Create(ChaveDono).ToJsonString()}, {JsonValue.Create(nick).ToJsonString()}); return true; }})()";

    public static string ScriptPagina(string loja, JsonNode? depoisDe, int limite)
    {
        if (!Lojas.Contains(loja))
            throw new ArgumentException("loja desconhecida", nameof(loja));
        var lojaJs = JsonValue.Create(loja).ToJsonString();
        var faixa = depoisDe is null ? "null" : $"IDBKeyRange.lowerBound({depoisDe.ToJsonString()}, true)";
        return $$"""
            (async () => {
              const db = await new Promise((ok, falha) => {
                const r = indexedDB.open("pokeidle-helper");
                r.onupgradeneeded = () => r.transaction.abort();
                r.onsuccess = () => ok(r.result);
                r.onerror = () => falha(r.error || new Error("abertura"));
                r.onblocked = () => falha(new Error("bloqueado"));
              });
              try {
                const loja = {{lojaJs}};
                if (!db.objectStoreNames.contains(loja)) return JSON.stringify({ registros: [], fim: true, total: 0 });
                const st = db.transaction(loja, "readonly").objectStore(loja);
                const faixa = {{faixa}};
                const pedir = r => new Promise((ok, falha) => { r.onsuccess = () => ok(r.result); r.onerror = () => falha(r.error); });
                const [chaves, valores, total] = await Promise.all([pedir(st.getAllKeys(faixa, {{limite}})), pedir(st.getAll(faixa, {{limite}})), pedir(st.count())]);
                const registros = [];
                let bytes = 0;
                for (let i = 0; i < chaves.length; i++) {
                  const r = { chave: chaves[i], valor: valores[i] === undefined ? null : valores[i] };
                  bytes += JSON.stringify(r).length;
                  if (registros.length > 0 && bytes > {{MaxBytesPorPagina}}) break;
                  registros.push(r);
                }
                return JSON.stringify({ registros, fim: registros.length === chaves.length && chaves.length < {{limite}}, total });
              } finally {
                db.close();
              }
            })()
            """;
    }
}
