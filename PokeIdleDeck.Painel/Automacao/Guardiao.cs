using PokeIdleDeck.Painel.Protocolo;

namespace PokeIdleDeck.Painel.Automacao;

public enum RazaoBloqueio
{
    SemClique,
    SemConexao,
    NaTorre,
}

public sealed record DecisaoGuardiao(bool Liberado, RazaoBloqueio? Razao, string? Motivo = null)
{
    public static DecisaoGuardiao Livre { get; } = new(true, null);
}

public static class OrigensAutomacao
{
    public const string Usuario = "usuario";
}

public sealed class Guardiao(Func<bool> conectado, Func<bool> naTorre)
{
    public DecisaoGuardiao Avaliar(Comando comando, string origem)
    {
        if (Comandos.DeLeitura.Contains(comando.T))
            return DecisaoGuardiao.Livre;
        if (origem != OrigensAutomacao.Usuario)
            return new(false, RazaoBloqueio.SemClique, "só com o seu clique");
        if (!conectado())
            return new(false, RazaoBloqueio.SemConexao, "sem conexão");
        return naTorre() ? new(false, RazaoBloqueio.NaTorre, "na Torre") : DecisaoGuardiao.Livre;
    }
}
