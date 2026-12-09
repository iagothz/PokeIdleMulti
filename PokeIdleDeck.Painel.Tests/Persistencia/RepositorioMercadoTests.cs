using System.Text.Json.Nodes;
using Microsoft.Data.Sqlite;
using PokeIdleDeck.Painel.Dominio;
using PokeIdleDeck.Painel.Persistencia;
using PokeIdleDeck.Painel.Registro;

namespace PokeIdleDeck.Painel.Tests.Persistencia;

public sealed class RepositorioMercadoTests : IDisposable
{
    private const long Dia = 86_400_000;
    private const long Agora = 200 * Dia;
    private static readonly FaixaVarredura SemFaixa = new(null, null);

    private static readonly FichaMercado Ficha = new()
    {
        EspecieId = 212,
        Nome = "Scizor",
        Forma = "",
        Nivel = 411,
        Nota = 3.7,
        IvTotal = 120,
        Qualidade = 1.8,
        Refino = 0,
    };

    private readonly string _pasta = Path.Combine(Path.GetTempPath(), "painel-mercado-" + Guid.NewGuid().ToString("N"));
    private readonly LogMemoria _log = new();
    private readonly BancoConta _banco;
    private readonly RepositorioMercado _r;

    public RepositorioMercadoTests()
    {
        _banco = BancoConta.Abrir(_pasta, "Ash");
        _r = new RepositorioMercado(_banco, _log);
    }

    public void Dispose()
    {
        _banco.Dispose();
        SqliteConnection.ClearAllPools();
        if (Directory.Exists(_pasta))
            Directory.Delete(_pasta, true);
    }

    private static AnuncioMercado Anuncio(string id, double preco, long vistoEm = Agora) =>
        new(Ficha) { Id = id, Preco = preco, Moeda = Moeda.Ouro, Qtd = 1, VistoEm = vistoEm };

    private static VendaMercado Venda(string chave, double em) =>
        new(Ficha) { Chave = chave, PokemonId = null, Preco = 1e6, Moeda = Moeda.Ouro, Em = em };

    private static HashSet<string> Ids(params string[] ids) => [.. ids];

    [Fact]
    public void Gravar_anuncio_de_novo_atualiza_preco_e_ultima_vez_e_zera_faltas()
    {
        _r.GravarAnuncios([Anuncio("a", 10e6, Agora)]);
        _r.FecharVarredura(Ids(), SemFaixa, 20e6, Agora + 1);
        _r.GravarAnuncios([Anuncio("a", 12e6, Agora + 5)]);
        var esperado = new RegistroAnuncio(Anuncio("a", 12e6, Agora + 5))
        {
            PrimeiraVez = Agora,
            UltimaVez = Agora + 5,
            Faltas = 0,
            PrimeiraFaltaEm = null,
            SumiuEm = null,
        };
        Assert.Equal([esperado], _r.AnunciosAtivos());
    }

    [Fact]
    public void Gravar_vendas_deduplica_pela_chave_e_devolve_quantas_eram_novas()
    {
        Assert.Equal(2, _r.GravarVendas([Venda("x", Agora), Venda("y", Agora)]));
        Assert.Equal(1, _r.GravarVendas([Venda("y", Agora), Venda("z", Agora - Dia)]));
        Assert.Equal(["x", "y", "z"], _r.VendasDesde(Agora - Dia).Select(v => v.Chave).Order());
        Assert.Equal(["x", "y"], _r.VendasDesde(Agora).Select(v => v.Chave).Order());
    }

    [Fact]
    public void Fechar_varredura_falta_uma_vez_nao_marca_e_duas_seguidas_marca_sumiu_em_com_o_instante_da_primeira_falta()
    {
        _r.GravarAnuncios([Anuncio("a", 10e6), Anuncio("b", 11e6)]);
        Assert.Equal(0, _r.FecharVarredura(Ids("b"), SemFaixa, 20e6, Agora + 10));
        Assert.Equal(["a", "b"], _r.AnunciosAtivos().Select(a => a.Id).Order());
        Assert.Equal(1, _r.FecharVarredura(Ids("b"), SemFaixa, 20e6, Agora + 20));
        Assert.Equal(["b"], _r.AnunciosAtivos().Select(a => a.Id));
        var sumido = Assert.Single(_r.SumidosDesde(Agora));
        Assert.Equal("a", sumido.Id);
        Assert.Equal(Agora + 10, sumido.SumiuEm);
        Assert.Empty(_r.SumidosDesde(Agora + 11));
    }

    [Fact]
    public void Reaparecer_depois_de_uma_falta_zera_a_contagem()
    {
        _r.GravarAnuncios([Anuncio("a", 10e6)]);
        _r.FecharVarredura(Ids(), SemFaixa, 20e6, Agora + 10);
        _r.GravarAnuncios([Anuncio("a", 10e6, Agora + 15)]);
        _r.FecharVarredura(Ids("a"), SemFaixa, 20e6, Agora + 20);
        Assert.Equal(0, _r.FecharVarredura(Ids(), SemFaixa, 20e6, Agora + 30));
        var a = Assert.Single(_r.AnunciosAtivos());
        Assert.Equal("a", a.Id);
        Assert.Equal(1, a.Faltas);
        Assert.Null(a.SumiuEm);
    }

