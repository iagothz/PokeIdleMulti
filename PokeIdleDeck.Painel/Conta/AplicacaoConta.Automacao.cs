using System.Text.Json.Nodes;
using PokeIdleDeck.Painel.Analise;
using PokeIdleDeck.Painel.Automacao;
using PokeIdleDeck.Painel.Dominio;
using PokeIdleDeck.Painel.Registro;

namespace PokeIdleDeck.Painel.Conta;

public sealed record ProximoMarcoTopCatch(int Marco, int Faltam, IReadOnlyList<PremioMarco> Premios);

public sealed record AlvoComNomes(AlvoTopCatch Alvo, IReadOnlyList<string> Nomes);

public sealed record ModeloTopCatch(
    string Semana,
    int N,
    bool Estreia,
    long FimMs,
    ProximoMarcoTopCatch? Proximo,
    PosicaoTopCatch? Posicao,
    long? RankingEm,
    bool ListaConhecida,
    IReadOnlyList<AlvoComNomes> Alvos,
    int Alcancaveis,
    double? NivelTreinador);

public sealed record ShinyNuncaCapturado(int SpeciesId, string Nome, int Vistos);

public sealed record ModeloShinies(IReadOnlyList<ShinyDaSessao> Sessoes, IReadOnlyList<ShinyNuncaCapturado> NuncaCapturados);

public sealed partial class AplicacaoConta
{
    private RastreadorTopCatch _rastreadorTopCatch = new();
    private PreferenciasAutomacao _preferenciasAutomacao = PreferenciasAutomacao.Padrao;
    private Postar _postar = (_, _) => SituacaoComando.Simulado;
    private ServicoAutomacao? _automacao;
    private int _primeiroIdComando = 1;
    private long? _pausaAte;
    private string? _avisoAutomacao;
    private int _versaoSessoes;
    private readonly Memo<ModeloTopCatch?> _memoTopCatch = new();
    private readonly Memo<ModeloShinies> _memoShinies = new();
    private readonly Memo<IReadOnlyList<ItemCompravel>> _memoItens = new();

    public ServicoAutomacao Automacao => _automacao ??= CriarAutomacao();

    public PreferenciasAutomacao PreferenciasAutomacao => _preferenciasAutomacao;

    public void DefinirPostador(Postar postar) => _postar = postar;

    public void SalvarPreferenciasAutomacao(PreferenciasAutomacao p)
    {
        p = PreferenciasAutomacao.Ler(p.ParaJson());
        if (p.Modo != _preferenciasAutomacao.Modo)
            _avisoAutomacao = null;
        _preferenciasAutomacao = p;
        _logAutomacao.Info("Preferências de automação alteradas", new Dictionary<string, object?> { ["ligada"] = p.Ligada });
        if (_repositorio is null)
            return;
        try
        {
            _repositorio.Banco.GravarMeta(PreferenciasAutomacao.ChaveMeta, p.ParaJson().ToJsonString());
        }
        catch (Exception erro)
        {
            _log.Error("Falha ao gravar as preferências de automação", null, erro);
        }
    }

    public bool AlterarPreferenciasAutomacao(Func<PreferenciasAutomacao, PreferenciasAutomacao> mudar, string? nickEsperado)
    {
        if (!string.Equals(nickEsperado, _estado.Jogador()?.Nick, StringComparison.OrdinalIgnoreCase))
        {
            _logAutomacao.Warn("Alteração das preferências descartada: a tela mostrava outra conta");
            return false;
        }
        SalvarPreferenciasAutomacao(mudar(_preferenciasAutomacao));
        return true;
    }

    public long? PausaAutomacao => _pausaAte;

    public void PausarAutomacao(long ateMs)
    {
        _pausaAte = ateMs;
        _logAutomacao.Info("Automação pausada", Ctx.De(("ate", DateTimeOffset.FromUnixTimeMilliseconds(ateMs).ToString("O"))));
    }

    public void RetomarAutomacao()
    {
        if (_pausaAte is null)
            return;
        _pausaAte = null;
        _logAutomacao.Info("Automação retomada");
    }

    private void MudarModoAutomacao(ModoAutomacao modo, string aviso)
    {
        SalvarPreferenciasAutomacao(_preferenciasAutomacao with { Modo = modo });
        _avisoAutomacao = aviso;
        _logAutomacao.Warn("Modo da automação mudado sozinho", Ctx.De(("modo", PreferenciasAutomacao.NomeModo(modo)), ("aviso", aviso)));
    }

    public void TiqueAutomacao()
    {
        _rastreadorTopCatch.VerificarVirada(_agora());
        Automacao.Tique();
    }

    public string? SemanaTopCatch() => _rastreadorTopCatch.Situacao()?.Semana;

