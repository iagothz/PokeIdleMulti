using PokeIdleDeck.Painel.Automacao;
using PokeIdleDeck.Painel.Conta;

namespace PokeIdleDeck.Painel.Tests.Conta;

public class GeradorAvisosTests
{
    private const long Minuto = 60_000;
    private static readonly FotoConta Calma = new(true, "ash", null, [], null, null);

    private static List<TipoAviso> Tipos(IReadOnlyList<AvisoDeck> a) => a.Select(x => x.Tipo).ToList();

    [Fact]
    public void A_primeira_foto_e_a_troca_de_conta_so_servem_de_base()
    {
        var g = new GeradorAvisos();
        var cheia = new FotoConta(true, "ash", "recuou", ["1"], "c1", "sem opção");
        Assert.Empty(g.Avaliar(cheia, 0));
        Assert.Empty(g.Avaliar(cheia with { Nick = "misty", Oportunidades = ["2"] }, 1));
    }

    [Fact]
    public void Avisa_cada_novidade_uma_vez()
    {
        var g = new GeradorAvisos();
        g.Avaliar(Calma, 0);
        var nova = new FotoConta(true, "ash", "recuou", ["1", "2"], "c1", "sem opção");
        var avisos = g.Avaliar(nova, 1);
        Assert.Equal(new[] { TipoAviso.Recuou, TipoAviso.Oportunidade, TipoAviso.Compra, TipoAviso.Prey }, Tipos(avisos));
        Assert.Contains("2 oportunidades", avisos[1].Texto);
        Assert.Empty(g.Avaliar(nova, 2));
    }

    [Fact]
    public void Depot_e_colecao_avisam_ao_chegar_perto_e_ao_encher()
    {
        var g = new GeradorAvisos();
        FotoConta Com(long depot, long colecao) => Calma with { Teto = new(new(depot, 5000), new(colecao, 5000)) };
        g.Avaliar(Com(10, 10), 0);
        var perto = Assert.Single(g.Avaliar(Com(4800, 10), 1));
        Assert.Equal((TipoAviso.Depot, "Depot quase cheio: 4.800 / 5.000."), (perto.Tipo, perto.Texto));
        Assert.Empty(g.Avaliar(Com(4900, 10), 11 * Minuto));
        var cheio = g.Avaliar(Com(5000, 5000), 12 * Minuto);
        Assert.Equal(new[] { TipoAviso.Depot, TipoAviso.Colecao }, Tipos(cheio));
        Assert.Contains("a captura parou", cheio[0].Texto);
        Assert.Empty(g.Avaliar(Com(4990, 5000), 30 * Minuto));
        Assert.Empty(g.Avaliar(Com(10, 5000), 31 * Minuto));
        Assert.Equal(TipoAviso.Depot, Assert.Single(g.Avaliar(Com(4800, 5000), 32 * Minuto)).Tipo);
    }

    [Fact]
    public void O_mesmo_tipo_espera_10_minutos()
    {
        var g = new GeradorAvisos();
        g.Avaliar(Calma, 0);
        Assert.Single(g.Avaliar(Calma with { Oportunidades = ["1"] }, 1));
        Assert.Empty(g.Avaliar(Calma with { Oportunidades = ["1", "2"] }, 2));
        Assert.Single(g.Avaliar(Calma with { Oportunidades = ["1", "2", "3"] }, 1 + 10 * Minuto));
    }

    [Fact]
    public void Compra_dentro_da_espera_e_avisada_quando_o_prazo_passa()
    {
        var g = new GeradorAvisos();
        g.Avaliar(Calma, 0);
        Assert.Single(g.Avaliar(Calma with { UltimaCompra = "c1" }, 1));
        Assert.Empty(g.Avaliar(Calma with { UltimaCompra = "c2" }, 2));
        var aviso = Assert.Single(g.Avaliar(Calma with { UltimaCompra = "c2" }, 1 + 10 * Minuto));
        Assert.Contains("c2", aviso.Texto);
    }

    [Fact]
    public void Queda_so_avisa_depois_de_5_minutos_sem_voltar()
    {
        var g = new GeradorAvisos();
        g.Avaliar(Calma, 0);
        var caida = Calma with { Conectada = false, Nick = null };
        Assert.Empty(g.Avaliar(caida, 1));
        Assert.Empty(g.Avaliar(caida, 5 * Minuto));
        Assert.Equal(new[] { TipoAviso.Queda }, Tipos(g.Avaliar(caida, 1 + 5 * Minuto)));
        Assert.Empty(g.Avaliar(caida, 60 * Minuto));
        Assert.Empty(g.Avaliar(Calma, 61 * Minuto));
    }

    [Fact]
    public void Conta_que_nunca_conectou_ou_foi_desligada_nao_avisa_queda()
    {
        var g = new GeradorAvisos();
        var caida = Calma with { Conectada = false, Nick = null };
        Assert.Empty(g.Avaliar(caida, 0));
        Assert.Empty(g.Avaliar(caida, 60 * Minuto));
        g.Avaliar(Calma, 61 * Minuto);
        g.Reiniciar();
        Assert.Empty(g.Avaliar(caida, 62 * Minuto));
        Assert.Empty(g.Avaliar(caida, 90 * Minuto));
    }

    [Fact]
    public void Compra_igual_com_outro_anuncio_avisa_de_novo()
    {
        var g = new GeradorAvisos();
        g.Avaliar(Calma with { UltimaCompra = "c1", ChaveCompra = "7" }, 0);
        Assert.Single(g.Avaliar(Calma with { UltimaCompra = "c1", ChaveCompra = "8" }, 1));
    }

    [Fact]
    public void Prey_que_some_e_volta_no_mesmo_dia_nao_repete()
    {
        var g = new GeradorAvisos();
        g.Avaliar(Calma, 0);
        Assert.Single(g.Avaliar(Calma with { PreySemOpcao = "Cartela 1" }, 1));
        g.Avaliar(Calma, 2);
        Assert.Empty(g.Avaliar(Calma with { PreySemOpcao = "Cartela 1" }, 60 * Minuto));
        Assert.Single(g.Avaliar(Calma with { PreySemOpcao = "Cartela 2" }, 61 * Minuto));
    }

    [Fact]
    public void Nick_so_vale_quando_o_modelo_da_conta_ja_foi_montado() =>
        Assert.Null(FotoConta.De(new Instantaneo(0, true, "ash", null, null, null, null, null, 0, 0)).Nick);

    [Fact]
    public void Reconectar_nao_repete_as_novidades_ja_vistas()
    {
        var g = new GeradorAvisos();
        var foto = Calma with { Oportunidades = ["1"], UltimaCompra = "c1" };
        g.Avaliar(foto, 0);
        g.Avaliar(Calma with { Conectada = false, Nick = null }, 1);
        Assert.Empty(g.Avaliar(foto, 60 * Minuto));
    }
}
