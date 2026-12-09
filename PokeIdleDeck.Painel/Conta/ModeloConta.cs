using PokeIdleDeck.Painel.Analise;
using PokeIdleDeck.Painel.Dominio;
using PokeIdleDeck.Painel.Dominio.Sessao;

namespace PokeIdleDeck.Painel.Conta;

public sealed record ItemConsumido(string Nome, int Qtd, double Custo);

public sealed record ItemDrop(string Nome, long Qtd, double? ACadaAbates);

public sealed record ValoresHunt(double Xp, double Lucro, double Gold, double Abates);

public sealed record ReferenciaHunt(ValoresHunt? Historico);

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

public sealed record ModeloSazonal(string Tipo, long? Fim, bool AtivoDoTipo);

public sealed record ModeloFarm(Raridade? Bicicleta, double FatorBike, int Postos, int ComItem, double PctXpShare);

public sealed record MetaResumo(int Nivel, double? MsAte, bool Definida);

public sealed record ResumoFaixa(bool Medindo, double? XpPokemonH, double? LucroRealH, double? AutonomiaMs, MetaResumo? Meta);

public sealed record ModeloConta(
    ModeloSessao? Sessao,
    ModeloSazonal? Sazonal,
    ModeloFarm? Farm,
    MetaResumo? Meta,
    ResumoFaixa Resumo,
    int SessoesSalvas,
    int EventosInvalidos,
    IReadOnlyList<string> Avisos)
{
    public const long AmostraFaixaMs = 120_000;

    public const long AmostraRitmoMs = 300_000;
}
