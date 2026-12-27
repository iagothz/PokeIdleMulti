using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using PokeIdleDeck.Painel.Analise;
using Automacao_ = PokeIdleDeck.Painel.Automacao;
using PokeIdleDeck.Painel.Configuracao;
using PokeIdleDeck.Painel.Dominio;
using PokeIdleDeck.Painel.Dominio.Sessao;
using PokeIdleDeck.Painel.Persistencia;
using PokeIdleDeck.Painel.Registro;

namespace PokeIdleDeck.Painel.Conta;

public sealed partial class AplicacaoConta
{
    public const string ChaveMetas = "painel.metas";
    public const string ChaveSazonalVisto = "painel.sazonalVisto";
    private const long DiaMs = 86_400_000;
    private const double MsHora = 3_600_000;
    private const long ValidadeDeltaMs = 10_000;
    private const double FolgaNivelPokemon = 5;
    private const int MaxCandidatosDoDia = 3;

    private readonly ILogPainel _log;
    private readonly ILogPainel _logBase;
    private readonly ILogPainel _logEstado;
    private readonly Func<long> _agora;
    private readonly RastreadorSessao _rastreador;
    private readonly Dictionary<string, Sessao> _sessoes = new();
    private readonly HashSet<string> _ativosLogados = new();
    private readonly List<string> _avisos = new();
    private EstadoJogo _estado;
    private RepositorioSessoes? _repositorio;
    private CatalogoEspecies _especies = new();
    private CatalogoItens _itens = new();
    private long? _ultimaMensagemEm;
    private bool _aguardandoEstadoCheio;
    private double? _diaCarimbado;
    private int? _metaTreinador;
    private long? _sazonalVisto;
    private readonly ServicoSimulacao _simulacao;
    private readonly double _amostraMinimaMs;
    private ResultadoRanking? _cacheRanking;
    private AnaliseTime? _cacheTime;
    private DoTipoDoDia? _cacheDoTipo;
    private Dictionary<string, ProjecaoSessao> _cacheProjecoes = new();
    private double _analisesValidasAte = double.PositiveInfinity;
    private long _calculadoEm;
    private string? _huntDoCache;
    private bool _deltaPendente;

    public AplicacaoConta(ILogPainel log, ConfigPainel config, Func<long> agora)
    {
        _logBase = log;
        _log = log.ComModulo("aplicacao");
        _logEstado = log.ComModulo("estado");
        _agora = agora;
        _estado = NovoEstado();
        _simulacao = new ServicoSimulacao(() => _estado, () => _especies);
        _amostraMinimaMs = config.AmostraMinimaMs;
        _rastreador = new RastreadorSessao(
            new OpcoesRastreador(config.PausaMaximaMs, config.SessaoMinimaMs, agora, SalvarSessao, slug => _estado.HuntPorSlug(slug)?.Nome),
            log.ComModulo("sessao"));
    }

    public EstadoJogo Estado => _estado;

    public RastreadorSessao Rastreador => _rastreador;

    internal IReadOnlyCollection<Sessao> Sessoes => _sessoes.Values;

    internal int CalculosDeAnalise { get; private set; }

    internal IReadOnlyDictionary<string, ProjecaoSessao> ProjecoesPorSessao => _cacheProjecoes;

    private void Invalidar()
    {
        _cacheRanking = null;
        _versaoSessoes++;
    }

    public void DefinirCatalogos(CatalogoEspecies? especies, CatalogoItens? itens)
    {
        _especies = especies ?? new CatalogoEspecies();
        _itens = itens ?? new CatalogoItens();
        Invalidar();
    }

    public void UsarRepositorio(RepositorioSessoes? repositorio)
    {
        _repositorio = repositorio;
        _sessoes.Clear();
        _diaCarimbado = null;
        _metaTreinador = null;
        _sazonalVisto = null;
        Invalidar();
        if (repositorio is not null)
            CarregarHistorico(repositorio);
        ReiniciarAutomacao();
        ReiniciarMercado();
        CarregarPreferenciaBackup();
        _mensagemBackup = null;
        CarregarImportacao();
    }

    public ResultadoAplicacao Receber(JsonNode? dados, long recebidoEm)
    {
        _ultimaMensagemEm = recebidoEm;
        if (TrazEstadoCheio(dados))
        {
            _aguardandoEstadoCheio = false;
            Invalidar();
        }
        AcertarRelogioDoJogo(dados, recebidoEm);
        var resultado = _estado.AplicarMensagem(dados);
        if (resultado == ResultadoAplicacao.Batalha && dados?["ev"] is JsonArray ev)
        {
            var eventos = ev.ToList();
            _rastreador.ProcessarEventos(eventos, recebidoEm);
            RegistrarPokemonAtivo();
            ReceberBatalhaAutomacao(eventos, recebidoEm);
        }
        if (resultado == ResultadoAplicacao.Ignorada)
        {
            ReceberTopCatch(dados, recebidoEm);
            ReceberMercado(dados);
            ReceberLimites(dados);
        }
        return resultado;
    }

