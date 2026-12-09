using PokeIdleDeck.Painel.Dominio;
using PokeIdleDeck.Painel.Protocolo;
using PokeIdleDeck.Painel.Registro;

namespace PokeIdleDeck.Painel.Automacao;

public interface IContextoAutomacao
{
    long Agora();

    Jogador? Jogador();

    bool Enviar(Comando? comando, string origem);

    ILogPainel Log { get; }

    bool UltimoEnvioSimulado => false;
}

internal static class Ctx
{
    public static IReadOnlyDictionary<string, object?> De(params (string Chave, object? Valor)[] campos) =>
        campos.ToDictionary(c => c.Chave, c => c.Valor);
}
