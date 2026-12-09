using System.Text.Json;
using System.Text.Json.Nodes;
using PokeIdleDeck.Painel.Dominio;
using PokeIdleDeck.Painel.Dominio.Sessao;
using PokeIdleDeck.Painel.Importacao;
using PokeIdleDeck.Painel.Persistencia;
using PokeIdleDeck.Painel.Registro;
using ArquivoBackup = PokeIdleDeck.Painel.Dominio.Backup;

namespace PokeIdleDeck.Painel.Conta;

public sealed record EstadoImportacaoExtensao(bool Feita, long? Em, IReadOnlyDictionary<string, int>? Contagens, int Invalidos, string? Mensagem);

public sealed partial class AplicacaoConta
{
    public const string ChaveImportacao = "painel.importacaoExtensao";
    private readonly Dictionary<string, HashSet<string>> _chavesImportadas = new();
    private int _invalidosImportacao;
    private string? _mensagemImportacao;
    private string? _nickImportacao;
    private EstadoImportacaoExtensao? _importacaoGravada;

    public EstadoImportacaoExtensao Importacao
    {
        get
        {
            var gravada = _importacaoGravada;
            if (gravada is null)
                return new EstadoImportacaoExtensao(false, null, null, 0, _mensagemImportacao);
            return gravada with { Mensagem = _mensagemImportacao ?? gravada.Mensagem };
        }
    }

    public void IniciarImportacao()
    {
        _chavesImportadas.Clear();
        foreach (var loja in ImportacaoExtensao.Lojas)
            _chavesImportadas[loja] = new HashSet<string>(StringComparer.Ordinal);
        _invalidosImportacao = 0;
        _nickImportacao = _repositorio?.Banco.Nick;
        _mensagemImportacao = "Importando os dados da extensão…";
        _log.Info("Importação da extensão iniciada");
    }

    public int ImportarLote(string loja, JsonArray registros)
    {
        if (_repositorio is null || _repositorio.Banco.Nick != _nickImportacao || !_chavesImportadas.TryGetValue(loja, out var chaves))
            return -1;
        var banco = _repositorio.Banco;
        var validos = 0;
        banco.EmTransacao(() =>
        {
            foreach (var r in registros)
            {
                if (ChaveDe(r?["chave"]) is not { } chave || !ImportarRegistro(banco, loja, chave, r!["valor"]))
                {
                    _invalidosImportacao++;
                    continue;
                }
                chaves.Add(chave);
                validos++;
            }
            return validos;
        });
        Invalidar();
        return validos;
    }

    public bool ConcluirImportacao()
    {
        if (_repositorio is null || _repositorio.Banco.Nick != _nickImportacao)
            return false;
        var banco = _repositorio.Banco;
        var faltando = _chavesImportadas.Sum(par => par.Value.Count(c => !Existe(banco, par.Key, c)));
        if (faltando > 0)
        {
            _mensagemImportacao = $"A importação não conferiu: {Apresentacao.Formatar.Numero(faltando)} registros não chegaram ao banco. Ela será tentada de novo.";
            _log.Error("Importação da extensão não conferiu", new Dictionary<string, object?> { ["faltando"] = faltando });
            return false;
        }
        var contagens = ImportacaoExtensao.Lojas.ToDictionary(l => l, l => _chavesImportadas.GetValueOrDefault(l)?.Count ?? 0);
        var registro = new JsonObject
        {
            ["em"] = _agora(),
            ["contagens"] = new JsonObject(contagens.Select(c => KeyValuePair.Create(c.Key, (JsonNode?)c.Value))),
            ["invalidos"] = _invalidosImportacao,
        };
        try
        {
            banco.GravarMeta(ChaveImportacao, registro.ToJsonString());
        }
        catch (Exception erro)
        {
            _log.Error("Falha ao marcar a importação da extensão", null, erro);
            return false;
        }
        _mensagemImportacao = null;
        _importacaoGravada = LerImportacaoGravada();
        _mercado?.Carregar();
        Invalidar();
        _log.Info("Importação da extensão concluída", contagens.ToDictionary(c => c.Key, c => (object?)c.Value));
        return true;
    }

    public void FalharImportacao(string motivo)
    {
        _mensagemImportacao = $"Não foi possível importar os dados da extensão: {motivo}. Ela será tentada de novo ao recarregar a conta.";
        _log.Warn("Importação da extensão falhou", new Dictionary<string, object?> { ["motivo"] = motivo });
    }

    private static string? ChaveDe(JsonNode? chave) => chave switch
    {
        JsonValue v when v.TryGetValue<string>(out var s) && s.Length > 0 => s,
        JsonValue v when Numero(v) is long n => n.ToString(System.Globalization.CultureInfo.InvariantCulture),
        _ => null,
    };