    public void Checkpoint() => _rastreador.Checkpoint();

    public void Encerrar(string motivo) => _rastreador.Encerrar(motivo, _agora());

    public void ReiniciarPagina()
    {
        _estado.Alterado -= AoMudarEstado;
        _estado = NovoEstado();
        _ultimaMensagemEm = null;
        _aguardandoEstadoCheio = true;
        _rastreadorTopCatch = new RastreadorTopCatch();
        Invalidar();
    }

    internal static bool TrazEstadoCheio(JsonNode? dados)
    {
        var t = Json.Texto(Json.Campo(dados as JsonObject, "t"));
        return t == "welcome" || (t == "estado" && dados?["estado"]?["cheio"] is JsonValue v && v.TryGetValue<bool>(out var cheio) && cheio);
    }

    public void DefinirMetaTreinador(int? nivel)
    {
        _metaTreinador = nivel;
        if (_repositorio is null)
            return;
        var metas = new JsonObject();
        if (nivel is int n)
            metas["Treinador"] = n;
        try
        {
            _repositorio.Banco.GravarMeta(ChaveMetas, metas.ToJsonString());
        }
        catch (Exception erro)
        {
            _log.Error("Falha ao gravar a meta do treinador", null, erro);
        }
    }

    public void ConfirmarAvisoSazonal(long desde)
    {
        _sazonalVisto = desde;
        if (_repositorio is null)
            return;
        try
        {
            _repositorio.Banco.GravarMeta(ChaveSazonalVisto, desde.ToString(CultureInfo.InvariantCulture));
        }
        catch (Exception erro)
        {
            _log.Error("Falha ao gravar o aviso sazonal visto", null, erro);
        }
    }

    public IReadOnlyList<AnaliseDeHunt> MelhoresHuntsPara(string pokemonId, string criterio, int limite = 10)
    {
        var jogador = _estado.Jogador();
        var pk = jogador?.Pokemons.FirstOrDefault(p => p.Id.Texto == pokemonId);
        if (jogador is null || pk is null)
            return [];
        var agora = _agora();
        var nivel = jogador.Level;
        return _simulacao.MelhoresHunts(
            pk,
            _estado.Hunts.Where(h => nivel is not double n || h.Nivel <= n).ToList(),
            criterio,
            limite,
            _cacheRanking?.Calibracao ?? _simulacao.Calibracao(_sessoes.Values.ToList()),
            Multiplicadores.Calcular(EntradaMultiplicadores.De(_estado.Bonus(agora), agora)));
    }

    public ResultadoTimeElementos? TimeElementos(double nivelMinimo, bool considerarPotencial = false, double? nivelAlvo = null)
    {
        var jogador = _estado.Jogador();
        if (jogador is null || !_estado.RecebeuWelcome)
            return null;
        return Analise.TimeElementos.Montar(new EntradaTimeElementos(
            jogador.Pokemons,
            jogador.ActiveId,
            _especies,
            _estado.TabelaTipos,
            _estado.Hunts,
            jogador.Level,
            Math.Max(0, nivelMinimo),
            considerarPotencial,
            nivelAlvo));
    }

    public ResultadoBestiario? Bestiario()
    {
        if (!_estado.RecebeuWelcome)
            return null;
        var sessoes = new Dictionary<string, Sessao>(_sessoes);
        if (_rastreador.SessaoAoVivo(_agora()) is { } viva)
            sessoes[viva.Id] = viva;
        return Analise.Bestiario.Montar(new EntradaBestiario(
            _estado.Hunts,
            _especies,
            _estado.PokedexBruto,
            sessoes.Values.Select(s => new SessaoRitmo(s.HuntSlug, s.HuntNome, s.MsAtivo, s.Abates, s.Spawns.ToDictionary(kv => kv.Key, kv => (double)kv.Value))).ToList()));
    }

    public ResultadoDetalheSessao? DetalheSessao(string id)
    {
        var viva = _rastreador.SessaoAoVivo(_agora());
        var s = viva?.Id == id ? viva : _sessoes.GetValueOrDefault(id);
        if (s is null)
            return null;
        return Analise.DetalheSessao.Detalhar(s, Precos(), new NomesDetalhe(
            b => _estado.Bolas.TryGetValue(b, out var bola) ? bola.Nome ?? bola.Name ?? $"Bola {b}" : $"Bola {b}",
            i => _itens.Nome(i.ToString(CultureInfo.InvariantCulture)),
            e => _especies.Obter(e)?.Nome ?? $"#{e}"));
    }

