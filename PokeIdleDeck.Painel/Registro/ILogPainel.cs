namespace PokeIdleDeck.Painel.Registro;

public enum NivelLog
{
    Debug,
    Info,
    Warn,
    Error,
}

public interface ILogPainel
{
    void Registrar(NivelLog nivel, string modulo, string mensagem, IReadOnlyDictionary<string, object?>? contexto = null, Exception? erro = null);

    ILogPainel ComModulo(string modulo);
}

public static class LogPainelExtensoes
{
    public static void Debug(this ILogPainel log, string mensagem, IReadOnlyDictionary<string, object?>? contexto = null) =>
        log.Registrar(NivelLog.Debug, "", mensagem, contexto);

    public static void Info(this ILogPainel log, string mensagem, IReadOnlyDictionary<string, object?>? contexto = null) =>
        log.Registrar(NivelLog.Info, "", mensagem, contexto);

    public static void Warn(this ILogPainel log, string mensagem, IReadOnlyDictionary<string, object?>? contexto = null, Exception? erro = null) =>
        log.Registrar(NivelLog.Warn, "", mensagem, contexto, erro);

    public static void Error(this ILogPainel log, string mensagem, IReadOnlyDictionary<string, object?>? contexto = null, Exception? erro = null) =>
        log.Registrar(NivelLog.Error, "", mensagem, contexto, erro);
}

internal sealed class LogComModulo(ILogPainel destino, string modulo) : ILogPainel
{
    public void Registrar(NivelLog nivel, string sub, string mensagem, IReadOnlyDictionary<string, object?>? contexto = null, Exception? erro = null) =>
        destino.Registrar(nivel, Juntar(modulo, sub), mensagem, contexto, erro);

    public ILogPainel ComModulo(string sub) => new LogComModulo(destino, Juntar(modulo, sub));

    internal static string Juntar(string a, string b) => a.Length == 0 ? b : b.Length == 0 ? a : a + "." + b;
}
