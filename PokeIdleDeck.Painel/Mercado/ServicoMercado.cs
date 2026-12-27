using System.Text.Json.Nodes;
using PokeIdleDeck.Painel.Analise;
using PokeIdleDeck.Painel.Dominio;
using PokeIdleDeck.Painel.Persistencia;
using PokeIdleDeck.Painel.Protocolo;
using PokeIdleDeck.Painel.Registro;

namespace PokeIdleDeck.Painel.Mercado;

public sealed record TotaisMercado(int AnunciosAtivos, int Vendas);

public sealed record ModeloMercado(
    ProgressoVarredura Progresso,
    IReadOnlyList<Oportunidade> Oportunidades,
    IReadOnlyList<RegistroAnuncio> Sumidos,
    long? UltimaVarreduraEm,
    TotaisMercado Totais,
    string? Aviso,
    PreferenciasMercado Prefs)
{
    public StatusCompra? Compra { get; init; }
}

public sealed record DepsServicoMercado(
    RepositorioMercado Repo,
    VarreduraMercado Varredura,
    Func<string?> Nick,
    Func<long> Agora,
    Func<PreferenciasMercado> Prefs,
    ILogPainel Log);

public sealed class ServicoMercado(DepsServicoMercado d)
{
    private const long DiaMs = 86_400_000;
    public const long JanelaSumidosMs = DiaMs;
    public const int MaximoSumidos = 50;
    public const long JanelaSemVarreduraMs = DiaMs;
    public const long IntervaloRecalculoMs = 2_000;
    public const string AvisoSemNick =
        "Aguardando os dados do jogador para saber quais anúncios são seus; o Mercado começa em seguida.";
    public const string AvisoBanco =
        "Falha ao gravar o Mercado no banco local; os dados desta varredura podem estar incompletos.";
    public const string AvisoSemCriterios =
        "A tabela de preços não trouxe refino/IV de algumas vendas; esses preços ignoram o critério.";

    private IReadOnlyList<Oportunidade> _oportunidades = [];
    private IReadOnlyList<RegistroAnuncio> _sumidos = [];
    private long? _ultimaVarreduraEm;
    private long? _inicioVarredura;
    private long? _inicioUltimaVarredura;
    private TotaisMercado _totais = new(0, 0);
    private bool _falhaBanco;
    private FaseVarredura _faseAnterior = FaseVarredura.Parada;
    private HashSet<string> _vistosAvulsos = [];
    private bool _sujo;
    private long? _ultimoRecalculoEm;

    public event Action? Mudou;

    public ModeloMercado Modelo =>
        new(d.Varredura.Progresso, _oportunidades, _sumidos, _ultimaVarreduraEm, _totais, Aviso(), d.Prefs());

    public void Carregar()
    {
        Protegido("carregar", () =>
        {
            d.Repo.Podar(d.Agora());
            _inicioUltimaVarredura = d.Repo.InicioUltimaVarredura();
            Recalcular();
        });
        Notificar();
    }

    public bool Varrer()
    {
        if (d.Nick() is null)
        {
            Notificar();
            return false;
        }
        var iniciou = d.Varredura.Iniciar();
        if (iniciou)
        {
            _inicioVarredura = d.Agora();
            _vistosAvulsos = [];
        }
        _faseAnterior = d.Varredura.Progresso.Fase;
        Notificar();
        return iniciou;
    }

    public void Parar()
    {
        d.Varredura.Parar();
        Notificar();
    }

    public void AoResultadoComando(string t, bool enviado, MotivoRecusa? motivo)
    {
        if (enviado)
            return;
        d.Varredura.AoRecusa(t, motivo);
        Notificar();
    }

    public void AoMudarPreferencias()
    {
        Protegido("recalcular", Recalcular);
        Notificar();
    }

    public void Receber(JsonNode? dados)
    {
        var nick = d.Nick();
        var r = LeituraMercado.LerRespostaMercado(dados, d.Agora(), nick);
        if (r is null || (r is RespostaVitrine && nick is null))
            return;
        var origem = d.Varredura.AoResposta(r);
        var invalidos = r switch
        {
            RespostaVitrine v => v.Invalidos,
            RespostaHistoricoGlobal h => h.Invalidos,
            _ => 0,
        };
        if (invalidos > 0)
            d.Log.Warn("Linhas do Mercado fora do esperado", new Dictionary<string, object?> { ["invalidos"] = invalidos });
        if (r is RespostaVitrine vitrine && origem == OrigemResposta.Avulsa && _inicioVarredura is not null)
        {
            foreach (var a in vitrine.Anuncios)
                _vistosAvulsos.Add(a.Id);
        }
        Protegido("gravar", () =>
        {
            var novas = Gravar(r);
            if (origem == OrigemResposta.DaVarredura)
                d.Varredura.RegistrarVendasNovas(novas);
            if (d.Varredura.Progresso.Fase == FaseVarredura.Parada)
                _sujo = true;
        });
        Notificar();
    }

