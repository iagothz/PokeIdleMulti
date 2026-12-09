using PokeIdleDeck.Painel.Analise;
using PokeIdleDeck.Painel.Apresentacao;
using PokeIdleDeck.Painel.Dominio;
using PokeIdleDeck.Painel.Mercado;
using PokeIdleDeck.Painel.Persistencia;

namespace PokeIdleDeck.Painel.Tests.Conta;

public sealed class MercadoContaTests
{
    private static readonly ProgressoVarredura Parada = new(FaseVarredura.Parada, 0, 0, 0, 0, 0, false, null);

    private static ModeloMercado Modelo(
        ProgressoVarredura? progresso = null,
        IReadOnlyList<Oportunidade>? oportunidades = null,
        IReadOnlyList<RegistroAnuncio>? sumidos = null,
        TotaisMercado? totais = null,
        string? aviso = null) =>
        new(progresso ?? Parada, oportunidades ?? [], sumidos ?? [], null, totais ?? new TotaisMercado(0, 0), aviso, PreferenciasMercado.Padrao);

    private static RegistroAnuncio Anuncio(string id, double preco, string nome = "Scizor", int nivel = 411, long? sumiuEm = null) => new()
    {
        EspecieId = 212,
        Nome = nome,
        Forma = "",
        Nivel = nivel,
        Nota = 3.7,
        IvTotal = 120,
        Qualidade = 1.8,
        Refino = 2,
        Id = id,
        Preco = preco,
        Moeda = Moeda.Ouro,
        Qtd = 1,
        SumiuEm = sumiuEm,
    };

    private static string Plano(string s) => s.Replace(Formatar.Espaco, ' ');

    private static string Tudo(VistaMercado v) => Plano(string.Join(Environment.NewLine, v.Textos()));

    [Fact]
    public void Sem_dados_mostra_como_comecar()
    {
        var v = VistaMercado.Montar(Modelo(), TimeZoneInfo.Utc);
        Assert.Contains("Clique em Varrer", v.Instrucao);
        Assert.Equal("Varrer", v.Botao);
    }

    [Fact]
    public void Sem_conta_mostra_que_aguarda_o_jogador()
    {
        var v = VistaMercado.Montar(null, TimeZoneInfo.Utc);
        Assert.Equal(ServicoMercado.AvisoSemNick, v.Vazio);
    }

    [Fact]
    public void Varredura_mostra_progresso_pausa_e_o_aviso_de_nao_usar_o_RMT()
    {
        var v = VistaMercado.Montar(Modelo(new ProgressoVarredura(FaseVarredura.Anuncios, 4, 4, 96, 0, 0, false, null)), TimeZoneInfo.Utc);
        Assert.Equal("Parar", v.Botao);
        Assert.Contains("página 5", v.Progresso);
        Assert.Contains("96 anúncios", v.Progresso);
        Assert.Contains("Não use o RMT", v.AvisoRmt);
        v = VistaMercado.Montar(Modelo(new ProgressoVarredura(FaseVarredura.Vendas, 2, 12, 240, 60, 9, true, null), aviso: "Falha ao gravar o Mercado no banco local."), TimeZoneInfo.Utc);
        Assert.Contains("espécie 3 de 9", v.Progresso);
        Assert.Contains("pausada", v.Progresso);
        Assert.Contains("Falha ao gravar o Mercado", v.Aviso);
        v = VistaMercado.Montar(Modelo(Parada with { MotivoFim = "tempo limite" }), TimeZoneInfo.Utc);
        Assert.Equal("Última varredura encerrada: o jogo parou de responder.", v.Progresso);
    }

    [Fact]
    public void Tabela_de_oportunidades_com_fonte_amostras_e_margem()
    {
        var o = new Oportunidade(Anuncio("1", 37_000_000), new EstimativaPreco(90_000_000, FontePreco.VendasGrupo, 4, [CriterioComparavel.Iv]), 39_400_000, 106.5);
        var v = VistaMercado.Montar(Modelo(oportunidades: [o], totais: new TotaisMercado(100, 40)), TimeZoneInfo.Utc);
        var linha = Plano(string.Join(" ", v.Oportunidades.Single().Celulas));
        foreach (var t in new[] { "Scizor", "411", "3,7", "120", "+2", "37 mi", "90 mi", "39,4 mi", "107%" })
            Assert.Contains(t, linha);
        Assert.Contains("vendas (grupo) · 4 amostras · sem IV", linha);
        Assert.Contains("100 anúncios ativos · 40 vendas recentes", Tudo(v));
        Assert.Null(v.Instrucao);
    }

    [Fact]
    public void Configuracao_le_os_campos_como_a_extensao()
    {
        var p = PreferenciasMercado.Padrao;
        p = VistaMercado.AplicarCampo(p, CampoMercado.MargemMinima, "25");
        p = VistaMercado.AplicarCampo(p, CampoMercado.DiasAnuncio, "3");
        p = VistaMercado.AplicarCampo(p, CampoMercado.PrecoMin, "1000000");
        p = VistaMercado.AplicarCampo(p, CampoMercado.PrecoMax, "50000000");
        Assert.Equal(PreferenciasMercado.Padrao with { MargemMinimaPct = 25, DiasAnuncio = 3, PrecoMin = 1_000_000, PrecoMax = 50_000_000 }, p);
        p = VistaMercado.AplicarCampo(p, CampoMercado.PrecoMax, "");
        Assert.Null(p.PrecoMax);
        p = VistaMercado.AplicarCampo(p, CampoMercado.AmostrasMinimas, "5");
        p = VistaMercado.AplicarCampo(p, CampoMercado.DiasVendas, "30");
        Assert.Equal((5, 30), (p.AmostrasMinimas, p.DiasVendas));
        p = VistaMercado.AplicarCampo(p, CampoMercado.DiasAnuncio, "45");
        Assert.Equal(30, p.DiasAnuncio);
        Assert.Equal("30", VistaMercado.ValorCampo(p, CampoMercado.DiasAnuncio));
        Assert.Equal(3, VistaMercado.AplicarCampo(p with { DiasAnuncio = 3 }, CampoMercado.DiasAnuncio, "abc").DiasAnuncio);
    }

    [Fact]
    public void Lista_de_sumidos_com_nivel_e_preco()
    {
        var v = VistaMercado.Montar(Modelo(sumidos: [Anuncio("9", 12_500_000, "Gengar", 220, 1)], totais: new TotaisMercado(10, 0)), TimeZoneInfo.Utc);
        var s = Plano(string.Join(" ", v.Sumidos));
        Assert.Contains("Gengar", s);
        Assert.Contains("220", s);
        Assert.Contains("12,5 mi", s);
        Assert.Equal(VistaMercado.TituloSumidos, "Sumidos nas últimas 24 h");
    }
}
