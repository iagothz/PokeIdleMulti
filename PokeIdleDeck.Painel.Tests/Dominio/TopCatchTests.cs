using System.Text.Json.Nodes;
using PokeIdleDeck.Painel.Analise;
using PokeIdleDeck.Painel.Dominio;

namespace PokeIdleDeck.Painel.Tests.Dominio;

public class TopCatchTests
{
    private static long Ms(string iso) => DateTimeOffset.Parse(iso, System.Globalization.CultureInfo.InvariantCulture).ToUnixTimeMilliseconds();

    private static readonly long Em = Ms("2026-11-29T15:00:00Z");

    private static JsonNode? J(string json) => JsonNode.Parse(json);

    [Fact]
    public void Vira_no_domingo_00_00_de_brasilia()
    {
        Assert.Equal("2026-11-22", TopCatch.SemanaDe(Ms("2026-11-29T02:59:00Z")));
        Assert.Equal("2026-11-29", TopCatch.SemanaDe(Ms("2026-11-29T03:00:00Z")));
        Assert.Equal("2026-11-29", TopCatch.SemanaDe(Ms("2026-12-06T02:59:00Z")));
        Assert.Equal(Ms("2026-11-29T03:00:00Z"), TopCatch.InicioDaSemana("2026-11-29"));
        Assert.Equal(Ms("2026-12-06T03:00:00Z"), TopCatch.FimDaSemana("2026-11-29"));
    }

    [Fact]
    public void So_aceita_domingos_validos()
    {
        Assert.True(TopCatch.EhSemana("2026-11-29"));
        Assert.False(TopCatch.EhSemana("2026-11-30"));
        Assert.False(TopCatch.EhSemana("2026-02-30"));
        Assert.False(TopCatch.EhSemana(null));
    }

    [Fact]
    public void Proximo_marco_e_premio_da_posicao()
    {
        Assert.Equal(10, TopCatch.ProximoMarco(2)?.Marco);
        Assert.Equal(25, TopCatch.ProximoMarco(10)?.Marco);
        Assert.Null(TopCatch.ProximoMarco(600));
        Assert.Equal(50, TopCatch.PremioDaPosicao(1));
        Assert.Equal(20, TopCatch.PremioDaPosicao(7));
        Assert.Equal(5, TopCatch.PremioDaPosicao(100));
        Assert.Null(TopCatch.PremioDaPosicao(101));
        Assert.Null(TopCatch.PremioDaPosicao(0));
    }

    private static List<LinhaRankingCapturas> Linhas()
    {
        var l = Enumerable.Range(0, 100).Select(i => new LinhaRankingCapturas($"p{i}", 300 - i * 2, 100)).ToList();
        l[99] = new LinhaRankingCapturas("p99", 34, 100);
        return l;
    }

    [Fact]
    public void Fora_do_top_100_mostra_o_corte_e_quanto_falta()
    {
        var p = TopCatch.PosicaoNoRanking(2, Linhas(), "eu", 500);
        Assert.Equal(101, p.Pos);
        Assert.False(p.Dentro);
        Assert.Equal(34, p.Corte);
        Assert.Equal(33, p.FaltaParaEntrar);
    }

    [Fact]
    public void Dentro_do_top_100_e_empate_decidido_pelo_nivel()
    {
        var linhas = Linhas();
        var p = TopCatch.PosicaoNoRanking(296, linhas, "eu", 50);
        Assert.Equal(4, p.Pos);
        Assert.True(p.Dentro);
        Assert.Null(p.FaltaParaEntrar);
        Assert.Equal("p2", p.Acima?.Nick);
        Assert.Equal(3, TopCatch.PosicaoNoRanking(296, linhas, "eu", 200).Pos);
        Assert.Equal(3, TopCatch.PosicaoNoRanking(296, linhas.Append(new LinhaRankingCapturas("eu", 1, 1)).ToList(), "eu", 200).Pos);
    }

    [Fact]
    public void Ranking_com_menos_de_100_linhas_nao_tem_corte()
    {
        var p = TopCatch.PosicaoNoRanking(1, Linhas().Take(5).ToList(), "eu", 1);
        Assert.Equal(6, p.Pos);
        Assert.True(p.Dentro);
        Assert.Null(p.Corte);
    }