    public ResultadoHistorico Historico(string? filtroSlug, int limite)
    {
        RankingAtual();
        return Analise.Historico.Montar(_sessoes.Values.ToList(), Precos(), filtroSlug, limite, s =>
        {
            if (!_cacheProjecoes.TryGetValue(s.Id, out var p) || _estado.HuntPorSlug(s.HuntSlug) is not { } hunt)
                return null;
            return new ProjecaoNoHistorico(p.AbatesHAgora * FormulasJogo.XpDoNivel(hunt.Nivel), p.NivelEpoca, p.NivelAgora, p.Reconstruida);
        });
    }

    public string NomeEspecie(int? id) => _especies.Obter(id)?.Nome ?? (id is int n ? $"#{n}" : "?");

    public ModeloConta Modelo()
    {
        var jogador = _estado.Jogador();
        var ativo = _estado.PokemonAtivo();
        var agora = _agora();
        var atual = _rastreador.SessaoAoVivo(agora);
        var precos = Precos();
        AtualizarAnalises(agora, precos, jogador);
        ModeloSessao? sessao = null;
        RitmoXp? ritmoTreinador = null;
        if (atual is not null)
        {
            var taxas = Taxas.De(atual, precos);
            var hunt = _estado.HuntPorSlug(atual.HuntSlug);
            var (treinador, pokemon) = RitmosDeXp(hunt, taxas.AbatesH, taxas.XpTreinadorH, taxas.XpPokemonH);
            if (taxas.MsAtivo >= ModeloConta.AmostraRitmoMs)
                ritmoTreinador = treinador;
            sessao = MontarSessao(atual, taxas, hunt, jogador, ativo, precos, treinador, pokemon);
        }
        ritmoTreinador ??= RitmoSimulado(atual, jogador, ativo);

        var meta = MetaDoTreinador(jogador, ritmoTreinador ?? new RitmoXp(0, [FaixaBonus.Neutra], QuemGanhaXp.XpTreinador));
        var recomendacao = Recomendar(atual, jogador, ativo);
        var sazonal = MontarSazonal(ativo);
        var medindo = sessao is not null && sessao.Taxas.MsAtivo < ModeloConta.AmostraFaixaMs;
        var resumo = new ResumoFaixa(
            medindo,
            sessao?.Taxas.XpPokemonH,
            sessao?.Taxas.LucroRealH,
            sessao?.Autonomia.Limitante?.MsRestante,
            meta,
            recomendacao is { Vale: true } ? recomendacao : null);
        return new ModeloConta(
            sessao,
            sazonal,
            jogador is null ? null : MontarFarm(jogador),
            meta,
            resumo,
            _sessoes.Count,
            _rastreador.EventosInvalidos,
            _avisos.ToList(),
            _estado.RecebeuWelcome ? _cacheRanking : null,
            jogador?.Level,
            recomendacao,
            sazonal?.Mudanca is { } mudanca && mudanca.Desde != _sazonalVisto ? mudanca : null,
            HuntDasAnalises(atual, jogador),
            ativo is not null)
        {
            Automacao = Automacao.Modelo() with { Aviso = _avisoAutomacao },
            TopCatch = MontarTopCatchMemo(jogador),
            Shinies = _estado.RecebeuWelcome ? MontarShiniesMemo(agora) : null,
            PreferenciasAutomacao = _preferenciasAutomacao,
            Nick = jogador?.Nick,
            Teto = jogador?.Teto,
            Progresso = _estado.RecebeuWelcome ? MontarProgresso(atual, precos) : null,
            Time = _estado.RecebeuWelcome ? _cacheTime : null,
            Mercado = Mercado,
            Backup = Backup,
            Importacao = Importacao,
            Diagnostico = new DiagnosticoConta(_estado.RecebeuWelcome, _especies.Tamanho, _repositorio?.Banco.Caminho),
        };
    }

    private void AtualizarAnalises(long agora, Precos precos, Jogador? jogador)
    {
        if (agora >= _analisesValidasAte || (_deltaPendente && agora - _calculadoEm >= ValidadeDeltaMs))
            Invalidar();
        if (_cacheRanking is not null && HuntDasAnalises(jogador) != _huntDoCache)
            Invalidar();
        if (_estado.RecebeuWelcome && _cacheRanking is null)
            RecalcularAnalises(agora, precos, jogador);
    }

