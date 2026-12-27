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

public sealed class ProgressoTests : IDisposable
{
    private const long Hora = 3_600_000;
    private const long Agora = 1_800_000_000_000;
    private readonly string _pasta = Path.Combine(Path.GetTempPath(), "painel-prog-" + Guid.NewGuid().ToString("N"));
    private readonly LogMemoria _log = new();
    private readonly BancoConta _banco;
    private readonly RepositorioSessoes _repo;

    public ProgressoTests()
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

    private static Sessao SessaoComTrechos()
    {
        var s = Sessao.NovaSessao("bellsprout", "Bellsprout", 0);
        s.Id = "com-trechos";
        s.MsAtivo = 1_000_000;
        s.Abates = 150;
        s.Aberta = false;
        s.Trechos = Enumerable.Range(1, 5).Select(lv => new Trecho(
            lv * 1000, lv * 1000 + 999, "1", lv, Talvez<string?>.De(null),
            30 * (3_000 + 1_000 * (6 - lv)), 30, 30 * (1 + 6 - lv), 0, 30 * 10, 30 * 5, 0, Fases.Zeradas)).ToList();
        return s;
    }

    private static string Tudo(VistaProgresso v) => string.Join("\n", v.Textos());

    [Fact]
    public void Sem_welcome_mostra_vazio()
    {
        var m = Criar().Modelo();
        Assert.Null(m.Progresso);
        Assert.Equal(VistaProgresso.TextoSemLogin, VistaProgresso.Montar(m, Agora).Vazio);
    }

    [Fact]
    public void Projeta_a_progressao_por_nivel_do_ativo_a_partir_dos_trechos()
    {
        var app = Criar(SessaoComTrechos());
        app.Receber(Welcome(), 0);
        var c = app.Modelo().Progresso?.CurvaNivel;
        Assert.Equal("Bellsprout", c?.HuntNome);
        Assert.Equal(5, c?.Curva.Amostra.Niveis);
        Assert.Equal(150, c?.Curva.Amostra.Abates);
        Assert.Equal(5, c?.Projecao.Atual.Level);
        Assert.Equal(9, c?.Projecao.LimiteNivel);
        Assert.Equal(new double[] { 6, 9 }, c!.Projecao.Linhas.Select(l => l.Level));
    }

    [Fact]
    public void Sem_trechos_suficientes_nao_ha_progressao_por_nivel()
    {
        var app = Criar();
        app.Receber(Welcome(), 0);
        Assert.Null(app.Modelo().Progresso?.CurvaNivel);
    }

    [Fact]
    public void Com_boost_a_curva_usa_o_xp_base_vezes_o_bonus_e_conta_o_vencimento()
    {
        var vence = Agora + Hora;
        var semBoost = Criar(SessaoComTrechos());
        semBoost.Receber(Welcome(), 0);
        var sem = semBoost.Modelo().Progresso!;
        var comBoost = Criar();
        comBoost.Receber(Welcome(
            e => e["loja"] = new JsonObject { ["boosts"] = new JsonObject { ["pokexp"] = vence } },
            w => w["tiposBoost"] = JsonNode.Parse("""[{"chave":"pokexp","mult":2}]""")), 0);
        var com = comBoost.Modelo().Progresso!;
        Assert.NotEqual(10, sem.CurvaNivel!.Curva.XpPorAbate);
        Assert.Equal(2, com.CurvaNivel!.Curva.XpPorAbate / sem.CurvaNivel.Curva.XpPorAbate, 10);
        Assert.Equal(sem.CurvaNivel.Curva.XpPorAbate, com.CurvaNivel.Bonus.XpBasePorAbate);
        Assert.Equal(2, com.CurvaNivel.Bonus.Faixas.Count);
        Assert.Equal(new FaixaBonus(1, 1, 2), com.CurvaNivel.Bonus.Faixas[0]);
        Assert.Equal(com.CurvaNivel.Bonus.Faixas, com.RitmoPokemon.Faixas);
        Assert.Equal([new BonusAtivo("boost XP pokémon", 2, null, vence)], com.BonusAtivos);
    }

    [Fact]
    public void Tela_mostra_a_curva_o_limite_e_a_meta_pela_curva()
    {
        var app = Criar(SessaoComTrechos());
        app.Receber(Welcome(), 0);
        var m = app.Modelo();
        var v = VistaProgresso.Montar(m, Agora);
        var t = Tudo(v);
        Assert.Contains("Progressão por nível em Bellsprout", t);
        Assert.Contains("Ajuste em 5 níveis (nv 1–5, 150 abates).", t);
        Assert.Contains("do teto", t);
        Assert.Contains("Limite atual: nv 9 (treinador + 5).", t);
        Assert.Contains("Amostra pequena", t);
        Assert.Contains("Tempo pela curva de Bellsprout", t);
        var meta = VistaProgresso.Meta(m.Progresso!, "Ativo", "8")!;
        Assert.StartsWith("faltam ", meta.Faltam);
        Assert.EndsWith(" XP", meta.Faltam);
        Assert.Matches("^~.* pela curva$", meta.Tempo);
    }

