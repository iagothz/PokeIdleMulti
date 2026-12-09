using PokeIdleDeck.Painel.Conta;

namespace PokeIdleDeck.Painel.Tests.Conta;

public sealed class ConsultaDaAbaTests
{
    private sealed class ConsultaPresa : IConsultaConta
    {
        public List<TaskCompletionSource<object?>> Pendentes { get; } = new();

        public async Task<T> Consultar<T>(Func<AplicacaoConta, T> consulta)
        {
            var tcs = new TaskCompletionSource<object?>();
            Pendentes.Add(tcs);
            return (T)(await tcs.Task)!;
        }
    }

    [Fact]
    public async Task Resultado_da_conta_anterior_nao_e_aplicado_e_a_nova_conta_e_consultada()
    {
        var a = new ConsultaPresa();
        var b = new ConsultaPresa();
        var aplicados = new List<string>();
        var c = new ConsultaDaAba<string>();
        c.Trocar(a);
        var pedido = c.Pedir(_ => "x", aplicados.Add, _ => { });
        c.Trocar(b);
        _ = c.Pedir(_ => "x", aplicados.Add, _ => { });
        a.Pendentes[0].SetResult("da conta A");
        await Task.Yield();
        Assert.Single(b.Pendentes);
        b.Pendentes[0].SetResult("da conta B");
        await pedido;
        Assert.Equal(["da conta B"], aplicados);
    }

    [Fact]
    public async Task Pedidos_durante_a_consulta_viram_uma_so_reconsulta_com_o_ultimo_pedido()
    {
        var a = new ConsultaPresa();
        var aplicados = new List<string>();
        var c = new ConsultaDaAba<string>();
        c.Trocar(a);
        var pedido = c.Pedir(_ => "1", aplicados.Add, _ => { });
        _ = c.Pedir(_ => "2", aplicados.Add, _ => { });
        _ = c.Pedir(_ => "3", aplicados.Add, _ => { });
        a.Pendentes[0].SetResult("primeiro");
        await Task.Yield();
        Assert.Equal(2, a.Pendentes.Count);
        a.Pendentes[1].SetResult("ultimo");
        await pedido;
        Assert.Equal(["primeiro", "ultimo"], aplicados);
    }

    [Fact]
    public async Task Falha_avisa_e_cancelamento_e_ignorado()
    {
        var a = new ConsultaPresa();
        var falhas = new List<Exception>();
        var c = new ConsultaDaAba<string>();
        c.Trocar(a);
        var pedido = c.Pedir(_ => "x", _ => Assert.Fail("não aplica"), falhas.Add);
        a.Pendentes[0].SetException(new InvalidOperationException("boom"));
        await pedido;
        pedido = c.Pedir(_ => "x", _ => Assert.Fail("não aplica"), falhas.Add);
        a.Pendentes[1].SetCanceled();
        await pedido;
        Assert.Single(falhas);
        Assert.False(c.EmAndamento);
    }

    [Fact]
    public async Task Sem_conta_nao_consulta()
    {
        var c = new ConsultaDaAba<string>();
        await c.Pedir(_ => "x", _ => Assert.Fail("não aplica"), _ => Assert.Fail("não falha"));
        Assert.False(c.EmAndamento);
    }

    [Fact]
    public async Task Sabe_se_ja_respondeu_e_se_a_ultima_falhou_e_zera_ao_trocar_de_conta()
    {
        var a = new ConsultaPresa();
        var c = new ConsultaDaAba<string>();
        c.Trocar(a);
        Assert.False(c.Respondeu);
        Assert.False(c.Falhou);
        var p1 = c.Pedir(_ => "x", _ => { }, _ => { });
        a.Pendentes[0].SetException(new InvalidOperationException("quebrou"));
        await p1;
        Assert.True(c.Falhou);
        Assert.False(c.Respondeu);
        var p2 = c.Pedir(_ => "x", _ => { }, _ => { });
        a.Pendentes[1].SetResult("ok");
        await p2;
        Assert.False(c.Falhou);
        Assert.True(c.Respondeu);
        c.Trocar(new ConsultaPresa());
        Assert.False(c.Respondeu);
        Assert.False(c.Falhou);
    }
}