    private string? HuntDasAnalises(Jogador? jogador) => _rastreador.SessaoAtual?.HuntSlug ?? jogador?.HuntSlug;

    private static string? HuntDasAnalises(Sessao? atual, Jogador? jogador) => atual?.HuntSlug ?? jogador?.HuntSlug;

    private void RecalcularAnalises(long agora, Precos precos, Jogador? jogador)
    {
        CalculosDeAnalise++;
        _calculadoEm = agora;
        _deltaPendente = false;
        var ativo = _estado.PokemonAtivo();
        var sessoes = _sessoes.Values.ToList();
        var entradaBonus = EntradaMultiplicadores.De(_estado.Bonus(agora), agora);
        var mult = Multiplicadores.Calcular(entradaBonus);
        var faixas = Multiplicadores.FaixasDeBonus(entradaBonus);
        _analisesValidasAte = agora + (faixas.Count > 0 ? faixas[0].Horas : double.PositiveInfinity) * MsHora;
        var calibracao = _simulacao.Calibracao(sessoes);
        var projecoes = CalcularProjecoes(sessoes, calibracao, ativo, agora);
        var simular = ativo is null ? null : _simulacao.SimuladorPara(ativo, calibracao?.Ajustes);
        var simularCru = ativo is null
            ? null
            : _simulacao.SimuladorPara(ativo, (calibracao?.Ajustes ?? AjustesCombate.Nenhum).Com(new AjustesCombate(TipoSazonal: Talvez<string?>.De(null), EscudoSazonal: false)));
        var tipoSazonal = _estado.ParametrosCombate.TipoSazonal;
        _cacheRanking = Ranking.Montar(new EntradaRanking(_estado.Hunts, sessoes, _especies, _estado.TabelaTipos, ativo, jogador?.Pokemons ?? [], precos, _amostraMinimaMs)
        {
            Multiplicadores = mult,
            Simular = simular,
            SimularCru = simularCru,
            PreferirSimulacao = true,
            Projecoes = projecoes,
            Calibracao = calibracao,
            TipoSazonal = string.IsNullOrEmpty(tipoSazonal) ? default : Talvez<string?>.De(tipoSazonal),
            FatorBikeAtual = jogador is null ? null : _simulacao.FatorBikeAtual(),
            FatorXpTime = jogador is null ? null : XpShare.FatorXpTime(XpShare.ReceptoresXp(jogador.ActiveId, jogador.Casas, jogador.Pokemons)),
        });
        _huntDoCache = HuntDasAnalises(jogador);
        var hunt = _estado.HuntPorSlug(_huntDoCache);
        _cacheTime = hunt is not null && jogador is not null
            ? new AnaliseTime(hunt.Slug, string.IsNullOrEmpty(hunt.Nome) ? hunt.Slug : hunt.Nome, hunt.Nivel, jogador.ActiveId, _simulacao.AnalisarTime(hunt, _simulacao.Equipe(jogador), calibracao, mult), calibracao)
            : null;
        _cacheDoTipo = jogador is null ? null : MelhorDoTipoDoDia(jogador, ativo, calibracao, mult);
    }

    private Dictionary<string, ProjecaoHunt> CalcularProjecoes(IReadOnlyList<Sessao> sessoes, Calibracao? calibracao, PokemonJogador? ativo, long agora)
    {
        _cacheProjecoes = new Dictionary<string, ProjecaoSessao>();
        var porHunt = new Dictionary<string, List<AmostraProjecao>>();
        foreach (var s in sessoes)
        {
            var propria = _simulacao.Projetar(s, calibracao);
            if (propria is not null)
                _cacheProjecoes[s.Id] = propria;
            var mesmoPokemon = ativo is null || s.Pokemon?.Id == ativo.Id.Texto;
            var projecao = mesmoPokemon ? propria : _simulacao.Projetar(s, calibracao, ativo);
            if (projecao is null)
                continue;
            if (!porHunt.TryGetValue(s.HuntSlug, out var lista))
                porHunt[s.HuntSlug] = lista = new List<AmostraProjecao>();
            lista.Add(new AmostraProjecao(s.MsAtivo, s.Fim, projecao));
        }
        var saida = new Dictionary<string, ProjecaoHunt>();
        foreach (var (slug, lista) in porHunt)
            if (Projecao.AgregarProjecoes(lista, agora) is { } p)
                saida[slug] = p;
        return saida;
    }