    public void Tique()
    {
        var resultado = d.Varredura.Tique();
        var fase = d.Varredura.Progresso.Fase;
        var terminou = fase == FaseVarredura.Parada && _faseAnterior != FaseVarredura.Parada;
        _faseAnterior = fase;
        if (resultado is not null || terminou)
        {
            Protegido("fechar varredura", () =>
            {
                if (resultado is not null)
                    Fechar(resultado);
                Recalcular();
            });
            if (terminou)
                _inicioVarredura = null;
            Notificar();
            return;
        }
        var agora = d.Agora();
        if (!_sujo || (_ultimoRecalculoEm is long ultimo && agora - ultimo < IntervaloRecalculoMs))
            return;
        _sujo = false;
        _ultimoRecalculoEm = agora;
        Protegido("recalcular", Recalcular);
        Notificar();
    }

    private int Gravar(RespostaMercado r)
    {
        if (r is RespostaVitrine v)
        {
            d.Repo.GravarAnuncios(v.Anuncios);
            return 0;
        }
        var h = (RespostaHistoricoGlobal)r;
        var novas = d.Repo.GravarVendas(h.Vendas);
        d.Log.Debug("Vendas do Mercado gravadas", new Dictionary<string, object?> { ["recebidas"] = h.Vendas.Count, ["novas"] = novas });
        return novas;
    }

    private void Fechar(ResultadoVarredura r)
    {
        var p = d.Prefs();
        var agora = d.Agora();
        var vistos = new HashSet<string>(r.Vistos);
        vistos.UnionWith(_vistosAvulsos);
        var sumidos = d.Repo.FecharVarredura(vistos, new FaixaVarredura(p.PrecoMin, p.PrecoMax), r.TetoLido, agora);
        _ultimaVarreduraEm = agora;
        var inicio = _inicioVarredura ?? agora;
        d.Repo.GravarInicioVarredura(inicio);
        _inicioUltimaVarredura = inicio;
        d.Log.Info("Varredura do Mercado fechada", new Dictionary<string, object?>
        {
            ["vistos"] = r.Vistos.Count,
            ["tetoLido"] = r.TetoLido,
            ["completa"] = r.Completa,
            ["sumidos"] = sumidos,
        });
    }

    private void Recalcular()
    {
        var p = d.Prefs();
        var agora = d.Agora();
        var ativos = d.Repo.AnunciosAtivos(new FiltroAtivos(_inicioUltimaVarredura ?? agora - JanelaSemVarreduraMs, agora));
        var vendas = d.Repo.VendasDesde(agora - p.DiasVendas * DiaMs);
        var sumidos = d.Repo.SumidosDesde(agora - JanelaSumidosMs);
        _oportunidades = OportunidadesMercado.Listar(ativos, vendas, p, agora);
        _sumidos = sumidos.OrderByDescending(a => a.SumiuEm ?? 0).Take(MaximoSumidos).ToList();
        _totais = new TotaisMercado(ativos.Count, vendas.Count);
    }

    private void Protegido(string etapa, Action corpo)
    {
        try
        {
            corpo();
            _falhaBanco = false;
        }
        catch (Exception e)
        {
            _falhaBanco = true;
            d.Log.Error("Falha no banco do Mercado", new Dictionary<string, object?> { ["etapa"] = etapa, ["erro"] = e.GetType().Name }, e);
        }
    }

    private string? Aviso()
    {
        if (_falhaBanco)
            return AvisoBanco;
        if (d.Nick() is null)
            return AvisoSemNick;
        var semCriterio = _oportunidades.Any(o => o.Preco.SemCriterios.Any(c => c is CriterioComparavel.Refino or CriterioComparavel.Iv));
        return semCriterio ? AvisoSemCriterios : null;
    }

    private void Notificar()
    {
        if (Mudou is null)
            return;
        foreach (var ouvinte in Mudou.GetInvocationList().Cast<Action>())
        {
            try
            {
                ouvinte();
            }
            catch (Exception e)
            {
                d.Log.Error("Falha ao atualizar a aba Mercado", new Dictionary<string, object?> { ["erro"] = e.GetType().Name }, e);
            }
        }
    }
}
