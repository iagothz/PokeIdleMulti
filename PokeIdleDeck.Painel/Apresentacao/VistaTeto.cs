using PokeIdleDeck.Painel.Dominio;

namespace PokeIdleDeck.Painel.Apresentacao;

public static class VistaTeto
{
    public static string? Depot(LadoTeto l) => Texto("Depot", l, "a captura parou");

    public static string? Colecao(LadoTeto l) => Texto("Coleção", l, "o Mercado não entrega pokémon");

    public static string? Aviso(TetoPokemon? t)
    {
        if (t is null)
            return null;
        var linhas = new[] { Depot(t.Depot), Colecao(t.Colecao) }.OfType<string>().ToList();
        return linhas.Count > 0 ? string.Join("\n", linhas) : null;
    }

    public static bool Cheio(TetoPokemon? t) => t is not null && (t.Depot.Nivel == NivelTeto.Cheio || t.Colecao.Nivel == NivelTeto.Cheio);

    public static string? Resumo(TetoPokemon? t) => t is null ? null : $"Depot {Conta(t.Depot)} · Coleção {Conta(t.Colecao)}";

    private static string Conta(LadoTeto l) => $"{Formatar.Numero(l.N)} / {Formatar.Numero(l.Max)}";

    private static string? Texto(string nome, LadoTeto l, string efeito) => l.Nivel switch
    {
        NivelTeto.Cheio => $"{nome} {(nome == "Depot" ? "cheio" : "cheia")} ({Conta(l)}): {efeito}",
        NivelTeto.Perto => $"{nome} quase {(nome == "Depot" ? "cheio" : "cheia")}: {Conta(l)}",
        _ => null,
    };
}
