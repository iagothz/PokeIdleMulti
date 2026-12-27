using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Web.WebView2.Core;
using PokeIdleDeck.Painel.Conta;
using PokeIdleDeck.Painel.Importacao;
using PokeIdleDeck.Painel.Registro;

namespace PokeIdleMulti;

internal sealed class ImportadorExtensao(ILogPainel log, IReadOnlyCollection<string> origensDoJogo)
{
    private static readonly TimeSpan TempoLimite = TimeSpan.FromSeconds(30);
    private readonly HashSet<int> _emAndamento = new();

    public event Action<int>? ExtensaoDesligada;

    public async Task ImportarAsync(int conta, CoreWebView2? core, ServicoConta servico, bool forcar)
    {
        if (!_emAndamento.Add(conta))
            return;
        try
        {
            if (!forcar && !await servico.ImportacaoPendenteAsync())
                return;
            if (core is null)
            {
                servico.FalharImportacao("a página da conta não está aberta");
                return;
            }
            if (await servico.IniciarImportacaoAsync() is not { } nick)
                return;
            var existencia = await AvaliarAsync(core, ImportacaoExtensao.ScriptExiste);
            var existe = ImportacaoExtensao.LerExistencia(existencia, origensDoJogo);
            var deOutraConta = existe && !ImportacaoExtensao.PodeImportar(ImportacaoExtensao.LerDono(existencia), nick);
            if (deOutraConta)
                log.Info("Dados da extensão já importados por outra conta deste perfil; nada a importar", new Dictionary<string, object?> { ["conta"] = conta + 1 });
            else if (existe)
                foreach (var loja in ImportacaoExtensao.Lojas)
                    if (!await ImportarLojaAsync(core, servico, loja))
                        return;
            if (!await servico.ConcluirImportacaoAsync())
                return;
            if (existe && !deOutraConta)
                await AvaliarAsync(core, ImportacaoExtensao.ScriptMarcarDono(nick));
            log.Info("Dados da extensão importados", new Dictionary<string, object?> { ["conta"] = conta + 1 });
            await DesligarExtensaoAsync(conta, core.Profile);
        }
        catch (Exception erro) when (erro is InvalidOperationException or JsonException or COMException or TimeoutException or TaskCanceledException or Microsoft.Data.Sqlite.SqliteException)
        {
            log.Error("Falha ao importar os dados da extensão", new Dictionary<string, object?> { ["conta"] = conta + 1, ["tipo"] = erro.GetType().Name, ["motivo"] = erro is InvalidOperationException ? erro.Message : null });
            servico.FalharImportacao(erro is TimeoutException ? "a página não respondeu" : "a página recarregou ou recusou a leitura");
        }
        finally
        {
            _emAndamento.Remove(conta);
        }
    }

    private static async Task<bool> ImportarLojaAsync(CoreWebView2 core, ServicoConta servico, string loja)
    {
        JsonNode? depoisDe = null;
        var limite = ImportacaoExtensao.TamanhoPagina(loja);
        while (true)
        {
            var texto = (await AvaliarAsync(core, ImportacaoExtensao.ScriptPagina(loja, depoisDe, limite)))?.GetValue<string>()
                ?? throw new InvalidOperationException("página sem resposta");
            if (JsonNode.Parse(texto) is not JsonObject pagina || pagina["registros"] is not JsonArray registros)
                throw new InvalidOperationException("resposta fora do formato");
            var total = pagina["total"] is JsonValue t && t.GetValueKind() == JsonValueKind.Number ? (int?)t.GetValue<double>() : null;
            if (registros.Count > 0 || total is not null)
            {
                depoisDe = registros.Count > 0 ? registros[^1]?["chave"]?.DeepClone() : depoisDe;
                var resultado = await servico.ImportarLoteAsync(loja, registros, total);
                if (resultado == -2)
                    return false;
                if (resultado < 0)
                    throw new InvalidOperationException("a conta trocou durante a importação");
            }
            if (pagina["fim"]?.GetValueKind() == JsonValueKind.True || registros.Count == 0)
                return true;
        }
    }

    private static async Task<JsonNode?> AvaliarAsync(CoreWebView2 core, string script)
    {
        var chamada = core.CallDevToolsProtocolMethodAsync("Runtime.evaluate",
            JsonSerializer.Serialize(new { expression = script, awaitPromise = true, returnByValue = true }));
        if (await Task.WhenAny(chamada, Task.Delay(TempoLimite)) != chamada)
            throw new TimeoutException("Runtime.evaluate");
        var resposta = JsonNode.Parse(await chamada);
        if (resposta?["exceptionDetails"] is { } excecao)
            throw new InvalidOperationException("script falhou: " + (excecao["exception"]?["description"] ?? excecao["text"])?.ToString());
        return resposta?["result"]?["value"];
    }

    private async Task DesligarExtensaoAsync(int conta, CoreWebView2Profile perfil)
    {
        foreach (var extensao in await perfil.GetBrowserExtensionsAsync())
        {
            if (extensao.Name != ImportacaoExtensao.NomeExtensao || !extensao.IsEnabled)
                continue;
            await extensao.EnableAsync(false);
            log.Info("Extensão antiga desligada nesta conta; pode ser religada em Extensões", new Dictionary<string, object?> { ["conta"] = conta + 1 });
            ExtensaoDesligada?.Invoke(conta);
        }
    }
}
