using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using PokeIdleDeck.Painel.Analise;
using PokeIdleDeck.Painel.Configuracao;
using PokeIdleDeck.Painel.Dominio;
using PokeIdleDeck.Painel.Dominio.Sessao;
using PokeIdleDeck.Painel.Persistencia;
using PokeIdleDeck.Painel.Registro;

namespace PokeIdleDeck.Painel.Conta;

public sealed class AplicacaoConta
{
    public const string ChaveMetas = "painel.metas";
    private const long DiaMs = 86_400_000;

    private readonly ILogPainel _log;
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

    public AplicacaoConta(ILogPainel log, ConfigPainel config, Func<long> agora)
    {
        _log = log.ComModulo("aplicacao");
        _logEstado = log.ComModulo("estado");
        _agora = agora;
        _estado = NovoEstado();
        _rastreador = new RastreadorSessao(
            new OpcoesRastreador(config.PausaMaximaMs, config.SessaoMinimaMs, agora, SalvarSessao, slug => _estado.HuntPorSlug(slug)?.Nome),
            log.ComModulo("sessao"));
    }

    public EstadoJogo Estado => _estado;

    public RastreadorSessao Rastreador => _rastreador;

    internal IReadOnlyCollection<Sessao> Sessoes => _sessoes.Values;

    public void DefinirCatalogos(CatalogoEspecies? especies, CatalogoItens? itens)
    {
        _especies = especies ?? new CatalogoEspecies();
        _itens = itens ?? new CatalogoItens();
    }

    public void UsarRepositorio(RepositorioSessoes? repositorio)
    {
        _repositorio = repositorio;
        _sessoes.Clear();
        _diaCarimbado = null;
        _metaTreinador = null;
        if (repositorio is not null)
            CarregarHistorico(repositorio);
    }