    private DoTipoDoDia? MelhorDoTipoDoDia(Jogador jogador, PokemonJogador? ativo, Calibracao? calibracao, Multiplicadores mult)
    {
        var tipo = _estado.ParametrosCombate.TipoSazonal;
        if (string.IsNullOrEmpty(tipo) || jogador.Level is not double nivel)
            return null;
        var hunts = _estado.Hunts.Where(h => h.Nivel <= nivel).ToList();
        var limitePokemon = nivel + FolgaNivelPokemon;
        var candidatos = jogador.Pokemons
            .Where(p => p.Id.Texto != ativo?.Id.Texto)
            .Where(p => (p.Level ?? 0) <= limitePokemon)
            .Where(p => DicasTipo.TiposDoPokemon(p, _especies)?.Defesa.Contains(tipo) ?? false)
            .OrderByDescending(p => p.Level ?? 0)
            .Take(MaxCandidatosDoDia);
        (PokemonJogador Pokemon, AnaliseDeHunt Top)? melhor = null;
        foreach (var pokemon in candidatos)
        {
            var top = _simulacao.MelhoresHunts(pokemon, hunts, "xp", 1, calibracao, mult).FirstOrDefault();
            if (top is not null && (melhor is null || top.Analise.XpPokemonH > melhor.Value.Top.Analise.XpPokemonH))
                melhor = (pokemon, top);
        }
        if (melhor is not { } m)
            return null;
        var doAtivo = ativo is null ? null : _simulacao.MelhoresHunts(ativo, hunts, "xp", 1, calibracao, mult).FirstOrDefault();
        return new DoTipoDoDia(m.Pokemon, m.Top.Slug, m.Top.Nome, m.Top.Analise.XpPokemonH, doAtivo?.Analise.XpPokemonH, doAtivo?.Nome);
    }

    private RitmoXp? RitmoSimulado(Sessao? atual, Jogador? jogador, PokemonJogador? ativo)
    {
        if (jogador is null || ativo is null || _cacheTime?.Linhas.FirstOrDefault(l => l.Pokemon.Id.Texto == ativo.Id.Texto) is not { } simulado)
            return null;
        var hunt = _estado.HuntPorSlug(atual?.HuntSlug ?? jogador.HuntSlug);
        return RitmosDeXp(hunt, simulado.AbatesH, simulado.XpTreinadorH, simulado.XpPokemonH).Treinador;
    }

    private RecomendacaoHunt? Recomendar(Sessao? atual, Jogador? jogador, PokemonJogador? ativo)
    {
        if (_cacheRanking is null || jogador?.Level is not double nivel || ativo is null)
            return null;
        return Recomendacoes.Recomendar(_cacheRanking.Linhas, atual?.HuntSlug ?? jogador.HuntSlug, _preferenciasAutomacao.CriterioRecomendacao, nivel, _preferenciasAutomacao.MargemRecomendacao);
    }

    private EstadoJogo NovoEstado()
    {
        var estado = new EstadoJogo(_logEstado);
        estado.Alterado += AoMudarEstado;
        return estado;
    }

    private void CarregarHistorico(RepositorioSessoes repositorio)
    {
        try
        {
            foreach (var s in repositorio.Listar())
                _sessoes[s.Id] = s;
            _metaTreinador = LerMetaTreinador(repositorio.Banco.LerMeta(ChaveMetas));
            _sazonalVisto = long.TryParse(repositorio.Banco.LerMeta(ChaveSazonalVisto), NumberStyles.Integer, CultureInfo.InvariantCulture, out var visto) ? visto : null;
            _log.Info("Histórico carregado", new Dictionary<string, object?> { ["sessoes"] = _sessoes.Count });
        }
        catch (Exception erro)
        {
            Avisar("Não foi possível ler o histórico salvo; as novas sessões continuam sendo registradas.");
            _log.Error("Falha ao carregar histórico", null, erro);
        }
    }

    private int? LerMetaTreinador(string? json)
    {
        if (json is null)
            return null;
        try
        {
            return JsonNode.Parse(json)?["Treinador"] is JsonValue v && v.TryGetValue<double>(out var n) && Json.Inteiro(n) && n > 0 ? (int)n : null;
        }
        catch (JsonException erro)
        {
            _log.Warn("Meta do treinador gravada ilegível", new Dictionary<string, object?> { ["erro"] = erro.Message });
            return null;
        }
    }

    private void Avisar(string msg)
    {
        if (!_avisos.Contains(msg))
            _avisos.Add(msg);
    }

    private void AoMudarEstado(ResultadoAplicacao _)
    {
        _deltaPendente = true;
        CarimbarDiaSazonal();
        _rastreadorTopCatch.AoEstado(_estado.TopCatchBruto, _ultimaMensagemEm ?? _agora());
        var j = _estado.Jogador();
        if (j is null || _aguardandoEstadoCheio)
            return;
        _rastreador.DefinirHunt(j.NoCentro ? null : j.HuntSlug, null, _ultimaMensagemEm);
        RegistrarPokemonAtivo();
    }

