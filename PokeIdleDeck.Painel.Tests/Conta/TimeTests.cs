using System.Text.Json.Nodes;
using Microsoft.Data.Sqlite;
using PokeIdleDeck.Painel.Analise;
using PokeIdleDeck.Painel.Apresentacao;
using PokeIdleDeck.Painel.Configuracao;
using PokeIdleDeck.Painel.Conta;
using PokeIdleDeck.Painel.Dominio.Sessao;
using PokeIdleDeck.Painel.Persistencia;
using PokeIdleDeck.Painel.Tests.Dominio;

namespace PokeIdleDeck.Painel.Tests.Conta;

public sealed class TimeTests : IDisposable
{
    private const long Hora = 3_600_000;
    private const long Agora = 1_800_000_000_000;
    private readonly string _pasta = Path.Combine(Path.GetTempPath(), "painel-time-" + Guid.NewGuid().ToString("N"));
    private readonly LogMemoria _log = new();
    private readonly BancoConta _banco;
    private readonly RepositorioSessoes _repo;

    public TimeTests()
    {
        _banco = BancoConta.Abrir(_pasta, "Ash");
        _repo = new RepositorioSessoes(_banco, _log);
    }

    public void Dispose()
    {
        _banco.Dispose();
        SqliteConnection.ClearAllPools();
        if (Directory.Exists(_pasta))
            Directory.Delete(_pasta, true);
    }

    private AplicacaoConta Criar(params Sessao[] salvas)
    {
        foreach (var s in salvas)
            _repo.Salvar(s);
        var app = new AplicacaoConta(_log, ConfigPainel.Padrao with { SessaoMinimaMs = 0 }, () => Agora);
        var (especies, itens) = CatalogoTests.Catalogos();
        app.DefinirCatalogos(especies, itens);
        app.UsarRepositorio(_repo);
        return app;
    }

    private static JsonObject Welcome(Action<JsonObject>? estado = null, Action<JsonObject>? raiz = null)
    {
        var w = Fixture.Json("welcome.json").AsObject();
        estado?.Invoke(w["estado"]!.AsObject());
        raiz?.Invoke(w);
        return w;
    }

    private static JsonNode Estado(string json) => JsonNode.Parse($$"""{"t":"estado","estado":{{json}}}""")!;

    [Fact]
    public void Time_sem_welcome_mostra_vazio()
    {
        var m = Criar().Modelo();
        Assert.Null(m.Time);
        var v = VistaTime.Montar(m);
        Assert.Equal(VistaTime.TextoSemHunt, v.Vazio);
        Assert.Null(VistaTime.Elementos(null));
    }

    [Fact]
    public void Sem_hunt_pede_para_entrar_numa_hunt()
    {
        var app = Criar();
        app.Receber(Welcome(e => e.Remove("huntSlug")), 0);
        var v = VistaTime.Montar(app.Modelo());
        Assert.Equal(VistaTime.TextoSemHunt, v.Vazio);
    }

    [Fact]
    public void Simula_o_time_na_hunt_atual_do_melhor_para_o_pior()
    {
        var app = Criar();
        app.Receber(Welcome(), 0);
        app.Receber(Estado("""{"huntSlug":"geodude"}"""), 1000);
        var m = app.Modelo();
        Assert.Equal("Geodude", m.Time?.HuntNome);
        var v = VistaTime.Montar(m);
        Assert.Null(v.Vazio);
        Assert.Equal($"Seu time em Geodude · nv {Formatar.Numero(m.Time!.HuntNivel)}", v.Titulo);
        Assert.Matches("sem calibração", v.Calibracao);
        var nomes = v.Linhas.Select(l => l.Nome).ToList();
        Assert.True(nomes.IndexOf("Squirtle") < nomes.IndexOf("Charmander"));
        Assert.Contains(v.Linhas, l => l.Ativo);
        Assert.Matches(@"golpes · .* s/abate · aguenta", v.Linhas[0].Detalhes);
        Assert.Equal(1, v.Linhas[0].Fracao, 6);
    }

    [Fact]
    public void Melhores_hunts_para_um_pokemon_viram_linhas_da_simulacao()
    {
        var app = Criar();
        app.Receber(Welcome(), 0);
        var hunts = app.MelhoresHuntsPara("2", "xp", 15);
        Assert.NotEmpty(hunts);
        var linhas = VistaTime.Simulacao(hunts, "xp");
        Assert.Equal(hunts.Count, linhas.Count);
        Assert.Equal(1, linhas[0].Fracao, 6);
        Assert.Equal("XP/h", VistaTime.TituloValor("xp"));
        Assert.Equal("Gold/h", VistaTime.TituloValor("gold"));
    }

    [Fact]
    public void Sem_tipos_nem_sugerido_nao_diz_que_cobre_todos()
    {
        var vazio = new PokeIdleDeck.Painel.Analise.ResultadoTimeElementos([], 0, [], [], [], [], new Dictionary<string, IReadOnlyList<PokeIdleDeck.Painel.Analise.CapturaSugerida>>());
        var v = VistaTime.Elementos(vazio, id => $"#{id}")!;
        Assert.Null(v.TodosCobertos);
        Assert.NotNull(v.NenhumSugerido);
    }

