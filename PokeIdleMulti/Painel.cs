namespace PokeIdleMulti;

internal static class PainelScript
{
    public static string Script { get; } = Ler();

    private static string Ler()
    {
        using var stream = typeof(PainelScript).Assembly.GetManifestResourceStream("painel.js")!;
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