    [Fact]
    public void Tela_mostra_meta_evolucao_travados_e_refino()
    {
        var app = Criar();
        app.Receber(Welcome(e =>
        {
            e["level"] = 4;
            e["xp"] = 300;
            e["huntSlug"] = "geodude";
            var pks = e["pokemons"]!.AsArray();
            pks[0]!["xp"] = 2000;
            pks[0]!["refino"] = new JsonObject { ["atk"] = 2 };
            pks[1]!["level"] = 20;
        }), 0);
        var m = app.Modelo();
        var p = m.Progresso!;
        Assert.Equal(40, p.Ativo!.Evolucao!.NivelEvolucao);
        Assert.Equal(15, p.Travados.Single().NivelTreinadorNecessario);
        var t = Tudo(VistaProgresso.Montar(m, Agora));
        Assert.Contains("Charmander evolui no nv 40", t);
        Assert.Contains("Squirtle\nnv 20 · libera com o treinador no nv 15", t);
        Assert.Contains("Refino de Charmander", t);
        Assert.Contains("atk\n2\n9.500", t);
        Assert.Matches("^faltam [\\d.]+ XP$", VistaProgresso.Meta(p, "Treinador", "10")!.Faltam);
        Assert.Null(VistaProgresso.Meta(p, "Treinador", "3"));
        Assert.Null(VistaProgresso.Meta(p, "Treinador", "abc"));
    }

    [Fact]
    public void Xp_share_lista_os_receptores_com_a_fonte_e_a_porcentagem()
    {
        var app = Criar();
        app.Receber(Welcome(e =>
        {
            e["pokemons"]!.AsArray().Add(JsonNode.Parse("""{"id":3,"level":10,"xp":0,"xpNivel":0,"xpProximo":1000,"heldItemId":70050}"""));
            e["casa"] = JsonNode.Parse("""{"lista":[{"id":1,"rar":"lendaria","postos":[2]}]}""");
        }), 0);
        var m = app.Modelo();
        var share = m.Progresso!.XpShare;
        Assert.Equal(new[] { ("2", 1.0), ("3", 0.05) }, share.Select(r => (r.Receptor.PokemonId, r.Receptor.Pct)));
        Assert.Equal(10, share[1].Pokemon?.Level);
        Assert.Contains("Squirtle\nnv 8 · casa lendária · 100%", Tudo(VistaProgresso.Montar(m, Agora)));
    }

    [Fact]
    public void Bonus_ativos_aparecem_com_o_vencimento()
    {
        var app = Criar();
        app.Receber(Welcome(
            e => e["loja"] = new JsonObject { ["boosts"] = new JsonObject { ["pokexp"] = Agora + Hora } },
            w => w["tiposBoost"] = JsonNode.Parse("""[{"chave":"pokexp","mult":2}]""")), 0);
        var v = VistaProgresso.Montar(app.Modelo(), Agora);
        Assert.Equal("Bônus ativos: boost XP pokémon ×2 (vence em 1h 00min). Os tempos já contam o fim de cada bônus.", v.Bonus);
    }

    [Fact]
    public void Ritmo_zero_vira_sem_ritmo_e_nao_nan()
    {
        var app = Criar();
        app.Receber(Welcome(e => e["huntSlug"] = null), 0);
        var m = app.Modelo();
        var meta = VistaProgresso.Meta(m.Progresso!, "Treinador", "10")!;
        Assert.Equal("sem ritmo", meta.Tempo);
        Assert.DoesNotContain("NaN", Tudo(VistaProgresso.Montar(m, Agora)));
        Assert.DoesNotContain("∞", Tudo(VistaProgresso.Montar(m, Agora)));
    }

    [Theory]
    [InlineData("5", 5)]
    [InlineData(" 12 ", 12)]
    [InlineData("1000000", 1000000)]
    [InlineData("", null)]
    [InlineData("0", null)]
    [InlineData("2.5", null)]
    [InlineData("1000001", null)]
    public void Alvo_para_guardar_aceita_inteiro_positivo_mesmo_abaixo_do_nivel(string texto, int? esperado)
    {
        Assert.Equal(esperado, VistaProgresso.AlvoParaGuardar(texto));
    }

    [Theory]
    [InlineData(0.456, "46%")]
    [InlineData(1, "100%")]
    [InlineData(double.NaN, "—")]
    [InlineData(double.PositiveInfinity, "—")]
    public void Fracao_do_teto_nao_imprime_nan_nem_infinito(double fracao, string esperado)
    {
        Assert.Equal(esperado, VistaProgresso.PercentualTeto(fracao));
    }

    [Fact]
    public void Bonus_usa_um_relogio_so_para_o_prazo_e_para_a_nota()
    {
        var vencido = new BonusAtivo("XP", 2, null, 1_000);
        Assert.Equal(VistaProgresso.TextoBonusAtivos([vencido], 2_000), VistaProgresso.TextoBonusAtivos([vencido], 2_000));
        Assert.DoesNotContain("Os tempos já contam", VistaProgresso.TextoBonusAtivos([vencido], 2_000));
        Assert.Contains("Os tempos já contam", VistaProgresso.TextoBonusAtivos([vencido], 500));
    }

    [Fact]
    public void Curva_e_reaproveitada_entre_publicacoes_e_refeita_quando_o_historico_muda()
    {
        var app = Criar(SessaoComTrechos());
        app.Receber(Welcome(), 0);
        var a = app.Modelo().Progresso!.CurvaNivel;
        Assert.NotNull(a);
        Assert.Same(a, app.Modelo().Progresso!.CurvaNivel);
        app.LimparHistorico();
        Assert.Null(app.Modelo().Progresso!.CurvaNivel);
    }
}