    [Fact]
    public void Time_por_elementos_mostra_sugerido_cobertura_e_capturas()
    {
        var app = Criar();
        app.Receber(Welcome(), 0);
        var r = app.TimeElementos(0);
        Assert.NotNull(r);
        var v = VistaTime.Elementos(r, id => $"#{id}")!;
        Assert.Matches(@"^Time sugerido \(\d de 5\)$", v.TituloSugerido);
        Assert.Equal(r!.Tipos.Count, v.Cobertura.Count);
        Assert.Contains(v.Cobertura, c => c.Melhor == "sem cobertura");
        Assert.True(v.SemCobertura is not null || v.TodosCobertos is not null);
    }

    [Fact]
    public void Com_potencial_a_vista_mostra_a_projecao_e_o_xp_que_falta()
    {
        var pk = new PokeIdleDeck.Painel.Dominio.PokemonJogador(new("9", true), 460, 276, "Abomasnow", null, null, null, null, null, null, null, null, null, null, null, null, null, null, 4, null, null);
        var pronto = pk with { Id = new("8", true), Nome = "Charizard", Level = 1572 };
        var r = new ResultadoTimeElementos(
            ["WATER"],
            100,
            [],
            [
                new CandidatoTime(pronto, LocalPokemon.Equipe, [], ["GRASS"], 100, 100),
                new CandidatoTime(pk, LocalPokemon.Equipe, [], ["WATER"], 16, 3, 702, 5_400_000_000),
            ],
            [],
            [],
            new Dictionary<string, IReadOnlyList<CapturaSugerida>>(),
            702);
        var v = VistaTime.Elementos(r)!;
        Assert.Equal("Charizard (nv 1.572 · força 100 · na equipe)", v.Sugerido[0].Pokemon);
        Assert.Equal("Abomasnow (nv 276 → 702 · força 3 → 16 · na equipe)", v.Sugerido[1].Pokemon);
        Assert.Equal($"Treinar até o nv 702: Abomasnow (faltam {Formatar.Curto(5_400_000_000)} XP)", v.Treinar);
        Assert.Equal(("Abomasnow", "276 → 702", "3 → 16"), (v.Sugerido[1].Nome, v.Sugerido[1].Nivel, v.Sugerido[1].Forca));
        Assert.Equal(("Charizard", "1.572", "100"), (v.Sugerido[0].Nome, v.Sugerido[0].Nivel, v.Sugerido[0].Forca));
        Assert.Null(v.ForaDaEquipe);
        var guardado = VistaTime.Elementos(r with { Sugerido = [r.Sugerido[1] with { Local = LocalPokemon.Guardado }] })!;
        Assert.Equal("No depot/coleção: Abomasnow", guardado.ForaDaEquipe);
        Assert.Equal("702", v.NivelAlvo);
        Assert.Contains(v.Treinar, v.Textos());
        Assert.Null(VistaTime.Elementos(r with { NivelAlvo = null, Sugerido = [r.Sugerido[0]] })!.Treinar);
    }

    [Fact]
    public void A_conta_repassa_o_potencial_para_o_time_por_elementos()
    {
        var app = Criar();
        app.Receber(Welcome(), 0);
        Assert.Null(app.TimeElementos(0)!.NivelAlvo);
        Assert.Equal(6, app.TimeElementos(0, true, 6)!.NivelAlvo);
        Assert.NotNull(app.TimeElementos(0, true)!.NivelAlvo);
    }

    [Theory]
    [InlineData("", null)]
    [InlineData("0", null)]
    [InlineData("abc", null)]
    [InlineData("702", 702d)]
    public void Nivel_alvo_vazio_usa_o_padrao(string texto, double? esperado)
    {
        Assert.Equal(esperado, VistaTime.LerNivelAlvo(texto));
    }

    [Fact]
    public void Time_por_elementos_sem_welcome_e_nulo()
    {
        Assert.Null(Criar().TimeElementos(0));
    }

    [Fact]
    public void Forca_relativa_arredonda_meio_para_cima_como_o_navegador()
    {
        Assert.Equal("3", VistaTime.ForcaRelativa(2.5, 100));
        Assert.Equal("1", VistaTime.ForcaRelativa(0.1, 100));
        Assert.Equal("100", VistaTime.ForcaRelativa(80, 80));
    }

    [Theory]
    [InlineData("10.5", 10)]
    [InlineData(" 7 ", 7)]
    [InlineData("1e2", 100)]
    [InlineData("", 0)]
    [InlineData("abc", 0)]
    [InlineData("-3", 0)]
    public void Nivel_minimo_le_o_texto_como_o_navegador(string texto, double esperado)
    {
        Assert.Equal(esperado, VistaTime.LerNivelMinimo(texto));
    }
}