    private void CarimbarDiaSazonal()
    {
        var fim = _estado.FimDiaSazonal;
        if (fim is null || _diaCarimbado == fim)
            return;
        _diaCarimbado = fim;
        var p = _estado.ParametrosCombate;
        foreach (var s in _sessoes.Values.ToList())
        {
            if (s.Sazonal is not null || s.Inicio < fim - DiaMs || s.Inicio >= fim)
                continue;
            var carimbada = s.CopiaRasa();
            carimbada.Sazonal = new SazonalDaSessao(p.TipoSazonal, p.EscudoSazonal);
            _sessoes[s.Id] = carimbada;
            Invalidar();
            try
            {
                _repositorio?.Salvar(carimbada);
                _log.Info("Dia sazonal gravado na sessão", new Dictionary<string, object?> { ["id"] = s.Id, ["tipo"] = p.TipoSazonal });
            }
            catch (Exception erro)
            {
                _log.Warn("Falha ao gravar o dia sazonal na sessão", new Dictionary<string, object?> { ["id"] = s.Id, ["erro"] = erro.Message });
            }
        }
    }

    private void RegistrarPokemonAtivo()
    {
        var p = _estado.ParametrosCombate;
        _rastreador.RegistrarSazonal(new SazonalDaSessao(p.TipoSazonal, p.EscudoSazonal));
        _rastreador.RegistrarBicicleta(_estado.Jogador()?.Bicicleta);
        var agora = _ultimaMensagemEm ?? _agora();
        var m = Multiplicadores.Calcular(EntradaMultiplicadores.De(_estado.Bonus(agora), agora));
        _rastreador.RegistrarBonus(new BonusDaSessao(m.XpTreinador, m.XpPokemon, m.BonusLootPct, m.Ativos.Select(Multiplicadores.TextoBonus).ToList()));
        var pk = _estado.PokemonAtivo();
        if (pk is null)
            return;
        var id = pk.Id.Texto;
        if (_ativosLogados.Add(id))
            _log.Info("Dados de combate do ativo", new Dictionary<string, object?>
            {
                ["id"] = id,
                ["speciesId"] = pk.SpeciesId,
                ["level"] = pk.Level,
                ["ivs"] = pk.Ivs is not null,
                ["quality"] = pk.Quality,
                ["potencia"] = pk.Potencia,
                ["shiny"] = pk.Shiny ?? false,
                ["refino"] = Projecao.DeStats(pk.Refino),
                ["stats"] = pk.Stats is not null,
                ["maxHp"] = pk.MaxHp,
                ["tmElemental"] = pk.TmElemental,
                ["tmAoe"] = pk.TmAoe ?? false,
                ["golpes"] = _especies.Obter(pk.SpeciesId)?.Golpes.Count ?? 0,
            });
        _rastreador.RegistrarPokemon(new PokemonDaSessao(id, pk.SpeciesId, pk.Level));
        _rastreador.RegistrarFicha(Projecao.FichaDe(pk));
    }

    private void SalvarSessao(Sessao s)
    {
        _sessoes[s.Id] = s;
        Invalidar();
        if (!s.Aberta)
        {
            _log.Info("Sessão encerrada", new Dictionary<string, object?>
            {
                ["id"] = s.Id,
                ["hunt"] = s.HuntSlug,
                ["msAtivo"] = s.MsAtivo,
                ["abates"] = s.Abates,
            });
            LogarResumo(s);
            AvisarSessaoEncerrada();
        }
        if (_repositorio is null)
            return;
        try
        {
            _repositorio.Salvar(s);
        }
        catch (Exception erro)
        {
            Avisar("Falha ao salvar uma sessão no banco da conta.");
            _log.Error("Falha ao persistir sessão", new Dictionary<string, object?> { ["id"] = s.Id }, erro);
        }
    }