    [Fact]
    public void Fechar_varredura_nao_julga_anuncio_acima_do_teto_lido_nem_fora_da_faixa()
    {
        _r.GravarAnuncios([Anuncio("caro", 30e6), Anuncio("barato", 1e6), Anuncio("meio", 5e6)]);
        var faixa = new FaixaVarredura(2e6, 50e6);
        _r.FecharVarredura(Ids(), faixa, 20e6, Agora + 10);
        Assert.Equal(1, _r.FecharVarredura(Ids(), faixa, 20e6, Agora + 20));
        Assert.Equal(["meio"], _r.SumidosDesde(0).Select(a => a.Id));
        Assert.Equal(["barato", "caro"], _r.AnunciosAtivos().Select(a => a.Id).Order());
    }

    [Fact]
    public void Podar_remove_anuncios_com_ultima_vez_acima_de_30_dias_e_vendas_acima_de_60_dias()
    {
        _r.GravarAnuncios([Anuncio("velho", 1e6, Agora - 31 * Dia), Anuncio("novo", 1e6)]);
        _r.GravarVendas([Venda("velha", Agora - 61 * Dia), Venda("nova", Agora - 59 * Dia)]);
        _r.Podar(Agora);
        Assert.Equal(["novo"], _r.AnunciosAtivos().Select(a => a.Id));
        Assert.Equal(["nova"], _r.VendasDesde(0).Select(v => v.Chave));
    }

    [Fact]
    public void Anuncios_ativos_com_filtro_exige_visto_desde_o_inicio_da_ultima_varredura_e_nao_vencido()
    {
        _r.GravarAnuncios(
        [
            Anuncio("antigo", 1e6, Agora - 2 * Dia),
            Anuncio("recente", 1e6, Agora),
            Anuncio("vencido", 1e6, Agora) with { ExpiraEm = Agora - 1 },
            Anuncio("valido", 1e6, Agora) with { ExpiraEm = Agora + Dia },
        ]);
        var ids = _r.AnunciosAtivos(new FiltroAtivos(Agora - Dia, Agora)).Select(a => a.Id).Order();
        Assert.Equal(["recente", "valido"], ids);
    }

    [Fact]
    public void Guarda_o_inicio_da_ultima_varredura()
    {
        Assert.Null(_r.InicioUltimaVarredura());
        _r.GravarInicioVarredura(Agora);
        Assert.Equal(Agora, _r.InicioUltimaVarredura());
    }

    [Fact]
    public void Grava_o_json_no_formato_camel_case_do_indexed_db()
    {
        _r.GravarAnuncios([Anuncio("a", 10e6)]);
        _r.GravarVendas([Venda("x", Agora)]);
        var anuncio = JsonNode.Parse(_banco.Ler("SELECT json FROM anunciosMercado;", l => l.GetString(0))[0])!.AsObject();
        foreach (var chave in new[] { "id", "especieId", "nome", "forma", "nivel", "nota", "ivTotal", "qualidade", "shiny", "p5", "refino", "lendario", "mitico", "preco", "moeda", "qtd", "retidoAte", "expiraEm", "meu", "vistoEm", "primeiraVez", "ultimaVez", "faltas", "primeiraFaltaEm", "sumiuEm" })
            Assert.True(anuncio.ContainsKey(chave), chave);
        Assert.Equal(25, anuncio.Count);
        Assert.Equal("ouro", anuncio["moeda"]!.GetValue<string>());
        var venda = JsonNode.Parse(_banco.Ler("SELECT json FROM vendasMercado;", l => l.GetString(0))[0])!.AsObject();
        Assert.Equal(17, venda.Count);
        Assert.True(venda.ContainsKey("pokemonId"));
        Assert.Equal("x", venda["chave"]!.GetValue<string>());
    }

    [Fact]
    public void Linha_ilegivel_e_ignorada_com_aviso()
    {
        _r.GravarAnuncios([Anuncio("a", 10e6)]);
        _banco.Executar("INSERT INTO anunciosMercado (id, ultimaVez, sumiuEm, json) VALUES ($id, 1, NULL, $json);", ("$id", "b"), ("$json", "{x"));
        Assert.Equal(["a"], _r.AnunciosAtivos().Select(a => a.Id));
        Assert.Single(_log.Mensagens(NivelLog.Warn));
    }

    [Fact]
    public void Anuncios_ativos_com_filtro_nem_le_o_json_dos_vistos_antes_do_inicio()
    {
        _banco.Executar("INSERT INTO anunciosMercado (id, ultimaVez, sumiuEm, json) VALUES ($id, 1, NULL, $json);", ("$id", "velho"), ("$json", "{x"));
        Assert.Empty(_r.AnunciosAtivos(new FiltroAtivos(1_000, 2_000)));
        Assert.Empty(_log.Mensagens(NivelLog.Warn));
    }
}