    public ResultadoAplicacao Receber(JsonNode? dados, long recebidoEm)
    {
        _ultimaMensagemEm = recebidoEm;
        if (TrazEstadoCheio(dados))
            _aguardandoEstadoCheio = false;
        var resultado = _estado.AplicarMensagem(dados);
        if (resultado == ResultadoAplicacao.Batalha && dados?["ev"] is JsonArray ev)
        {
            _rastreador.ProcessarEventos(ev.ToList(), recebidoEm);
            RegistrarPokemonAtivo();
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
    }

    private static bool TrazEstadoCheio(JsonNode? dados)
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

    public ModeloConta Modelo()
    {
        var jogador = _estado.Jogador();
        var ativo = _estado.PokemonAtivo();
        var atual = _rastreador.SessaoAoVivo(_agora());
        var precos = Precos();
        ModeloSessao? sessao = null;
        var ritmoTreinador = new RitmoXp(0, [FaixaBonus.Neutra], QuemGanhaXp.XpTreinador);
        if (atual is not null)
        {
            var taxas = Taxas.De(atual, precos);
            var hunt = _estado.HuntPorSlug(atual.HuntSlug);
            var (treinador, pokemon) = RitmosDeXp(hunt, taxas);
            if (taxas.MsAtivo >= ModeloConta.AmostraRitmoMs)
                ritmoTreinador = treinador;
            sessao = MontarSessao(atual, taxas, hunt, jogador, ativo, precos, treinador, pokemon);
        }

        var meta = MetaDoTreinador(jogador, ritmoTreinador);
        var medindo = sessao is not null && sessao.Taxas.MsAtivo < ModeloConta.AmostraFaixaMs;
        var resumo = new ResumoFaixa(
            medindo,
            sessao?.Taxas.XpPokemonH,
            sessao?.Taxas.LucroRealH,
            sessao?.Autonomia.Limitante?.MsRestante,
            meta);
        return new ModeloConta(
            sessao,
            MontarSazonal(ativo),
            jogador is null ? null : MontarFarm(jogador),
            meta,
            resumo,
            _sessoes.Count,
            _rastreador.EventosInvalidos,
            _avisos.ToList());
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
        CarimbarDiaSazonal();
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
                ["qualidade"] = pk.Quality,
                ["golpes"] = _especies.Obter(pk.SpeciesId)?.Golpes.Count ?? 0,
            });
        _rastreador.RegistrarPokemon(new PokemonDaSessao(id, pk.SpeciesId, pk.Level));
        _rastreador.RegistrarFicha(FichaDe(pk));
    }

    private static Dictionary<string, double>? DeStats(Stats? s)
    {
        if (s is null)
            return null;
        var d = new Dictionary<string, double>();
        void Por(string k, double? v)
        {
            if (v is double x)
                d[k] = x;
        }
        Por("hp", s.Hp);
        Por("atk", s.Atk);
        Por("def", s.Def);
        Por("spAtk", s.SpAtk);
        Por("spDef", s.SpDef);
        Por("speed", s.Speed);
        return d;
    }

    private static FichaCombate FichaDe(PokemonJogador pk) => new()
    {
        Id = pk.Id.Texto,
        SpeciesId = pk.SpeciesId,
        Level = pk.Level,
        Ivs = DeStats(pk.Ivs),
        Quality = pk.Quality,
        Potencia = pk.Potencia,
        Shiny = pk.Shiny,
        Refino = DeStats(pk.Refino),
        Stats = DeStats(pk.Stats),
        MaxHp = pk.MaxHp,
        TmElemental = pk.TmElemental,
        TmFisico = pk.TmFisico,
        TmAoe = pk.TmAoe,
    };

    private void SalvarSessao(Sessao s)
    {
        _sessoes[s.Id] = s;
        if (!s.Aberta)
            _log.Info("Sessão encerrada", new Dictionary<string, object?>
            {
                ["id"] = s.Id,
                ["hunt"] = s.HuntSlug,
                ["msAtivo"] = s.MsAtivo,
                ["abates"] = s.Abates,
            });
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

    private (RitmoXp Treinador, RitmoXp Pokemon) RitmosDeXp(Hunt? hunt, Taxas taxas)
    {
        var agora = _agora();
        var faixas = Multiplicadores.FaixasDeBonus(EntradaMultiplicadores.De(_estado.Bonus(agora), agora));
        var xpBasePorAbate = hunt is null ? 0 : FormulasJogo.XpDoNivel(hunt.Nivel);
        var xpHBase = taxas.AbatesH > 0 ? taxas.AbatesH * xpBasePorAbate : 0;
        RitmoXp Ritmo(QuemGanhaXp quem, double medido) =>
            xpHBase > 0 ? new RitmoXp(xpHBase, faixas, quem) : new RitmoXp(Math.Max(0, medido), [FaixaBonus.Neutra], quem);
        return (Ritmo(QuemGanhaXp.XpTreinador, taxas.XpTreinadorH), Ritmo(QuemGanhaXp.XpPokemon, taxas.XpPokemonH));
    }

    private ModeloSessao MontarSessao(Sessao atual, Taxas taxas, Hunt? hunt, Jogador? jogador, PokemonJogador? ativo, Precos precos, RitmoXp treinador, RitmoXp pokemon)
    {
        var tabela = _estado.TabelaTipos;
        var tipo = hunt is null ? null : DicasTipo.AvaliarHunt(hunt, DicasTipo.TiposDoPokemon(ativo, _especies), _especies, tabela);
        var sugestao = hunt is null ? null : DicasTipo.MelhorDoTime(hunt, jogador?.Pokemons ?? [], _especies, tabela);
        var pontuacaoAtivo = tipo is not null && ativo is not null && hunt is not null ? DicasTipo.PontuarParaHunt(tipo, ativo.Level, hunt) ?? 0 : 0;
        var sugerido = sugestao is not null && ativo is not null && hunt is not null && sugestao.Pokemon.Id.Texto != ativo.Id.Texto && sugestao.Pontuacao > pontuacaoAtivo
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
            new ReferenciaHunt(HistoricoDaHunt(atual, precos)),
            atual.Fases,
            atual.GolpesDados,
            atual.DanoCausado,
            sugerido,
            ativo);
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
        return new ModeloSazonal(tipo, _estado.FimDiaSazonal is double f ? (long)f : null, tipos.Contains(tipo));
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
