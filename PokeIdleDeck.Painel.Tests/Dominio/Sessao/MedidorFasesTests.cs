using PokeIdleDeck.Painel.Dominio.Sessao;

namespace PokeIdleDeck.Painel.Tests.Dominio.Sessao;

public class MedidorFasesTests
{
    private static readonly EventoDeFase Spawn = new("spawn");
    private static readonly EventoDeFase Ataque = new("ataque", Por: "jogador");
    private static readonly EventoDeFase GolpeRecebido = new("ataque", Por: "selvagem");
    private static readonly EventoDeFase Morte = new("morte", Quem: "selvagem");

    [Fact]
    public void Separa_espera_de_onda_deslocamento_e_luta_pelo_horario_dos_eventos()
    {
        var m = new MedidorFases(60_000);
        m.Registrar(Spawn, 0);
        m.Registrar(Spawn, 0);
        m.Registrar(Ataque, 2_000);
        m.Registrar(GolpeRecebido, 2_500);
        m.Registrar(Ataque, 3_000);
        m.Registrar(Morte, 5_000);
        m.Registrar(Ataque, 6_500);
        m.Registrar(Morte, 8_000);
        m.Registrar(Spawn, 11_000);
        m.Registrar(Ataque, 12_000);
        Assert.Equal(new Fases(3_000 + 1_500, 2_000 + 1_500 + 1_000, 3_000, 2), m.Resultado());
    }

    [Fact]
    public void Descarta_intervalos_acima_da_pausa_maxima()
    {
        var m = new MedidorFases(60_000);
        m.Registrar(Spawn, 0);
        m.Registrar(Ataque, 1_000);
        m.Registrar(Morte, 2_000);
        m.Registrar(Spawn, 500_000);
        m.Registrar(Ataque, 501_000);
        Assert.Equal(new Fases(1_000, 2_000, 0, 2), m.Resultado());
    }

    [Fact]
    public void Ignora_morte_do_jogador_e_nao_deixa_a_contagem_de_vivos_ficar_negativa()
    {
        var m = new MedidorFases(60_000);
        m.Registrar(Morte, 0);
        m.Registrar(new EventoDeFase("morte", Quem: "jogador"), 100);
        m.Registrar(Spawn, 1_000);
        m.Registrar(Ataque, 1_500);
        m.Registrar(Morte, 2_500);
        var r = m.Resultado();
        Assert.Equal(1_000, r.LutaMs);
        Assert.Equal(500, r.DeslocamentoMs);
        Assert.Equal(1, r.Ondas);
    }

    [Fact]
    public void Comeca_zerado_e_pode_recomecar()
    {
        var m = new MedidorFases(60_000);
        Assert.Equal(Fases.Zeradas, m.Resultado());
        m.Registrar(Spawn, 0);
        m.Registrar(Ataque, 1_000);
        m.Reiniciar();
        Assert.Equal(Fases.Zeradas, m.Resultado());
    }

    [Fact]
    public void Conta_a_fase_em_andamento_ate_o_fim_da_sessao_respeitando_a_pausa_maxima()
    {
        var m = new MedidorFases(60_000);
        m.Registrar(Spawn, 0);
        m.Registrar(Ataque, 1_000);
        m.Registrar(Morte, 2_000);
        m.Fechar(5_000);
        Assert.Equal(3_000, m.Resultado().EsperaMs);
        m.Fechar(500_000);
        Assert.Equal(3_000, m.Resultado().EsperaMs);
    }

    [Fact]
    public void Previa_soma_a_fase_em_andamento_ate_agora_sem_alterar_a_medicao()
    {
        var m = new MedidorFases(60_000);
        m.Registrar(Spawn, 0);
        m.Registrar(Ataque, 1_000);
        m.Registrar(Morte, 2_000);
        var p = m.Previa(7_000);
        Assert.Equal((1_000, 1_000, 5_000), (p.LutaMs, p.DeslocamentoMs, p.EsperaMs));
        Assert.Equal(60_000, m.Previa(500_000).EsperaMs);
        Assert.Equal(0, m.Resultado().EsperaMs);
        Assert.Equal(Fases.Zeradas, new MedidorFases(60_000).Previa(9));
    }
}
