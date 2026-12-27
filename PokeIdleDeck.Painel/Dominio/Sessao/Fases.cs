namespace PokeIdleDeck.Painel.Dominio.Sessao;

public sealed record Fases(long LutaMs, long DeslocamentoMs, long EsperaMs, int Ondas)
{
    public static readonly Fases Zeradas = new(0, 0, 0, 0);

    public Fases Menos(Fases b) => new(LutaMs - b.LutaMs, DeslocamentoMs - b.DeslocamentoMs, EsperaMs - b.EsperaMs, Ondas - b.Ondas);
}

public sealed record EventoDeFase(string K, string? Por = null, string? Quem = null);
