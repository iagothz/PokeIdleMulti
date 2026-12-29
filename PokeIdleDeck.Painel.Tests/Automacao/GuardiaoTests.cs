using PokeIdleDeck.Painel.Automacao;
using PokeIdleDeck.Painel.Protocolo;

namespace PokeIdleDeck.Painel.Tests.Automacao;

public class GuardiaoTests
{
    private bool _conectado = true;
    private bool _naTorre;

    private Guardiao Novo() => new(() => _conectado, () => _naTorre);

    private static Comando Hunt => Comando.HuntSelect("a")!;

    [Fact]
    public void Leitura_sai_sempre()
    {
        _conectado = false;
        _naTorre = true;
        Assert.True(Novo().Avaliar(Comando.TopCatchPedir(), "top-catch").Liberado);
    }

    [Fact]
    public void Clique_do_usuario_so_para_sem_conexao_ou_na_torre()
    {
        var g = Novo();
        Assert.Equal(DecisaoGuardiao.Livre, g.Avaliar(Hunt, OrigensAutomacao.Usuario));
        _naTorre = true;
        Assert.Equal((RazaoBloqueio.NaTorre, "na Torre"), (g.Avaliar(Hunt, OrigensAutomacao.Usuario).Razao!.Value, g.Avaliar(Hunt, OrigensAutomacao.Usuario).Motivo));
        _conectado = false;
        Assert.Equal((RazaoBloqueio.SemConexao, "sem conexão"), (g.Avaliar(Hunt, OrigensAutomacao.Usuario).Razao!.Value, g.Avaliar(Hunt, OrigensAutomacao.Usuario).Motivo));
    }

    [Theory]
    [InlineData("viagem")]
    [InlineData("rotacao")]
    [InlineData("farm")]
    [InlineData("top-catch")]
    [InlineData("melhor-ativo")]
    [InlineData("passe")]
    [InlineData("prey")]
    [InlineData("mercado-compra")]
    [InlineData("caidos")]
    [InlineData("torre")]
    [InlineData("")]
    public void Acao_que_nao_veio_de_um_clique_nunca_e_liberada(string origem)
    {
        var d = Novo().Avaliar(Hunt, origem);
        Assert.False(d.Liberado);
        Assert.Equal((RazaoBloqueio.SemClique, "só com o seu clique"), (d.Razao!.Value, d.Motivo));
    }
}
