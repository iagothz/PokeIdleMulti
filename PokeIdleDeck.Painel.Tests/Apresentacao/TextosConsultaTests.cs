using PokeIdleDeck.Painel.Apresentacao;

namespace PokeIdleDeck.Painel.Tests.Apresentacao;

public class TextosConsultaTests
{
    [Theory]
    [InlineData(false, false, false, null)]
    [InlineData(true, false, false, TextosConsulta.Carregando)]
    [InlineData(true, true, false, null)]
    [InlineData(true, true, true, TextosConsulta.Falha)]
    [InlineData(true, false, true, TextosConsulta.Falha)]
    [InlineData(false, false, true, TextosConsulta.Falha)]
    public void Aviso_da_aba_segue_login_resposta_e_falha(bool logado, bool respondeu, bool falhou, string? esperado)
    {
        Assert.Equal(esperado, TextosConsulta.Aviso(logado, respondeu, falhou));
    }
}
