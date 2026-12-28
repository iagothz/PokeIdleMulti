using PokeIdleDeck.Painel.Analise;
using PokeIdleDeck.Painel.Dominio;
using PokeIdleDeck.Painel.Dominio.Sessao;

namespace PokeIdleDeck.Painel.Conta;

public sealed record ItemConsumido(string Nome, int Qtd, double Custo);

public sealed record ItemDrop(string Nome, long Qtd, double? ACadaAbates);

public sealed record ValoresHunt(double Xp, double Lucro, double Gold, double Abates);

public sealed record OutrasHunts(IReadOnlyList<double> Xp, IReadOnlyList<double> Lucro, IReadOnlyList<double> Gold, IReadOnlyList<double> Abates)
{
    public static OutrasHunts Vazias { get; } = new([], [], [], []);
}

public sealed record ReferenciaHunt(OutrasHunts Outras, ValoresHunt? Historico);

public sealed record MetasSessao(PrevisaoNivel? Treinador, PrevisaoNivel? Pokemon);

public sealed record ModeloSessao(
    string HuntSlug,
    string HuntNome,
    Taxas Taxas,
    int Abates,
    int Capturas,
    int Fugas,
    int Desmaios,
    double XpPerdido,
    MetasSessao Metas,
    IReadOnlyList<ItemConsumido> Consumidos,
    IReadOnlyList<ItemDrop> Drops,
    Autonomia Autonomia,
    AvaliacaoTipo? Tipo,
    AvaliacaoDano Dano,
    ReferenciaHunt Referencia,
    Fases Fases,
    int GolpesDados,
    double DanoCausado,
    PokemonJogador? Sugestao,
    PokemonJogador? Ativo);

public sealed record DoTipoDoDia(PokemonJogador Pokemon, string HuntSlug, string HuntNome, double XpH, double? AtivoXpH, string? AtivoHuntNome);

public sealed record ModeloSazonal(string Tipo, long? Fim, bool AtivoDoTipo, MudancaSazonal? Mudanca = null, EfeitoSazonal? EfeitoAtivo = null, DoTipoDoDia? DoTipo = null);

public sealed record ModeloFarm(Raridade? Bicicleta, double FatorBike, int Postos, int ComItem, double PctXpShare);

public sealed record AnaliseTime(string HuntSlug, string HuntNome, double HuntNivel, string? AtivoId, IReadOnlyList<AnaliseDoPokemon> Linhas, Calibracao? Calibracao);

public sealed record ModeloDrops(TierOutland? Tier, IReadOnlyList<TierOutland> Tiers, double? NivelTreinador, IReadOnlyList<LinhaMapaHunt> Linhas, IReadOnlyList<BossCatalogo> Bosses, IReadOnlyList<ItemDoMapa> Itens, LimitesDoDia? Limites = null, long ZeraEmMs = 0, double BonusLootPct = 0);

public sealed record MetaResumo(int Nivel, double? MsAte, bool Definida);

public sealed record ResumoFaixa(bool Medindo, double? XpPokemonH, double? LucroRealH, double? AutonomiaMs, MetaResumo? Meta, RecomendacaoHunt? MelhorHunt = null);

public sealed record DiagnosticoConta(bool LoginCapturado, int Especies, string? ArquivoBanco);

public sealed record ModeloConta(
    ModeloSessao? Sessao,
    ModeloSazonal? Sazonal,
    ModeloFarm? Farm,
    MetaResumo? Meta,
    ResumoFaixa Resumo,
    int SessoesSalvas,
    int EventosInvalidos,
    IReadOnlyList<string> Avisos,
    ResultadoRanking? Ranking = null,
    double? NivelTreinador = null,
    RecomendacaoHunt? Recomendacao = null,
    MudancaSazonal? AvisoSazonal = null,
    string? HuntAtual = null,
    bool TemAtivo = false)
{
    public Automacao.ModeloAutomacao? Automacao { get; init; }

    public ModeloTopCatch? TopCatch { get; init; }

    public ModeloShinies? Shinies { get; init; }

    public Automacao.PreferenciasAutomacao? PreferenciasAutomacao { get; init; }

    public string? Nick { get; init; }

    public Dominio.TetoPokemon? Teto { get; init; }

    public ModeloProgresso? Progresso { get; init; }

    public AnaliseTime? Time { get; init; }

    public Mercado.ModeloMercado? Mercado { get; init; }

    public EstadoBackup? Backup { get; init; }

    public EstadoImportacaoExtensao? Importacao { get; init; }

    public DiagnosticoConta? Diagnostico { get; init; }

    public const long AmostraFaixaMs = 120_000;

    public const long AmostraRitmoMs = 300_000;
}
