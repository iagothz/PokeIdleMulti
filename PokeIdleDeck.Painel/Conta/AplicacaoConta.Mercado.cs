using System.Text.Json;
using System.Text.Json.Nodes;
using PokeIdleDeck.Painel.Automacao;
using PokeIdleDeck.Painel.Dominio;
using PokeIdleDeck.Painel.Mercado;
using PokeIdleDeck.Painel.Persistencia;
using PokeIdleDeck.Painel.Protocolo;
using PokeIdleDeck.Painel.Registro;

namespace PokeIdleDeck.Painel.Conta;

public sealed partial class AplicacaoConta
{
    private const long SilencioPausaMercadoMs = 30_000;
    private PreferenciasMercado _preferenciasMercado = PreferenciasMercado.Padrao;
    private ServicoMercado? _mercado;

    public event Action? MercadoMudou;

    public ModeloMercado? Mercado => _mercado?.Modelo;

    public bool VarrerMercado() => _mercado?.Varrer() ?? false;

    public void PararMercado() => _mercado?.Parar();

    public void TiqueMercado() => _mercado?.Tique();

    public void AoResultadoComandoMercado(string t, bool enviado, MotivoRecusa? motivo) =>
        _mercado?.AoResultadoComando(t, enviado, motivo);

    public void SalvarPreferenciasMercado(PreferenciasMercado p)
    {
        p = PreferenciasMercado.Ler(JsonSerializer.SerializeToNode(p, JsonMercado.Opcoes));
        _preferenciasMercado = p;
        _logBase.ComModulo("mercado").Info("Preferências do Mercado alteradas", Ctx.De(("margemMinimaPct", p.MargemMinimaPct), ("diasAnuncio", p.DiasAnuncio), ("paginasMax", p.PaginasMax)));
        if (_repositorio is not null)
        {
            try
            {
                _repositorio.Banco.GravarMeta(PreferenciasMercado.Chave, JsonSerializer.Serialize(p, JsonMercado.Opcoes));
            }
            catch (Exception erro)
            {
                _log.Error("Falha ao gravar as preferências do Mercado", null, erro);
            }
        }
        _mercado?.AoMudarPreferencias();
    }

    public bool AlterarPreferenciasMercado(Func<PreferenciasMercado, PreferenciasMercado> mudar, string? nickEsperado)
    {
        if (!string.Equals(nickEsperado, _estado.Jogador()?.Nick, StringComparison.OrdinalIgnoreCase))
        {
            _logBase.ComModulo("mercado").Warn("Alteração das preferências do Mercado descartada: a tela mostrava outra conta");
            return false;
        }
        SalvarPreferenciasMercado(mudar(_preferenciasMercado));
        return true;
    }

    private void ReceberMercado(JsonNode? dados)
    {
        if (_mercado is null || Json.Texto(dados?["t"]) != "market")
            return;
        _mercado.Receber(dados);
        _mercado.Tique();
    }

    private void ReiniciarMercado()
    {
        if (_mercado is not null)
        {
            _mercado.Parar();
            _mercado.Mudou -= AvisarMercado;
        }
        _mercado = null;
        _preferenciasMercado = PreferenciasMercado.Padrao;
        if (_repositorio is null)
            return;
        var banco = _repositorio.Banco;
        _preferenciasMercado = LerPreferenciasMercado(banco);
        var log = _logBase.ComModulo("mercado");
        var varredura = new VarreduraMercado(new DepsVarredura(
            c => Automacao.Emissor.Enviar(c, "mercado"),
            _agora,
            () => _preferenciasMercado,
            () => _ultimaMensagemEm is not long ultima || _agora() - ultima > SilencioPausaMercadoMs || (_estado.Jogador()?.NaTorre ?? false),
            log));
        _mercado = new ServicoMercado(new DepsServicoMercado(
            new RepositorioMercado(banco, log),
            varredura,
            () => _estado.Jogador()?.Nick,
            _agora,
            () => _preferenciasMercado,
            log));
        _mercado.Mudou += AvisarMercado;
        _mercado.Carregar();
    }

    private void AvisarMercado() => MercadoMudou?.Invoke();

    private PreferenciasMercado LerPreferenciasMercado(BancoConta banco)
    {
        try
        {
            return banco.LerMeta(PreferenciasMercado.Chave) is { } texto
                ? PreferenciasMercado.Ler(JsonNode.Parse(texto))
                : PreferenciasMercado.Padrao;
        }
        catch (Exception erro) when (erro is JsonException or InvalidOperationException or Microsoft.Data.Sqlite.SqliteException)
        {
            _log.Error("Falha ao ler as preferências do Mercado; usando o padrão", null, erro);
            return PreferenciasMercado.Padrao;
        }
    }
}
