using System.Text.Json;
using System.Text.Json.Nodes;
using PokeIdleDeck.Painel.Registro;

namespace PokeIdleDeck.Painel.Dominio;

public enum ResultadoAplicacao
{
    Welcome,
    Estado,
    Batalha,
    Ignorada,
}

public sealed record Jogador(
    string? Nick,
    double? Level,
    double? Gold,
    double? Xp,
    double? XpNivel,
    double? XpProximo,
    string? ActiveId,
    string? HuntSlug,
    bool NoCentro,
    bool NaTorre,
    IReadOnlyList<PokemonJogador> Pokemons,
    IReadOnlyDictionary<string, long> Itens,
    IReadOnlyDictionary<string, long> Bolas,
    IReadOnlySet<int> EspeciesCapturadas,
    AutomacaoJogo Automacao,
    bool Vip,
    IReadOnlyList<CasaJogo> Casas,
    Raridade? Bicicleta,
    int? OutlandTier,
    string? Compromisso = null,
    TetoPokemon? Teto = null);

public sealed record LojaBonus(double? VipAte, IReadOnlyDictionary<string, double> Boosts);

public sealed record EventoXp(double XpTreinadorPct, double XpPokemonPct, double Ate);

public sealed record BonusXp(double Tr, double Pk, IReadOnlyList<ParteBonusXp> Partes);

public sealed record BonusJogador(
    IReadOnlyList<TipoBoost> TiposBoost,
    LojaBonus Loja,
    double? GuildBonusPct,
    double? GuildBoostAte,
    double FarmEventoPct,
    EventoXp? Evento,
    BonusXp? BonusXp,
    long? AtrasadosAlvo,
    double? NivelTreinador);

public sealed class EstadoJogo(ILogPainel log)
{
    private static readonly HashSet<string> TiposSazonais = new()
    {
        "NORMAL", "FIRE", "WATER", "GRASS", "ELECTRIC", "ICE", "FIGHTING", "POISON", "GROUND",
        "FLYING", "PSYCHIC", "BUG", "ROCK", "GHOST", "DRAGON", "DARK", "STEEL", "FAIRY",
    };

    private readonly MescladorEstado _mesclador = new();
    private JsonObject _bruto = new();
    private IReadOnlyList<Hunt> _hunts = Array.Empty<Hunt>();
    private IReadOnlyDictionary<string, IReadOnlyDictionary<string, double>> _tabelaTipos = new Dictionary<string, IReadOnlyDictionary<string, double>>();
    private IReadOnlyDictionary<long, Bola> _bolas = new Dictionary<long, Bola>();
    private IReadOnlyDictionary<long, Item> _itensJogo = new Dictionary<long, Item>();
    private IReadOnlyList<TipoBoost> _tiposBoost = Array.Empty<TipoBoost>();
    private ParametrosCombate _parametrosCombate = ParametrosCombate.Padrao;
    private Jogador? _jogadorCache;

    public event Action<ResultadoAplicacao>? Alterado;

    public bool RecebeuWelcome { get; private set; }

    public IReadOnlyList<Hunt> Hunts => _hunts;

    public JsonNode? TopCatchBruto => _bruto["topCatch"];

    public EstadoPasse? Passe(long agoraDoJogo) => _bruto.Count == 0 ? null : PasseBatalha.Calcular(_bruto["passe"], agoraDoJogo);

    public PreyDoDia? Prey(long agoraDoJogo) => _bruto.Count == 0 ? null : PreyDoDia.Ler(_bruto["automation"], agoraDoJogo);

    public JsonNode? PokedexBruto => _bruto["pokedex"];

    public IReadOnlyDictionary<string, IReadOnlyDictionary<string, double>> TabelaTipos => _tabelaTipos;

    public IReadOnlyDictionary<long, Bola> Bolas => _bolas;

    public IReadOnlyDictionary<long, Item> ItensJogo => _itensJogo;

    public ParametrosCaptura Captura { get; private set; } = ParametrosCaptura.Padrao;

