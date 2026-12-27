using PokeIdleDeck.Painel.Apresentacao;
using PokeIdleDeck.Painel.Dominio;

namespace PokeIdleDeck.Painel.Tests.Apresentacao;

public class VistaLivesTests
{
    private static SaldoCanal Saldo(int? pontos = 690, int? custo = 5000, int? horas = 10) =>
        new(DateTime.MinValue, pontos, custo, horas, "Capture", false, OfertaBonus.Tem, null);

    private static CanalLive Canal(string nome, bool aberta = false, bool? noAr = true) => new(nome) { Aberta = aberta, NoAr = noAr, Saldo = Saldo() };

    private static SiteLives Site(params CanalLive[] canais) => new(SiteLive.Twitch)
    {
        Vagas = 10,
        Canais = canais,
        Bonus = BonusLive.Captura,
        Vinculado = true,
        Restam = new Dictionary<BonusLive, int> { [BonusLive.Xp] = 7800, [BonusLive.Captura] = 1200 },
    };

    private static MomentoLives Momento(params SiteLives[] sites) => new(0, "Principal") { Ligada = true, Sites = sites };

    private static VistaLives Montar(params CanalLive[] canais) => VistaLives.Montar(Momento(Site(canais)), false);

    [Fact]
    public void Linha_MostraSaldoCustoHorasEProgresso()
    {
        var linha = Assert.Single(Montar(Canal("rodil", true) with { Espectadores = 1526, GanhoHora = 320 }).Sites[0].Linhas);
        Assert.Equal("690 / 5.000 (10 h)", linha.Saldo);
        Assert.Equal(0.138, linha.Progresso!.Value, 3);
        Assert.Equal("1.526 assistindo", linha.Estado);
        Assert.Equal("+320/h", linha.Ganho);
        Assert.Empty(linha.Etiquetas);
    }

    [Fact]
    public void Linha_SemCustoMostraSoPontosESemLeituraDizOMotivo()
    {
        var sites = Montar(
            Canal("a") with { Saldo = Saldo(custo: null, horas: null) },
            Canal("b") with { Saldo = null },
            Canal("c") with { Saldo = Saldo(null, null, null) with { Problema = "saldo: erro 429" } },
            Canal("d") with { Saldo = Saldo(9000, 5000, null) }).Sites[0].Linhas;
        Assert.Equal("690 pontos", sites[0].Saldo);
        Assert.Null(sites[0].Progresso);
        Assert.Equal("saldo ainda não lido", sites[1].Saldo);
        Assert.Equal("saldo: erro 429", sites[2].Saldo);
        Assert.Equal("9.000 / 5.000", sites[3].Saldo);
        Assert.Equal(1, sites[3].Progresso);
    }

    [Fact]
    public void Estado_DeCadaSituacao()
    {
        var l = Montar(
            Canal("aberta", true, null),
            Canal("semvaga") with { Espectadores = 5 },
            Canal("fechada") with { FechadaPorVoce = true },
            Canal("offline", noAr: false),
            Canal("duvida", noAr: null)).Sites[0].Linhas.ToDictionary(x => x.Canal, x => x.Estado);
        Assert.Equal("aberta", l["aberta"]);
        Assert.Equal("5 · sem vaga", l["semvaga"]);
        Assert.Equal("fechada por você", l["fechada"]);
        Assert.Equal("offline", l["offline"]);
        Assert.Equal("sem resposta do site", l["duvida"]);
    }

    [Fact]
    public void Etiquetas_SemRenderSemBonusEPausado()
    {
        var l = Montar(
            Canal("a", true) with { SemRenderMin = 20 },
            Canal("b") with { Saldo = Saldo(custo: null) with { Oferta = OfertaBonus.SemPokeIdle } },
            Canal("c") with { Saldo = Saldo(custo: null) with { Oferta = OfertaBonus.SemEste } },
            Canal("d") with { Saldo = Saldo() with { Pausado = true } }).Sites[0].Linhas;
        Assert.Equal(new EtiquetaLive("sem render há 20 min", TomLive.Aviso), Assert.Single(l[0].Etiquetas));
        Assert.Equal(new EtiquetaLive("sem bônus do PokeIdle", TomLive.Aviso), Assert.Single(l[1].Etiquetas));
        Assert.Equal(new EtiquetaLive("sem bônus de Captura", TomLive.Aviso), Assert.Single(l[2].Etiquetas));
        Assert.Equal(new EtiquetaLive("pausado", TomLive.Apagado), Assert.Single(l[3].Etiquetas));
    }

    [Fact]
    public void Ordem_AbertasNoArOfflineMantendoAListaDentroDoGrupo()
    {
        var m = Momento(Site(Canal("off1", noAr: false), Canal("ar1"), Canal("ab1", true), Canal("off2", noAr: false), Canal("ar2"), Canal("ab2", true)));
        Assert.Equal(["ab1", "ab2", "ar1", "ar2", "off1", "off2"], VistaLives.Montar(m, false).Sites[0].Linhas.Select(x => x.Canal));
        var so = VistaLives.Montar(m, true).Sites[0];
        Assert.Equal(["ab1", "ab2", "ar1", "ar2"], so.Linhas.Select(x => x.Canal));
        Assert.Equal("Twitch · 2 de 10 vagas · 4 no ar", so.Titulo);
    }