    public IReadOnlyList<AlvoTopCatch>? AlvosTopCatch(IReadOnlySet<string> pulados)
    {
        var s = _rastreadorTopCatch.Situacao();
        if (s?.Especies is null)
            return null;
        return Analise.AlvosTopCatch.Calcular(_estado.Hunts, _estado.Jogador()?.Level, s.Especies, pulados);
    }

    public DestinoFarm? DestinoFarm(string item, int? tier)
    {
        var m = Drops(tier);
        if (MapaDrops.MelhorHuntParaItem(item, m.Linhas) is not { } melhor)
            return null;
        return new DestinoFarm(melhor.Linha.Slug, melhor.Linha.Outland ? m.Tier?.Tier : null);
    }

    public ModeloDrops Drops(int? tier)
    {
        var nivel = _estado.Jogador()?.Level;
        var efetivo = MapaDrops.TierEfetivo(_estado.Drops.Tiers, tier, nivel);
        var abates = (RankingAtual()?.Linhas ?? []).GroupBy(l => l.Slug).ToDictionary(g => g.Key, g => g.First().AbatesH);
        var linhas = MapaDrops.MapaPorHunt(_estado.Hunts, abates, nivel,
            new ContextoDrops(_especies, ItemPorNome, _estado.Drops, efetivo));
        var bosses = _estado.Drops.Bosses;
        return new ModeloDrops(efetivo, _estado.Drops.Tiers, nivel, linhas, bosses, MapaDrops.ItensDoMapa(linhas, bosses));
    }

    private ILogPainel _logAutomacao => _logBase.ComModulo("automacao");

    private Item? ItemPorNome(string nome) =>
        _itens.PorNome(nome) ?? _estado.ItensJogo.Values.FirstOrDefault(i => string.Equals(i.Name, nome.Trim(), StringComparison.OrdinalIgnoreCase));

    private ResultadoRanking? RankingAtual()
    {
        if (!_estado.RecebeuWelcome)
            return null;
        AtualizarAnalises(_agora(), Precos(), _estado.Jogador());
        return _cacheRanking;
    }

    private ServicoAutomacao CriarAutomacao() => new(new DependenciasAutomacao(
        () => _preferenciasAutomacao,
        () => _estado.Jogador(),
        (id, c) => _postar(id, c),
        PrecoAutomacao,
        slug => RankingAtual()?.Linhas.FirstOrDefault(l => l.Slug == slug)?.MelhorPokemon?.Id.Texto,
        CandidatasRotacao,
        nome => _especies.IdPorNome(nome),
        item => DestinoFarm(item, _preferenciasAutomacao.OutlandTier),
        SemanaTopCatch,
        AlvosTopCatch,
        _agora,
        _logAutomacao,
        _primeiroIdComando,
        () => _conectado(),
        () => _pausaAte,
        MudarModoAutomacao,
        InfoItemAutomacao,
        () => _estado.Passe(AgoraDoJogo()),
        () => _estado.Prey(AgoraDoJogo()),
        () => _estado.HuntPorSlug(_estado.Jogador()?.HuntSlug),
        MelhoresHunts,
        id => _especies.Obter(id)?.Nome));

    private long _adiantamentoDoRelogio;

    private long AgoraDoJogo() => _agora() - _adiantamentoDoRelogio;

    private void AcertarRelogioDoJogo(JsonNode? dados, long recebidoEm)
    {
        if (Json.Campo(Json.Campo(dados, "estado"), "servidorAgora") is { } s && Json.NumeroFinito(s) is double servidor && servidor > 0)
            _adiantamentoDoRelogio = recebidoEm - (long)servidor;
    }

    private IReadOnlyList<Hunt> MelhoresHunts()
    {
        if (_especies.Tamanho == 0)
            return [];
        return Rotacao.Melhores(CandidatasRotacao(), _estado.Jogador()?.Level ?? 0, _preferenciasAutomacao.Rotacao.Criterio)
            .Select(_estado.HuntPorSlug)
            .OfType<Hunt>()
            .Take(PreyAutomatico.MaximoHunts)
            .ToList();
    }

    private Func<bool> _conectado = () => true;

    public void DefinirConexao(Func<bool> conectado) => _conectado = conectado;

    private InfoItem? InfoItemAutomacao(long id)
    {
        var item = (_estado.ItensJogo.TryGetValue(id, out var i) ? i : null) ?? _itens.Obter(id);
        return item is null ? null : new InfoItem(item.Category, item.NpcPrice);
    }

    private double? PrecoAutomacao(KindCompra kind, long id) => kind == KindCompra.Ball
        ? _estado.Bolas.TryGetValue(id, out var b) ? b.PriceGold : null
        : (_estado.ItensJogo.TryGetValue(id, out var i) ? i.NpcPrice : null) ?? _itens.Obter(id)?.NpcPrice;

