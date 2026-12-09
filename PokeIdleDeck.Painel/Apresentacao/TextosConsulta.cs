namespace PokeIdleDeck.Painel.Apresentacao;

public static class TextosConsulta
{
    public const string Carregando = "Carregando…";
    public const string Falha = "Não consegui carregar esta aba. Tento de novo na próxima atualização; o detalhe ficou no log.";

    public static string? Aviso(bool logado, bool respondeu, bool falhou) => falhou ? Falha : logado && !respondeu ? Carregando : null;
}