    [Fact]
    public void Le_o_resumo_do_estado_e_a_lista_da_resposta()
    {
        var r = new RastreadorTopCatch();
        Assert.Null(r.Situacao());
        Assert.True(r.AoEstado(J("""{"s":"2026-11-29","n":2,"r":0,"ini":false}"""), Em));
        Assert.Equal("2026-11-29", r.Situacao()!.Semana);
        Assert.Equal(2, r.Situacao()!.N);
        Assert.Null(r.Situacao()!.Especies);
        r.AoResposta(J("""{"s":"2026-11-29","n":2,"e":[["19",10],["74",30],["x",1]]}"""), Em);
        Assert.Equal(new[] { "19", "74" }, r.Situacao()!.Especies!.OrderBy(x => x, StringComparer.Ordinal));
    }

    [Fact]
    public void Captura_nova_soma_a_especie_e_o_total()
    {
        var r = new RastreadorTopCatch();
        r.AoResposta(J("""{"s":"2026-11-29","n":1,"e":[["19",1]]}"""), Em);
        r.AoCapturaNova(J("""{"k":"topCatchNova","s":"2026-11-29","chave":74,"n":2,"pontua":true}"""), Em);
        Assert.Equal(2, r.Situacao()!.N);
        Assert.Contains("74", r.Situacao()!.Especies!);
        Assert.False(r.AoCapturaNova(J("""{"k":"outra","chave":1}"""), Em));
    }

    [Fact]
    public void A_virada_da_semana_zera_a_lista_e_ignora_dados_velhos()
    {
        var r = new RastreadorTopCatch();
        r.AoResposta(J("""{"s":"2026-11-22","n":58,"e":[["1",1]]}"""), Em);
        r.AoRanking(J("""{"aba":"capturas","semana":"2026-11-22","linhas":[{"nick":"a","valor":9}]}"""), Em);
        r.AoEstado(J("""{"s":"2026-11-29","n":0}"""), Em);
        var s = r.Situacao()!;
        Assert.Equal("2026-11-29", s.Semana);
        Assert.Equal(0, s.N);
        Assert.Null(s.Especies);
        Assert.Null(s.Ranking);
        Assert.False(r.AoEstado(J("""{"s":"2026-11-22","n":58}"""), Em));
        Assert.Equal(0, r.Situacao()!.N);
    }

    [Fact]
    public void Vira_sozinho_quando_o_relogio_passa_do_domingo()
    {
        var r = new RastreadorTopCatch();
        r.AoResposta(J("""{"s":"2026-11-22","n":5,"e":[]}"""), Em);
        Assert.True(r.VerificarVirada(Ms("2026-11-29T03:00:01Z")));
        Assert.Equal("2026-11-29", r.Situacao()!.Semana);
        Assert.Equal(0, r.Situacao()!.N);
    }

    [Fact]
    public void Guarda_o_ranking_de_capturas_e_ignora_outras_abas()
    {
        var r = new RastreadorTopCatch();
        r.AoEstado(J("""{"s":"2026-11-29","n":2}"""), Em);
        Assert.False(r.AoRanking(J("""{"aba":"level","linhas":[]}"""), Em));
        r.AoRanking(J("""{"aba":"capturas","semana":"2026-11-29","linhas":[{"nick":"a","valor":"327","level":9},{}]}"""), Em);
        Assert.Equal(new[] { new LinhaRankingCapturas("a", 327, 9) }, r.Situacao()!.Ranking!.Linhas);
    }

    private static Hunt H(string slug, double nivel, params int[] ids) =>
        new(slug, slug.ToUpperInvariant(), nivel, null, null, ids.Select(i => new EspecieHunt(i, 1)).ToList());

    private static readonly Hunt[] Hunts =
    {
        H("geodude", 1, 74),
        H("pidgey", 1, 16),
        H("scizor", 470, 212),
        H("onix", 30, 95, 74),
        H("travada", 9999, 1),
    };

    [Fact]
    public void Lista_as_hunts_liberadas_por_nivel_com_as_especies_que_faltam()
    {
        var alvos = AlvosTopCatch.Calcular(Hunts, 500, new HashSet<string> { "16" });
        Assert.Equal(new[] { "geodude", "onix", "scizor" }, alvos.Select(a => a.Slug));
        Assert.Equal(new[] { 95 }, alvos[1].Faltam);
    }

    [Fact]
    public void Ignora_as_hunts_puladas_e_conta_as_especies_ao_alcance()
    {
        Assert.Equal("pidgey", AlvosTopCatch.Calcular(Hunts, 500, new HashSet<string>(), new HashSet<string> { "geodude" })[0].Slug);
        Assert.Empty(AlvosTopCatch.Calcular(Hunts, null, new HashSet<string>()));
        Assert.Equal(4, AlvosTopCatch.Alcancaveis(Hunts, 500));
    }
}