    public ParametrosDrops Drops { get; private set; } = ParametrosDrops.Padrao;

    public double? ChanceShiny { get; private set; }

    public ParametrosCombate ParametrosCombate
    {
        get
        {
            var sazonal = Json.Texto(Json.Campo(_bruto["diaSazonal"] as JsonObject, "tipo"));
            var tipoSazonal = sazonal is not null && TiposSazonais.Contains(sazonal.ToUpperInvariant()) ? sazonal.ToUpperInvariant() : null;
            var nivel = Json.CoagirCampo(_bruto, "level");
            var mediana = _bruto["loja"] is JsonObject loja ? Json.CoagirCampo(loja, "medianaServidor") : double.NaN;
            return _parametrosCombate with
            {
                TipoSazonal = tipoSazonal,
                EscudoSazonal = double.IsFinite(mediana) && mediana > 1 && double.IsFinite(nivel) && nivel < mediana,
            };
        }
    }

    public double? FimDiaSazonal
    {
        get
        {
            var fim = _bruto["diaSazonal"] is JsonObject d ? Json.CoagirCampo(d, "fim") : double.NaN;
            return double.IsFinite(fim) && fim > 0 ? fim : null;
        }
    }

    public Hunt? HuntPorSlug(string? slug) => string.IsNullOrEmpty(slug) ? null : _hunts.FirstOrDefault(h => h.Slug == slug);

    public ResultadoAplicacao AplicarMensagem(JsonNode? msg)
    {
        var t = Json.Texto(Json.Campo(msg as JsonObject, "t"));
        switch (t)
        {
            case "welcome":
                AplicarWelcome((JsonObject)msg!);
                return ResultadoAplicacao.Welcome;
            case "estado":
                if (msg!["estado"] is not JsonObject estado)
                {
                    log.Warn("Mensagem \"estado\" fora do formato esperado");
                    return ResultadoAplicacao.Ignorada;
                }
                _bruto = _mesclador.Mesclar(estado) ?? new JsonObject();
                _jogadorCache = null;
                Notificar(ResultadoAplicacao.Estado);
                return ResultadoAplicacao.Estado;
            case "batalha":
                if (msg!["ev"] is not JsonArray eventos)
                    return ResultadoAplicacao.Ignorada;
                AplicarAutoVenda(eventos);
                return ResultadoAplicacao.Batalha;
            default:
                return ResultadoAplicacao.Ignorada;
        }
    }

    private void AplicarAutoVenda(JsonArray eventos)
    {
        var evento = eventos.OfType<JsonObject>().LastOrDefault(e => Json.Texto(e["k"]) == "autoVendaDepot");
        if (evento is null || _bruto["automation"] is not JsonObject atual)
            return;
        var automation = atual.DeepClone().AsObject();
        automation["autoVendaDepot"] = Json.Booleano(evento["ativo"]) == true;
        _bruto = _mesclador.Mesclar(new JsonObject { ["automation"] = automation }) ?? _bruto;
        _jogadorCache = null;
        Notificar(ResultadoAplicacao.Estado);
    }

