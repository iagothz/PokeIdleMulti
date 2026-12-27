using PokeIdleDeck.Painel.Registro;

namespace PokeIdleDeck.Painel.Tests;

public sealed class LogMemoria : ILogPainel
{
    private readonly object _trava = new();

    public List<(NivelLog Nivel, string Modulo, string Msg, IReadOnlyDictionary<string, object?>? Ctx)> Linhas { get; } = new();

    public void Registrar(NivelLog nivel, string modulo, string mensagem, IReadOnlyDictionary<string, object?>? contexto = null, Exception? erro = null)
    {
        lock (_trava)
            Linhas.Add((nivel, modulo, mensagem, contexto));
    }

    public ILogPainel ComModulo(string modulo) => new Modulo(this, modulo);

    public IReadOnlyList<string> Mensagens(NivelLog nivel)
    {
        lock (_trava)
            return Linhas.Where(l => l.Nivel == nivel).Select(l => l.Msg).ToList();
    }

    private sealed class Modulo(LogMemoria destino, string nome) : ILogPainel
    {
        public void Registrar(NivelLog nivel, string sub, string mensagem, IReadOnlyDictionary<string, object?>? contexto = null, Exception? erro = null) =>
            destino.Registrar(nivel, sub.Length == 0 ? nome : nome + "." + sub, mensagem, contexto, erro);

        public ILogPainel ComModulo(string sub) => new Modulo(destino, nome + "." + sub);
    }
}
