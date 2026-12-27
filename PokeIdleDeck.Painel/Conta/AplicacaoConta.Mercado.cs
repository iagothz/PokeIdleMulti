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
    private CompraMercado? _compra;

    public event Action? MercadoMudou;

    private bool _falhaPrefsMercado;

    public ModeloMercado? Mercado => _mercado?.Modelo is { } m
        ? m with { Aviso = _falhaPrefsMercado ? AvisoPrefsMercado : m.Aviso, Compra = _compra?.Status }
        : null;

    public bool ComprarAnuncio(string id, double preco, string? nickEsperado)
    {
        if (!DaContaExibida(nickEsperado, "Comprar") || _compra is null)
            return false;
        var erro = _estado.Jogador()?.NaTorre == true ? "Na Torre não dá para comprar." : !_conectado() ? "Sem conexão com o jogo." : _compra.Pedir(id, preco);
        if (erro is not null)
            _compra.Recusar(erro);
        return erro is null;
    }

    public const string AvisoPrefsMercado = "Não consegui gravar as preferências do Mercado; elas valem até fechar o Deck. O detalhe ficou no log.";

    public bool VarrerMercado(string? nickEsperado) => DaContaExibida(nickEsperado, "Varrer") && (_mercado?.Varrer() ?? false);

    public bool PararMercado(string? nickEsperado)
    {
        if (!DaContaExibida(nickEsperado, "Parar") || _mercado is null)
            return false;
        _mercado.Parar();
        return true;
    }

    private bool DaContaExibida(string? nickEsperado, string acao)
    {
        if (string.Equals(nickEsperado, _estado.Jogador()?.Nick, StringComparison.OrdinalIgnoreCase))
            return true;
        _logBase.ComModulo("mercado").Warn("Pedido do Mercado descartado: a tela mostrava outra conta", Ctx.De(("acao", acao)));
        return false;
    }

    public void TiqueMercado()
    {
        _mercado?.Tique();
        _compra?.Tique();
    }

    public void AoResultadoComandoMercado(string t, bool enviado, MotivoRecusa? motivo)
    {
        _mercado?.AoResultadoComando(t, enviado, motivo);
        _compra?.AoResultadoComando(t, enviado, motivo);
    }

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
                _falhaPrefsMercado = false;
            }
            catch (Exception erro)
            {
                _falhaPrefsMercado = true;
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
        _compra?.Receber(dados);
    }

    private void ReiniciarMercado()
    {
        if (_mercado is not null)
        {
            _mercado.Parar();
            _mercado.Mudou -= AvisarMercado;
        }
        _mercado = null;
        _compra = null;
        _falhaPrefsMercado = false;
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
        _compra = new CompraMercado(new DepsCompra(
            (c, origem) => Automacao.Emissor.Enviar(c, origem) ? Automacao.Emissor.UltimaSituacao : null,
            AgoraDoJogo,
            () => _preferenciasMercado,
            () => _estado.Jogador(),
            () => _mercado?.Modelo.Oportunidades ?? [],
            () => Automacao.PodeComprarSozinho(),
            new LivroCompras(() => banco.LerMeta(LivroCompras.ChaveMeta), t => banco.GravarMeta(LivroCompras.ChaveMeta, t), log),
            log,
            () => _preferenciasAutomacao.Modo));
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