    private void AplicarWelcome(JsonObject w)
    {
        _bruto = _mesclador.Mesclar(w["estado"] as JsonObject) ?? new JsonObject();
        var hunts = new List<Hunt>();
        var invalidas = 0;
        if (w["hunts"] is JsonArray listaHunts)
            foreach (var h in listaHunts)
            {
                if (Esquemas.LerHunt(h) is { } hunt)
                    hunts.Add(hunt);
                else
                    invalidas++;
            }
        _hunts = hunts;
        _tabelaTipos = Esquemas.LerTabelaTipos(w["tabelaTipos"]);
        _bolas = Lista(w["catalogoBolas"], Esquemas.LerBola).GroupBy(b => b.Id).ToDictionary(g => g.Key, g => g.Last());
        _itensJogo = Lista(w["itensNossos"], Esquemas.LerItem).GroupBy(i => i.Id).ToDictionary(g => g.Key, g => g.Last());
        _tiposBoost = Lista(w["tiposBoost"], Esquemas.LerTipoBoost);
        _parametrosCombate = ParametrosCombate.Padrao with
        {
            AmpliacaoHunt = Esquemas.Opcional(w, "ampliacaoHunt", d => d > 0) ?? ParametrosCombate.Padrao.AmpliacaoHunt,
            MultHpSelvagem = Esquemas.Opcional(w, "multHpSelvagem", d => d > 0) ?? ParametrosCombate.Padrao.MultHpSelvagem,
            MultDanoSelvagem = Esquemas.Opcional(w, "multDanoSelvagem", d => d > 0) ?? ParametrosCombate.Padrao.MultDanoSelvagem,
        };
        Captura = LerCaptura(w["captura"]) ?? ParametrosCaptura.Padrao;
        ChanceShiny = Esquemas.Opcional(w, "chanceShiny", d => d >= 0 && d <= 1);
        Drops = Dominio.Drops.LerParametros(w);
        RecebeuWelcome = true;
        _jogadorCache = null;
        if (invalidas > 0)
            log.Warn("Hunts ignoradas por formato inesperado", new Dictionary<string, object?> { ["invalidos"] = invalidas });
        log.Info("Welcome capturado", new Dictionary<string, object?>
        {
            ["hunts"] = _hunts.Count,
            ["tiposNaTabela"] = _tabelaTipos.Count,
            ["bolas"] = _bolas.Count,
        });
        Notificar(ResultadoAplicacao.Welcome);
    }

    private static ParametrosCaptura? LerCaptura(JsonNode? no)
    {
        if (no is not JsonObject o)
            return null;
        var b = Json.CoagirCampo(o, "base");
        var p = Json.CoagirCampo(o, "piso");
        var t = Json.CoagirCampo(o, "teto");
        var r = Json.CoagirCampo(o, "raridadeDiv");
        if (!(double.IsFinite(b) && b > 0 && double.IsFinite(p) && p >= 0 && double.IsFinite(t) && t > 0))
            return null;
        return new ParametrosCaptura(b, p, t, double.IsFinite(r) && r > 0 ? r : 17);
    }

    private static List<T> Lista<T>(JsonNode? no, Func<JsonNode?, T?> ler) where T : class =>
        Json.Lista(no).Select(ler).OfType<T>().ToList();

    public Jogador? Jogador()
    {
        if (_jogadorCache is not null)
            return _jogadorCache;
        if (_bruto.Count == 0)
            return null;
        var b = _bruto;
        var activeId = Json.Tipo(b["activeId"]) is JsonValueKind.Number or JsonValueKind.String ? IdJogo.Ler(b["activeId"])!.Value.Texto : null;
        var pokemons = b["pokemons"] is JsonArray pa ? pa.Select(Esquemas.LerPokemon).OfType<PokemonJogador>().ToList() : new List<PokemonJogador>();
        var vip = b["loja"] is JsonObject loja && Json.Booleano(loja["vip"]) == true;
        var outland = Esquemas.Opcional(b, "outlandTier", d => Json.Inteiro(d) && d > 0);
        _jogadorCache = new Jogador(
            Esquemas.TextoOpcional(b, "nick"),
            Esquemas.Opcional(b, "level"),
            Esquemas.Opcional(b, "gold"),
            Esquemas.Opcional(b, "xp"),
            Esquemas.Opcional(b, "xpNivel"),
            Esquemas.Opcional(b, "xpProximo"),
            activeId,
            Esquemas.TextoOpcional(b, "huntSlug"),
            Json.Booleano(b["noCentro"]) ?? false,
            b["torre"] is JsonObject,
            pokemons,
            Esquemas.LerQuantidades(b["items"]),
            Esquemas.LerQuantidades(b["balls"]),
            Esquemas.LerEspeciesCapturadas(b["pokedex"]),
            Esquemas.LerAutomacao(b["automation"]),
            vip,
            CasasBikes.LerCasas(b["casa"]),
            CasasBikes.LerBicicleta(b["bicicleta"]),
            outland is double o ? (int)o : null,
            LerCompromisso(b),
            TetoPokemon.Ler(b));
        return _jogadorCache;
    }