    private void LogarResumo(Sessao s)
    {
        try
        {
            var hunt = _estado.HuntPorSlug(s.HuntSlug);
            var agora = _agora();
            var calibracao = _simulacao.Calibracao(_sessoes.Values.ToList());
            ResultadoSimulacao? simulado = null;
            if (s.Pokemon is { } registro && hunt is not null)
            {
                var pk = _estado.Jogador()?.Pokemons.FirstOrDefault(p => p.Id.Texto == registro.Id) ?? Projecao.SoId(registro.Id);
                if (registro.SpeciesId is double esp)
                    pk = pk with { SpeciesId = (int)esp };
                if (registro.Level is double lv)
                    pk = pk with { Level = Js.Round((lv + (registro.LevelFinal ?? lv)) / 2) };
                simulado = _simulacao.SimuladorPara(pk with { Stats = null, MaxHp = null }, calibracao?.Ajustes)?.Invoke(hunt);
            }
            _log.Info("Resumo da sessão", ResumoSessao.Montar(new EntradaResumo(
                s,
                hunt?.Nivel,
                _especies.Obter(s.Pokemon?.SpeciesId is double e ? (int)e : null),
                Taxas.De(s, Precos()),
                simulado,
                calibracao,
                _estado.ParametrosCombate,
                Multiplicadores.Calcular(EntradaMultiplicadores.De(_estado.Bonus(agora), agora)))));
        }
        catch (Exception erro)
        {
            _log.Error("Falha ao montar o resumo da sessão", null, erro);
        }
    }

    private static long? IdNumerico(string id) =>
        long.TryParse(id, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) ? n : null;

    private double PrecoItem(long id) => _itens.Obter(id)?.NpcPrice ?? (_estado.ItensJogo.TryGetValue(id, out var i) ? i.NpcPrice : null) ?? 0;

    private Precos Precos() => new(
        id => _estado.Bolas.TryGetValue(id, out var b) ? b.PriceGold ?? 0 : 0,
        PrecoItem);

    private string NomeItem(string chave)
    {
        if (chave.StartsWith("nome:", StringComparison.Ordinal))
            return chave[5..];
        if (IdNumerico(chave) is long id)
        {
            if (_itens.Obter(id)?.Name is { Length: > 0 } nome)
                return nome;
            if (_estado.ItensJogo.TryGetValue(id, out var doJogo) && doJogo.Name.Length > 0)
                return doJogo.Name;
        }
        return $"Item {chave}";
    }

    private string NomeBola(string chave) =>
        IdNumerico(chave) is long id && _estado.Bolas.TryGetValue(id, out var b) && b.Name is { Length: > 0 } nome ? nome : $"Bola {chave}";

    private string? CategoriaItem(string chave) =>
        IdNumerico(chave) is long id ? (_estado.ItensJogo.TryGetValue(id, out var i) ? i.Category : null) ?? _itens.Obter(id)?.Category : null;

    private (RitmoXp Treinador, RitmoXp Pokemon) RitmosDeXp(Hunt? hunt, double abatesH, double medidoTreinador, double medidoPokemon)
    {
        var r = RitmosDeXpCompletos(hunt, abatesH, medidoTreinador, medidoPokemon);
        return (r.Treinador, r.Pokemon);
    }

    private ModeloSessao MontarSessao(Sessao atual, Taxas taxas, Hunt? hunt, Jogador? jogador, PokemonJogador? ativo, Precos precos, RitmoXp treinador, RitmoXp pokemon)
    {
        var tabela = _estado.TabelaTipos;
        var tipo = hunt is null ? null : DicasTipo.AvaliarHunt(hunt, DicasTipo.TiposDoPokemon(ativo, _especies), _especies, tabela);
        var sugestao = hunt is null ? null : DicasTipo.MelhorDoTime(hunt, jogador?.Pokemons ?? [], _especies, tabela);
        var pontuacaoAtivo = tipo is not null && ativo is not null && hunt is not null ? DicasTipo.PontuarParaHunt(tipo, ativo.Level, hunt) ?? 0 : 0;
        var melhorSimulado = _cacheTime?.Linhas.FirstOrDefault()?.Pokemon;
        var sugerido = _cacheTime is { Linhas.Count: > 0 }
            ? melhorSimulado is not null && ativo is not null && melhorSimulado.Id.Texto != ativo.Id.Texto ? melhorSimulado : null
            : sugestao is not null && ativo is not null && hunt is not null && sugestao.Pokemon.Id.Texto != ativo.Id.Texto && sugestao.Pontuacao > pontuacaoAtivo
                ? sugestao.Pokemon
                : null;
        IEnumerable<ItemConsumido> Consumidos(Dictionary<string, int> mapa, Func<long, double> preco, Func<string, string> rotulo) =>
            mapa.Select(kv => new ItemConsumido(rotulo(kv.Key), kv.Value, (IdNumerico(kv.Key) is long id ? preco(id) : 0) * kv.Value));
        var itensEstoque = jogador?.Itens ?? new Dictionary<string, long>();
        var autonomia = Autonomia.Calcular(new EntradaAutonomia(
            atual.MsAtivo,
            atual.Pocoes,
            atual.Revives,
            atual.Bolas,
            itensEstoque,
            jogador?.Bolas ?? new Dictionary<string, long>(),
            Autonomia.ReservasDoAuto(itensEstoque, jogador?.Automacao, CategoriaItem),
            (categoria, id) => categoria == CategoriaConsumivel.Bola ? NomeBola(id) : NomeItem(id)));
        return new ModeloSessao(
            atual.HuntSlug,
            atual.HuntNome,
            taxas,
            atual.Abates,
            atual.Capturas,
            atual.Fugas,
            atual.Desmaios,
            atual.XpPerdido,
            new MetasSessao(
                Metas.PrevisaoDeNivel(jogador is null ? null : new ProgressoXp(jogador.Level, jogador.Xp, jogador.XpNivel, jogador.XpProximo), treinador),
                Metas.PrevisaoDeNivel(ativo is null ? null : new ProgressoXp(ativo.Level, ativo.Xp, ativo.XpNivel, ativo.XpProximo), pokemon)),
            Consumidos(atual.Pocoes, precos.Item, NomeItem)
                .Concat(Consumidos(atual.Revives, precos.Item, NomeItem))
                .Concat(Consumidos(atual.Bolas, precos.Bola, NomeBola))
                .ToList(),
            atual.Drops
                .Select(kv => new ItemDrop(kv.Value.Nome ?? NomeItem(kv.Key), kv.Value.Qtd, kv.Value.Qtd > 0 ? (double)atual.Abates / kv.Value.Qtd : null))
                .OrderByDescending(d => d.Qtd)
                .ToList(),
            autonomia,
            tipo,
            DanoRecebido.Avaliar(new ContadoresDano(atual.GolpesRecebidos, atual.GolpesSuperEfetivos, atual.DanoRecebido)),
            new ReferenciaHunt(OutrasHuntsDe(atual.HuntSlug, jogador), HistoricoDaHunt(atual, precos)),
            atual.Fases,
            atual.GolpesDados,
            atual.DanoCausado,
            sugerido,
            ativo);
    }

