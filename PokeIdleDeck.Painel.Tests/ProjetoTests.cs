namespace PokeIdleDeck.Painel.Tests;

public class ProjetoTests
{
    [Fact]
    public void Biblioteca_do_painel_carrega() =>
        Assert.Equal("PokeIdleDeck.Painel", typeof(PokeIdleDeck.Painel.Marcador).Assembly.GetName().Name);
}
