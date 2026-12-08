using PokeIdleDeck.Painel.Protocolo;

namespace PokeIdleDeck.Painel.Tests.Protocolo;

public class MensagemPaginaTests
{
    [Fact]
    public void Le_mensagem_com_prefixo_tipo_e_horario()
    {
        var m = MensagemPagina.Ler("""painel:{"tipo":"mensagem","recebidoEm":5,"dados":{"t":"estado"}}""");
        Assert.NotNull(m);
        Assert.Equal(TipoMensagemPagina.Mensagem, m!.Tipo);
        Assert.Equal(5, m.RecebidoEm);
        Assert.Equal("estado", m.Dados.GetProperty("t").GetString());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("F11")]
    [InlineData("painel:{")]
    [InlineData("""painel:{"tipo":"x","recebidoEm":1}""")]
    [InlineData("""painel:{"tipo":"mensagem"}""")]
    [InlineData("""painel:{"tipo":"mensagem","recebidoEm":"1"}""")]
    public void Recusa_o_que_nao_e_do_painel(string? bruto) => Assert.Null(MensagemPagina.Ler(bruto));

    [Fact]
    public void Le_o_resultado_de_comando()
    {
        var m = MensagemPagina.Ler("""painel:{"tipo":"resultadoComando","recebidoEm":1,"dados":{"id":3,"t":"shop.buy","enviado":false,"motivo":"sem-conexao"}}""")!;
        var r = ResultadoComando.Ler(m.Dados)!;
        Assert.Equal(new ResultadoComando(3, "shop.buy", false, MotivoRecusa.SemConexao), r);
    }
}