    private OutrasHunts OutrasHuntsDe(string slug, Jogador? jogador)
    {
        var nivel = jogador?.Level;
        var outras = (_cacheRanking?.Linhas ?? []).Where(l => l.Slug != slug && (nivel is not double n || l.Nivel <= n)).ToList();
        return new OutrasHunts(
            outras.Select(l => l.XpH).ToList(),
            outras.Select(l => l.LucroH ?? l.GoldH).ToList(),
            outras.Select(l => l.GoldH).ToList(),
            outras.Select(l => l.AbatesH).ToList());
    }

    private ValoresHunt? HistoricoDaHunt(Sessao atual, Precos precos)
    {
        var anteriores = _sessoes.Values.Where(s => s.HuntSlug == atual.HuntSlug && s.Id != atual.Id && s.MsAtivo > 0).ToList();
        if (anteriores.Count == 0)
            return null;
        var t = Taxas.De(Taxas.Agregar(anteriores), precos);
        return new ValoresHunt(t.XpPokemonH, t.LucroLiquidoH, t.GoldH, t.AbatesH);
    }

    private MetaResumo? MetaDoTreinador(Jogador? jogador, RitmoXp ritmo)
    {
        if (jogador?.Level is not double nivel)
            return null;
        var definida = _metaTreinador is int salvo && salvo > nivel;
        var alvo = definida ? _metaTreinador!.Value : (int)nivel + 1;
        var eta = Progressao.EtaComBonus(jogador.Xp ?? Progressao.XpTotalDoNivel(nivel), alvo, ritmo);
        return new MetaResumo(alvo, eta.MsAte, definida);
    }

    private ModeloSazonal? MontarSazonal(PokemonJogador? ativo)
    {
        var tipo = _estado.ParametrosCombate.TipoSazonal;
        if (tipo is null)
            return null;
        var tipos = DicasTipo.TiposDoPokemon(ativo, _especies)?.Defesa ?? [];
        long? fim = _estado.FimDiaSazonal is double f ? (long)f : null;
        var mudanca = DiaSazonal.Mudanca(_sessoes.Values.ToList(), tipo, fim);
        return new ModeloSazonal(tipo, fim, tipos.Contains(tipo), mudanca, mudanca is null ? null : DiaSazonal.EfeitoNoAtivo(tipos, mudanca), _cacheDoTipo);
    }

    private static ModeloFarm MontarFarm(Jogador j)
    {
        var receptores = XpShare.ReceptoresXp(j.ActiveId, j.Casas, j.Pokemons);
        return new ModeloFarm(
            j.Bicicleta,
            Bicicleta.FatorBike(j.Bicicleta),
            receptores.Count(r => r.Fonte == "casa"),
            receptores.Count(r => r.Fonte == "item"),
            XpShare.FatorXpTime(receptores) - 1);
    }
}
