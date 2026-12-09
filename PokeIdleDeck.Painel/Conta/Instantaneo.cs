namespace PokeIdleDeck.Painel.Conta;

public sealed record Instantaneo(
    int Conta,
    bool Conectado,
    string? Nick,
    string? HuntSlug,
    string? HuntNome,
    int? Level,
    long? Gold,
    DateTimeOffset? UltimaMensagemEm,
    long Descartadas,
    long Processadas,
    ModeloConta? Modelo = null);