    private bool ImportarRegistro(BancoConta banco, string loja, string chave, JsonNode? valor)
    {
        switch (loja)
        {
            case "sessoes":
                var leitura = ArquivoBackup.Ler(new JsonArray(valor?.DeepClone()));
                if (leitura.Sessoes is not [var s] || s.Id != chave)
                    return false;
                ArquivoBackup.Mesclar(_sessoes, [s]);
                _repositorio!.Salvar(_sessoes[s.Id]);
                return true;
            case "logs":
                if (valor is not JsonObject log || !long.TryParse(chave, out var id))
                    return false;
                banco.Executar("INSERT INTO logs (id, segmento, json) VALUES ($id, $seg, $json) ON CONFLICT(id) DO NOTHING;",
                    ("$id", id), ("$seg", Numero(log["segmento"]) ?? 0), ("$json", log.ToJsonString()));
                return true;
            case "meta":
                banco.Executar("INSERT INTO meta (chave, valor) VALUES ($chave, $valor) ON CONFLICT(chave) DO NOTHING;",
                    ("$chave", chave), ("$valor", valor?.ToJsonString() ?? "null"));
                return true;
            case "anunciosMercado":
                if (Ler<RegistroAnuncio>(valor) is not { } a || a.Id != chave)
                    return false;
                banco.Executar("INSERT INTO anunciosMercado (id, ultimaVez, sumiuEm, json) VALUES ($id, $u, $s, $json) ON CONFLICT(id) DO NOTHING;",
                    ("$id", a.Id), ("$u", a.UltimaVez), ("$s", a.SumiuEm), ("$json", JsonSerializer.Serialize(a, JsonMercado.Opcoes)));
                return true;
            case "vendasMercado":
                if (Ler<VendaMercado>(valor) is not { } v || v.Chave != chave)
                    return false;
                banco.Executar("INSERT INTO vendasMercado (chave, em, especieId, json) VALUES ($chave, $em, $esp, $json) ON CONFLICT(chave) DO NOTHING;",
                    ("$chave", v.Chave), ("$em", v.Em), ("$esp", v.EspecieId), ("$json", JsonSerializer.Serialize(v, JsonMercado.Opcoes)));
                return true;
            default:
                return false;
        }
    }

    private static long? Numero(JsonNode? v) =>
        v is JsonValue n && n.GetValueKind() == JsonValueKind.Number
        && double.TryParse(n.ToJsonString(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var d) && double.IsFinite(d)
            ? (long)d
            : null;

    private static T? Ler<T>(JsonNode? valor) where T : class
    {
        if (valor is not JsonObject)
            return null;
        try
        {
            return valor.Deserialize<T>(JsonMercado.Opcoes);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static bool Existe(BancoConta banco, string loja, string chave)
    {
        var sql = loja switch
        {
            "sessoes" => "SELECT 1 FROM sessoes WHERE id = $c;",
            "logs" => "SELECT 1 FROM logs WHERE id = $c;",
            "meta" => "SELECT 1 FROM meta WHERE chave = $c;",
            "anunciosMercado" => "SELECT 1 FROM anunciosMercado WHERE id = $c;",
            _ => "SELECT 1 FROM vendasMercado WHERE chave = $c;",
        };
        object valor = loja == "logs" && long.TryParse(chave, out var id) ? id : chave;
        return banco.Ler(sql, _ => true, ("$c", valor)).Count > 0;
    }

    private void CarregarImportacao()
    {
        _importacaoGravada = LerImportacaoGravada();
        _mensagemImportacao = null;
        _nickImportacao = null;
        _chavesImportadas.Clear();
    }

    private EstadoImportacaoExtensao? LerImportacaoGravada()
    {
        if (_repositorio is null)
            return null;
        try
        {
            if (_repositorio.Banco.LerMeta(ChaveImportacao) is not { } texto || JsonNode.Parse(texto) is not JsonObject o)
                return null;
            var contagens = (o["contagens"] as JsonObject)?.ToDictionary(c => c.Key, c => (int)(Numero(c.Value) ?? 0)) ?? new Dictionary<string, int>();
            var invalidos = (int)(Numero(o["invalidos"]) ?? 0);
            var mensagem = invalidos > 0 ? $"{Apresentacao.Formatar.Numero(invalidos)} registros ilegíveis ignorados." : null;
            return new EstadoImportacaoExtensao(true, Numero(o["em"]), contagens, invalidos, mensagem);
        }
        catch (Exception erro) when (erro is JsonException or InvalidOperationException or Microsoft.Data.Sqlite.SqliteException)
        {
            _log.Error("Falha ao ler o estado da importação da extensão", null, erro);
            return null;
        }
    }
}