    private IReadOnlyList<CandidataRotacao> CandidatasRotacao() =>
        (RankingAtual()?.Linhas ?? []).Select(l =>
        {
            var e = Recomendacoes.Estimar(l);
            return new CandidataRotacao(l.Slug, l.Nivel, e.Valores.LucroH, e.Valores.XpH, e.Valores.GoldH, e.Confianca);
        }).ToList();

    private void ReiniciarAutomacao()
    {
        if (_automacao is not null)
            _primeiroIdComando = _automacao.Emissor.ProximoId;
        _automacao = null;
        _rastreadorTopCatch = new RastreadorTopCatch();
        _preferenciasAutomacao = _repositorio is null
            ? PreferenciasAutomacao.Padrao
            : LerPreferenciasGravadas(_repositorio);
    }

    private PreferenciasAutomacao LerPreferenciasGravadas(Persistencia.RepositorioSessoes repositorio)
    {
        try
        {
            return PreferenciasAutomacao.LerTexto(repositorio.Banco.LerMeta(PreferenciasAutomacao.ChaveMeta));
        }
        catch (Exception erro)
        {
            _log.Error("Falha ao ler as preferências de automação; usando o padrão", null, erro);
            return PreferenciasAutomacao.Padrao;
        }
    }

    private void ReceberTopCatch(JsonNode? dados, long em)
    {
        switch (Json.Texto(Json.Campo(dados, "t")))
        {
            case "topCatch":
                _rastreadorTopCatch.AoResposta(dados, em);
                break;
            case "ranking":
                _rastreadorTopCatch.AoRanking(dados, em);
                break;
        }
    }

    private void ReceberBatalhaAutomacao(IReadOnlyList<JsonNode?> eventos, long em)
    {
        foreach (var ev in eventos)
            _rastreadorTopCatch.AoCapturaNova(ev, em);
        Automacao.AoEventosBatalha(eventos);
    }

    private ModeloTopCatch? MontarTopCatchMemo(Jogador? j)
    {
        _rastreadorTopCatch.VerificarVirada(_agora());
        return _memoTopCatch.Obter([_rastreadorTopCatch, _rastreadorTopCatch.Versao, _estado, j, _especies], () => MontarTopCatch(j));
    }

    private ModeloShinies MontarShiniesMemo(long agora)
    {
        var viva = _rastreador.SessaoAoVivo(agora);
        return _memoShinies.Obter(
            [_versaoSessoes, viva?.Id, viva?.Fim, viva?.ShiniesVistos, viva?.Shinies, _estado.PokedexBruto, _especies],
            () => MontarShinies(agora));
    }

    private ModeloTopCatch? MontarTopCatch(Jogador? j)
    {
        _rastreadorTopCatch.VerificarVirada(_agora());
        var s = _rastreadorTopCatch.Situacao();
        if (s is null)
            return null;
        var nivel = j?.Level;
        var marco = TopCatch.ProximoMarco(s.N);
        var ranking = s.Ranking?.Semana == s.Semana ? s.Ranking : null;
        return new ModeloTopCatch(
            s.Semana,
            s.N,
            s.Estreia,
            TopCatch.FimDaSemana(s.Semana),
            marco is null ? null : new ProximoMarcoTopCatch(marco.Marco, marco.Marco - s.N, marco.Premios),
            ranking is not null && s.N > 0 ? TopCatch.PosicaoNoRanking(s.N, ranking.Linhas, j?.Nick, nivel ?? 0) : null,
            ranking?.Em,
            s.Especies is not null,
            Analise.AlvosTopCatch.Calcular(_estado.Hunts, nivel, s.Especies ?? new HashSet<string>())
                .Select(a => new AlvoComNomes(a, a.Faltam.Select(id => _especies.Obter(id)?.Nome ?? $"#{id}").ToList()))
                .ToList(),
            Analise.AlvosTopCatch.Alcancaveis(_estado.Hunts, nivel),
            nivel);
    }

    private ModeloShinies MontarShinies(long agora)
    {
        var todas = new Dictionary<string, Dominio.Sessao.Sessao>(_sessoes);
        if (_rastreador.SessaoAoVivo(agora) is { } viva)
            todas[viva.Id] = viva;
        return new ModeloShinies(
            Shinies.DasSessoes(todas.Values.Select(s => new SessaoShiny(s.Id, s.Inicio, s.Fim, s.HuntSlug, s.HuntNome, s.ShiniesVistos, s.Shinies))),
            Shinies.NuncaCapturados(Shinies.LerShinyDex(_estado.PokedexBruto))
                .Select(d => new ShinyNuncaCapturado(d.SpeciesId, _especies.Obter(d.SpeciesId)?.Nome ?? $"#{d.SpeciesId}", d.Vistos))
                .ToList());
    }
}