    [Fact]
    public void Bonus_TempoPorSiteComAviso()
    {
        var kick = new SiteLives(SiteLive.Kick) { Vinculado = false };
        var v = VistaLives.Montar(Momento(Site(), kick), false);
        Assert.Equal(["XP", "Captura", "Shiny"], v.Bonus.Select(b => b.Nome));
        Assert.Equal(new CelulaLive("2 h 10 min", TomLive.Bom), v.Bonus[0].Celulas[0]);
        Assert.Equal(new CelulaLive("20 min", TomLive.Aviso), v.Bonus[1].Celulas[0]);
        Assert.Equal(new CelulaLive("sem bônus", TomLive.Apagado), v.Bonus[2].Celulas[0]);
        Assert.All(v.Bonus, b => Assert.Equal(new CelulaLive("não vinculada", TomLive.Ruim), b.Celulas[1]));
    }

    [Theory]
    [InlineData(1800, TomLive.Bom)]
    [InlineData(1799, TomLive.Aviso)]
    [InlineData(1, TomLive.Aviso)]
    public void Bonus_AvisoAbaixoDe30Minutos(int segundos, TomLive tom)
    {
        var site = Site() with { Restam = new Dictionary<BonusLive, int> { [BonusLive.Xp] = segundos } };
        Assert.Equal(tom, VistaLives.Montar(Momento(site), false).Bonus[0].Celulas[0].Tom);
    }

    [Fact]
    public void Bonus_SemOJogoNaoDizQueVenceu()
    {
        var v = VistaLives.Montar(Momento(new SiteLives(SiteLive.Twitch)), false);
        Assert.Equal("—", v.Bonus[0].Celulas[0].Texto);
        Assert.Equal(VistaLives.TextoSemJogo, v.AvisoBonus);
    }

    [Fact]
    public void Acoes_DependemDoEstado()
    {
        var l = Montar(Canal("aberta", true), Canal("livre"), Canal("fechada") with { FechadaPorVoce = true }, Canal("off", noAr: false)).Sites[0].Linhas.ToDictionary(x => x.Canal);
        Assert.Equal((AcaoVaga.Fechar, true), (l["aberta"].Vaga, l["aberta"].PodeMudarVaga));
        Assert.Equal((AcaoVaga.Abrir, false), (l["livre"].Vaga, l["livre"].PodeMudarVaga));
        Assert.Equal((AcaoVaga.Abrir, true), (l["fechada"].Vaga, l["fechada"].PodeMudarVaga));
        Assert.True(l["aberta"].PodeMostrarPontos);
        Assert.False(l["off"].PodeMostrarPontos);
        Assert.Equal("Resgatar agora (faltam 4.310 pontos)", l["off"].TextoResgatar);
        Assert.False(l["off"].PodeResgatar);
    }

    [Fact]
    public void Resgatar_LiberadoComSaldoEBloqueadoDuranteOutroResgate()
    {
        var pronto = Canal("a") with { Saldo = Saldo(5000) };
        Assert.True(Montar(pronto).Sites[0].Linhas[0].PodeResgatar);
        Assert.Equal("Resgatar agora (10 h por 5.000)", Montar(pronto).Sites[0].Linhas[0].TextoResgatar);
        Assert.False(Montar(pronto with { Resgatando = true }).Sites[0].Linhas[0].PodeResgatar);
        var semBonus = VistaLives.Montar(Momento(Site(pronto) with { Bonus = null }), false).Sites[0].Linhas[0];
        Assert.False(semBonus.PodeResgatar);
        Assert.Contains("escolha o bônus", semBonus.TextoResgatar);
    }

    [Fact]
    public void Vazios_ExplicamOQueFalta()
    {
        Assert.Equal(VistaLives.TextoSemCanais, Montar().Sites[0].Vazio);
        Assert.Equal(VistaLives.TextoNenhumNoAr, VistaLives.Montar(Momento(Site(Canal("a", noAr: false))), true).Sites[0].Vazio);
        Assert.Equal("entre na Twitch", VistaLives.Montar(Momento(Site(Canal("a")) with { Problema = "entre na Twitch" }), false).Sites[0].Problema);
        Assert.Equal(VistaLives.TextoDesligada, VistaLives.Montar(Momento() with { Ligada = false }, false).Aviso);
        Assert.Equal(VistaLives.TextoContaDesligada, VistaLives.Montar(Momento() with { ContaParada = true }, false).Aviso);
        Assert.Equal(VistaLives.TextoSemResgates, VistaLives.Montar(Momento(), false).Resgates.Single());
    }

    [Fact]
    public void Resgates_OsCincoMaisNovosPrimeiroSemONomeDaConta()
    {
        var linhas = Enumerable.Range(1, 7).Select(i => $"14/12/26 19:0{i}  Conta 1 · Twitch · c{i}: resgatou XP (300 pontos; sobraram 1)").ToList();
        linhas.Add("14/12/26 19:09  Conta 1 · Twitch · x: pegou o baú (+50)");
        var r = VistaLives.UltimosResgates(linhas);
        Assert.Equal(5, r.Count);
        Assert.Equal("14/12 19:07 · Twitch · c7: resgatou XP (300 pontos; sobraram 1)", r[0]);
    }

    [Fact]
    public void ContaDesligada_NaoDeixaResgatar()
    {
        var canal = Canal("a") with { Saldo = new SaldoCanal(DateTime.Now, 900, 300, 1, "XP", false, OfertaBonus.Tem, null) };
        var linha = VistaLives.Montar(Momento(Site(canal)) with { ContaParada = true }, false).Sites[0].Linhas.Single();
        Assert.False(linha.PodeResgatar);
        Assert.Equal("Resgatar agora (conta desligada)", linha.TextoResgatar);
    }

    [Fact]
    public void Textos_MudamQuandoAVistaMuda()
    {
        Assert.Equal(Montar(Canal("a")).Textos(), Montar(Canal("a")).Textos());
        Assert.NotEqual(Montar(Canal("a")).Textos(), Montar(Canal("a") with { GanhoHora = 10 }).Textos());
    }
}