    private static string? LerCompromisso(JsonObject b)
    {
        if (Esquemas.Verdadeiro(Json.Campo(b["safari"], "dentro")))
            return "você está no Safari";
        if (Esquemas.Verdadeiro(Json.Campo(b["boss"], "arena")))
            return "luta de boss em andamento";
        if (Esquemas.Verdadeiro(b["mistico"]))
            return "luta mística em andamento";
        return Esquemas.Verdadeiro(Json.Campo(b["casa"], "dentro")) ? "você está em casa" : null;
    }

    public BonusJogador Bonus(long agoraMs)
    {
        var b = _bruto;
        var loja = b["loja"] as JsonObject;
        var guild = b["guild"] as JsonObject;
        var evento = b["evento"] as JsonObject;
        double Evento(string k) => Json.CoagirCampo(evento, k) is var d && double.IsFinite(d) ? d : 0;
        var farmEventoPct = evento is not null && Evento("terminaEm") > agoraMs ? Math.Max(0, Evento("farmPct")) : 0;
        EventoXp? xpEvento = evento is not null && (Evento("xpTreinadorPct") > 0 || Evento("xpPokemonPct") > 0)
            ? new EventoXp(Math.Max(0, Evento("xpTreinadorPct")), Math.Max(0, Evento("xpPokemonPct")), Evento("terminaEm"))
            : null;
        BonusXp? bonusXp = null;
        if (b["bonusXp"] is JsonObject bx && Esquemas.Opcional(bx, "tr", d => d > 0) is double tr && Esquemas.Opcional(bx, "pk", d => d > 0) is double pk && bx["partes"] is JsonArray partes)
            bonusXp = new BonusXp(tr, pk, Lista(partes, Esquemas.LerParteBonusXp));
        long? atrasados = loja?["atrasados"] is JsonObject at && Esquemas.Opcional(at, "alvo", d => Json.Inteiro(d) && d > 0) is double alvo ? (long)alvo : null;
        return new BonusJogador(
            _tiposBoost,
            new LojaBonus(Esquemas.Opcional(loja, "vipAte"), LerInstantes(loja?["boosts"])),
            Esquemas.Opcional(b, "guildBonusPct"),
            Esquemas.Opcional(guild, "boostAte"),
            farmEventoPct,
            xpEvento,
            bonusXp,
            atrasados,
            Esquemas.Opcional(b, "level", d => d > 0));
    }

    private static IReadOnlyDictionary<string, double> LerInstantes(JsonNode? bruto)
    {
        var saida = new Dictionary<string, double>();
        if (bruto is not JsonObject o)
            return saida;
        foreach (var (chave, valor) in o)
        {
            var n = Json.Coagir(valor);
            if (Json.Tipo(valor) is not (JsonValueKind.True or JsonValueKind.False) && double.IsFinite(n))
                saida[chave] = n;
        }
        return saida;
    }

    public PokemonJogador? PokemonAtivo()
    {
        var j = Jogador();
        if (j is null)
            return null;
        return j.Pokemons.FirstOrDefault(p => p.Id.Texto == j.ActiveId) ?? j.Pokemons.FirstOrDefault();
    }

    private void Notificar(ResultadoAplicacao resultado)
    {
        if (Alterado is null)
            return;
        foreach (var ouvinte in Alterado.GetInvocationList().Cast<Action<ResultadoAplicacao>>())
        {
            try
            {
                ouvinte(resultado);
            }
            catch (Exception erro)
            {
                log.Error("Ouvinte do estado falhou", new Dictionary<string, object?> { ["erro"] = erro.Message }, erro);
            }
        }
    }
}
