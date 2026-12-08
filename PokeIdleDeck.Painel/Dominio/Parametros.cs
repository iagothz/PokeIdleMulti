namespace PokeIdleDeck.Painel.Dominio;

public sealed record ParametrosCombate(
    double AmpliacaoHunt,
    double MultHpSelvagem,
    double MultDanoSelvagem,
    double MultDanoExtra,
    string? TipoSazonal,
    bool EscudoSazonal,
    double DeslocamentoPorAbateS,
    double EsperaPorOndaS)
{
    public static ParametrosCombate Padrao { get; } = new(1.5, 5, 1.8, 1, null, false, 2.6, 2.6);
}

public sealed record ParametrosCaptura(double Base, double Piso, double Teto, double RaridadeDiv)
{
    public static ParametrosCaptura Padrao { get; } = new(0.0075, 0.003, 0.1, 17);
}
