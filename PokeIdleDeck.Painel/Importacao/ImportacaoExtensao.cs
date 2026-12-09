using System.Text.Json.Nodes;

namespace PokeIdleDeck.Painel.Importacao;

public static class ImportacaoExtensao
{
    public const string NomeBanco = "pokeidle-helper";
    public const string NomeExtensao = "PokeIdle Helper";

    public static readonly IReadOnlyList<string> Lojas = ["sessoes", "logs", "meta", "anunciosMercado", "vendasMercado"];

    public static int TamanhoPagina(string loja) => loja == "sessoes" ? 50 : 500;

    public const string ScriptExiste = """
        (async () => {
          if (!indexedDB.databases) return false;
          const bancos = await indexedDB.databases();
          return bancos.some(b => b.name === "pokeidle-helper");
        })()
        """;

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
                if (!db.objectStoreNames.contains(loja)) return JSON.stringify({ registros: [], fim: true });
                const st = db.transaction(loja, "readonly").objectStore(loja);
                const faixa = {{faixa}};
                const pedir = r => new Promise((ok, falha) => { r.onsuccess = () => ok(r.result); r.onerror = () => falha(r.error); });
                const [chaves, valores] = await Promise.all([pedir(st.getAllKeys(faixa, {{limite}})), pedir(st.getAll(faixa, {{limite}}))]);
                return JSON.stringify({ registros: chaves.map((c, i) => ({ chave: c, valor: valores[i] === undefined ? null : valores[i] })), fim: chaves.length < {{limite}} });
              } finally {
                db.close();
              }
            })()
            """;
    }
}
