using System.Text.Json;
using System.Text.Json.Nodes;
using PokeIdleDeck.Painel.Persistencia;
using PokeIdleDeck.Painel.Registro;
using ArquivoBackup = PokeIdleDeck.Painel.Dominio.Backup;

namespace PokeIdleDeck.Painel.Conta;

public sealed record ResultadoBackup(bool Ok, IReadOnlyList<string> Arquivos, string? Erro);

public sealed record ResumoImportacaoBackup(bool FormatoValido, int Novas, int Atualizadas, int Mantidas, int Invalidas);

public sealed record EstadoBackup(bool Automatico, string? Mensagem);

public sealed partial class AplicacaoConta
{
    public const string ChaveBackupAutomatico = "painel.backupAutomatico";
    private bool _backupAutomatico = true;
    private string? _mensagemBackup;

    public event Action? SessaoEncerrada;

    public EstadoBackup Backup => new(_backupAutomatico, _mensagemBackup);

    public bool BackupAutomaticoPronto => _backupAutomatico && Importacao.Feita;

    public void DefinirBackupAutomatico(bool ligado)
    {
        _backupAutomatico = ligado;
        _log.Info("Backup automático alterado", new Dictionary<string, object?> { ["ligado"] = ligado });
        if (_repositorio is null)
            return;
        try
        {
            _repositorio.Banco.GravarMeta(ChaveBackupAutomatico, ligado ? "true" : "false");
        }
        catch (Exception erro)
        {
            _log.Error("Falha ao gravar a preferência do backup automático", null, erro);
        }
    }

    public ResultadoBackup FazerBackup(GravadorBackup gravador, string versao)
    {
        if (_repositorio is null || ArquivoBackup.PastaDaConta(_repositorio.Banco.Nick) is not { } conta)
            return new ResultadoBackup(false, [], "conta ainda sem nick");
        try
        {
            var sessoes = _sessoes.Values.OrderBy(s => s.Inicio).ThenBy(s => s.Id, StringComparer.Ordinal).ToList();
            var arquivos = gravador.Gravar(conta, ArquivoBackup.Partes(sessoes, versao, _agora()));
            _mensagemBackup = $"Backup gravado em {gravador.Rotulo}\\{string.Join(", ", arquivos)}";
            _log.Info("Backup gravado", new Dictionary<string, object?> { ["partes"] = arquivos.Count, ["sessoes"] = sessoes.Count });
            return new ResultadoBackup(true, arquivos, null);
        }
        catch (Exception erro) when (erro is IOException or UnauthorizedAccessException or NotSupportedException or System.Security.SecurityException)
        {
            _mensagemBackup = $"Não foi possível gravar o backup: {erro.Message}";
            _log.Error("Falha ao gravar o backup", new Dictionary<string, object?> { ["tipo"] = erro.GetType().Name, ["hresult"] = erro.HResult });
            return new ResultadoBackup(false, [], erro.Message);
        }
    }

    public ResumoImportacaoBackup ImportarBackup(IReadOnlyList<string> textos)
    {
        var total = new ResumoImportacaoBackup(false, 0, 0, 0, 0);
        foreach (var texto in textos)
        {
            JsonNode? json;
            try
            {
                json = JsonNode.Parse(texto);
            }
            catch (JsonException)
            {
                total = total with { Invalidas = total.Invalidas + 1 };
                continue;
            }
            var leitura = ArquivoBackup.Ler(json);
            if (!leitura.FormatoValido)
            {
                total = total with { Invalidas = total.Invalidas + 1 };
                continue;
            }
            var antes = new Dictionary<string, Dominio.Sessao.Sessao>(_sessoes);
            var r = ArquivoBackup.Mesclar(_sessoes, leitura.Sessoes);
            foreach (var s in _sessoes.Values.Where(s => !antes.TryGetValue(s.Id, out var a) || !ReferenceEquals(a, s)))
                PersistirSessao(s);
            total = new ResumoImportacaoBackup(true, total.Novas + r.Novas, total.Atualizadas + r.Atualizadas, total.Mantidas + r.Mantidas, total.Invalidas + leitura.Invalidas);
        }
        Invalidar();
        _mensagemBackup = TextoImportacao(total);
        _log.Info("Backup importado", new Dictionary<string, object?>
        {
            ["novas"] = total.Novas,
            ["atualizadas"] = total.Atualizadas,
            ["mantidas"] = total.Mantidas,
            ["invalidas"] = total.Invalidas,
        });
        return total;
    }

    public void LimparHistorico()
    {
        if (_repositorio is not null)
        {
            try
            {
                _repositorio.Limpar();
            }
            catch (Exception erro)
            {
                _log.Error("Falha ao apagar o histórico", null, erro);
                return;
            }
        }
        _sessoes.Clear();
        Invalidar();
        _log.Info("Histórico apagado pelo usuário");
    }

    private void PersistirSessao(Dominio.Sessao.Sessao s)
    {
        if (_repositorio is null)
            return;
        try
        {
            _repositorio.Salvar(s);
        }
        catch (Exception erro)
        {
            _log.Error("Falha ao gravar sessão importada", new Dictionary<string, object?> { ["id"] = s.Id }, erro);
        }
    }

    private static string TextoImportacao(ResumoImportacaoBackup r)
    {
        if (!r.FormatoValido)
            return "Arquivo não reconhecido como backup do helper.";
        var partes = new List<string>
        {
            $"{Apresentacao.Formatar.Numero(r.Novas)} novas",
            $"{Apresentacao.Formatar.Numero(r.Atualizadas)} {(r.Atualizadas == 1 ? "atualizada" : "atualizadas")}",
            $"{Apresentacao.Formatar.Numero(r.Mantidas)} já existiam",
        };
        if (r.Invalidas > 0)
            partes.Add($"{Apresentacao.Formatar.Numero(r.Invalidas)} inválidas ignoradas");
        return $"Importado: {string.Join(" · ", partes)}.";
    }

    private void CarregarPreferenciaBackup()
    {
        _backupAutomatico = true;
        if (_repositorio is null)
            return;
        try
        {
            _backupAutomatico = _repositorio.Banco.LerMeta(ChaveBackupAutomatico) != "false";
        }
        catch (Exception erro) when (erro is InvalidOperationException or Microsoft.Data.Sqlite.SqliteException)
        {
            _log.Error("Falha ao ler a preferência do backup automático", null, erro);
        }
    }

    private void AvisarSessaoEncerrada() => SessaoEncerrada?.Invoke();
}
