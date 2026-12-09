namespace PokeIdleDeck.Painel.Analise;

public sealed record ContadoresDano(int GolpesRecebidos, int GolpesSuperEfetivos, double DanoRecebido);

public sealed record AvaliacaoDano(int Golpes, double FracaoSuperEfetivos, double DanoMedio, bool Suficiente, bool Perigo);

public static class DanoRecebido
{
    public const int AmostraMinimaGolpes = 20;
    public const double FracaoPerigo = 0.3;

    public static AvaliacaoDano Avaliar(ContadoresDano c)
    {
        var golpes = c.GolpesRecebidos;
        var fracao = golpes > 0 ? (double)c.GolpesSuperEfetivos / golpes : 0;
        var suficiente = golpes >= AmostraMinimaGolpes;
        return new AvaliacaoDano(golpes, fracao, golpes > 0 ? c.DanoRecebido / golpes : 0, suficiente, suficiente && fracao >= FracaoPerigo);
    }
}
