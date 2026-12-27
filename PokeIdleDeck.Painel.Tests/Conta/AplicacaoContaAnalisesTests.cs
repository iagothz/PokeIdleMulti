using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Data.Sqlite;
using PokeIdleDeck.Painel.Analise;
using PokeIdleDeck.Painel.Configuracao;
using PokeIdleDeck.Painel.Conta;
using PokeIdleDeck.Painel.Dominio;
using PokeIdleDeck.Painel.Dominio.Sessao;
using PokeIdleDeck.Painel.Persistencia;
using PokeIdleDeck.Painel.Registro;
using PokeIdleDeck.Painel.Tests.Dominio;
using Modelo = PokeIdleDeck.Painel.Dominio.Sessao.Sessao;

namespace PokeIdleDeck.Painel.Tests.Conta;

public sealed class AplicacaoContaAnalisesTests : IDisposable
{
    private const long T0 = 1795730000000;
    private const long Dia = 86_400_000;
    private const long Hora = 3_600_000;
    private readonly string _pasta = Path.Combine(Path.GetTempPath(), "painel-ana-" + Guid.NewGuid().ToString("N"));
    private readonly LogMemoria _log = new();
    private readonly BancoConta _banco;
    private readonly RepositorioSessoes _repo;
    private long _agora = T0;

    public AplicacaoContaAnalisesTests()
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

    private AplicacaoConta Criar(bool comCatalogo = true)
    {
        var app = new AplicacaoConta(_log, ConfigPainel.Padrao with { SessaoMinimaMs = 0 }, () => _agora);
        if (comCatalogo)
        {
            var (especies, itens) = CatalogoTests.Catalogos();
            app.DefinirCatalogos(especies, itens);
        }
        app.UsarRepositorio(_repo);
        return app;
    }

    private static JsonObject Welcome(Action<JsonObject>? estado = null)
    {
        var w = Fixture.Json("welcome.json").AsObject();
        estado?.Invoke(w["estado"]!.AsObject());
        return w;
    }

    private void Salvar(params Modelo[] sessoes)
    {
        foreach (var s in sessoes)
            _repo.Salvar(s);
    }

    private static Modelo Fechada(string slug, long inicio, Action<Modelo>? extra = null)
    {
        var s = Modelo.NovaSessao(slug, slug, inicio);
        s.Aberta = false;
        extra?.Invoke(s);
        return s;
    }

    [Fact]
    public void Simula_hunts_nao_visitadas_analisa_o_time_e_registra_o_pokemon_da_sessao()
    {
        var app = Criar();
        app.Receber(Welcome(), T0);
        _agora = T0 + 1000;
        app.Receber(Fixture.J("""{"t":"estado","estado":{"huntSlug":"geodude"}}"""), _agora);
        var m = app.Modelo();
        Assert.Equal(Fonte.Simulado, m.Ranking!.Linhas.First(l => l.Slug == "oddish").Fonte);
        Assert.Equal("Squirtle", m.Sessao?.Sugestao?.Nome);
        Assert.Equal(new PokemonDaSessao("1", 4, 5), app.Rastreador.SessaoAtual?.Pokemon);
        Assert.Equal(m.Recomendacao is { Vale: true } r ? r : null, m.Resumo.MelhorHunt);
    }

    [Fact]
    public void Entrega_a_sessao_as_outras_hunts_liberadas_e_o_historico_da_hunt_atual()
    {
        Salvar(Fechada("bellsprout", 0, s =>
        {
            s.Id = "antiga";
            s.MsAtivo = Hora;
            s.Abates = 100;
            s.XpPokemon = 800;
            s.Gold = 4100;
        }));
        var app = Criar();
        app.Receber(Welcome(e => e["level"] = 5), T0);
        app.Receber(Fixture.J("""{"t":"batalha","ev":[{"k":"hunt","slug":"bellsprout"}]}"""), T0 + 1000);
        var r = app.Modelo().Sessao!.Referencia;
        Assert.Single(r.Outras.Xp);
        Assert.Equal((800d, 100d, 4100d), (r.Historico!.Xp, r.Historico.Abates, r.Historico.Gold));
    }

    [Fact]
    public void Lista_as_melhores_hunts_simuladas_para_um_pokemon_do_time()
    {
        var app = Criar();
        app.Receber(Welcome(e => e["level"] = 10), T0);
        var r = app.MelhoresHuntsPara("2", "xp", 2);
        Assert.Equal(2, r.Count);
        Assert.True(r[0].Analise.XpPokemonH >= r[1].Analise.XpPokemonH);
        Assert.False(string.IsNullOrEmpty(r[0].Slug));
        Assert.Empty(app.MelhoresHuntsPara("999", "xp", 5));
        var lucro = app.MelhoresHuntsPara("2", "gold", 3);
        Assert.True(lucro[0].Analise.GoldH >= lucro[1].Analise.GoldH);
    }

    [Fact]
    public void Nao_indica_hunts_acima_do_nivel_do_treinador()
    {
        var app = Criar();
        app.Receber(Welcome(e => e["level"] = 5), T0);
        var r = app.MelhoresHuntsPara("2", "xp", 10);
        Assert.NotEmpty(r);
        Assert.All(r, h => Assert.True(h.Nivel <= 5));
        Assert.DoesNotContain("geodude", r.Select(h => h.Slug));
    }

    [Fact]
    public void Registra_os_dados_de_combate_do_ativo_uma_vez_e_o_resumo_completo_ao_fechar_a_sessao()
    {
        var app = Criar();
        app.Receber(Welcome(), 0);
        app.Receber(Fixture.J("""{"t":"batalha","ev":[{"k":"spawn","speciesId":69}]}"""), 1_000);
        app.Receber(Fixture.J("""{"t":"batalha","ev":[{"k":"ataque","por":"jogador","dano":50}]}"""), 2_000);
        app.Receber(Fixture.J("""{"t":"batalha","ev":[{"k":"morte","quem":"selvagem","xp":8,"ouro":41,"drops":[]}]}"""), 3_000);
        app.Receber(Fixture.J("""{"t":"estado","estado":{"gold":1}}"""), 3_500);
        app.Receber(Fixture.J("""{"t":"estado","estado":{"huntSlug":"geodude"}}"""), 4_000);

        var ativos = _log.Linhas.Where(l => l.Msg == "Dados de combate do ativo").ToList();
        var ativo = JsonSerializer.SerializeToNode(Assert.Single(ativos).Ctx)!;
        Assert.Equal(("1", 4, 5, false, false, 2), (ativo["id"]!.GetValue<string>(), ativo["speciesId"]!.GetValue<int>(), ativo["level"]!.GetValue<double>() is var lv ? (int)lv : 0,
            ativo["ivs"]!.GetValue<bool>(), ativo["stats"]!.GetValue<bool>(), ativo["golpes"]!.GetValue<int>()));

        var linha = _log.Linhas.Single(l => l.Msg == "Resumo da sessão");
        Assert.Equal(NivelLog.Info, linha.Nivel);
        var r = JsonSerializer.SerializeToNode(linha.Ctx)!;
        Assert.Equal("bellsprout", r["hunt"]!.GetValue<string>());
        Assert.Equal(1, r["huntNivel"]!.GetValue<double>());
        Assert.Equal("""{"id":"1","speciesId":4,"level":5,"nome":"Charmander"}""", r["pokemon"]!.ToJsonString());
        Assert.Equal(1, r["abates"]!.GetValue<int>());
        Assert.Equal(1, r["golpesPorAbate"]!.GetValue<double>());
        Assert.Equal(50, r["danoMedioCausado"]!.GetValue<double>());
        var f = r["fases"]!;
        Assert.Equal((1d, 1d, 1d, 1), (f["lutaS"]!.GetValue<double>(), f["deslocamentoS"]!.GetValue<double>(), f["esperaS"]!.GetValue<double>(), f["ondas"]!.GetValue<int>()));
        Assert.NotNull(r["simulado"]?["abatesH"]);
        Assert.NotNull(r["simulado"]?["golpesPorAbate"]);
        Assert.Null(r["tipoSazonal"]);
        var chaves = r.AsObject().Select(kv => kv.Key).ToList();
        Assert.Contains("tipoSazonal", chaves);
        Assert.Contains("xpPokemonH", chaves);
        Assert.Contains("lucroRealH", chaves);
        Assert.Contains("calibracao", chaves);
        Assert.DoesNotContain("curvaNivel", chaves);
    }

    [Fact]
    public void Avisa_que_o_tipo_mudou_desde_ontem_e_que_o_ativo_perdeu_o_bonus()
    {
        const long fim = 10 * Dia;
        Salvar(Fechada("bellsprout", fim - Dia - Hora, s => s.Sazonal = new SazonalDaSessao("FIRE", false)));
        var app = Criar();
        app.Receber(Welcome(e => e["diaSazonal"] = new JsonObject { ["tipo"] = "STEEL", ["fim"] = fim }), 0);
        var z = app.Modelo().Sazonal!;
        Assert.Equal(("STEEL", (long?)fim, false), (z.Tipo, z.Fim, z.AtivoDoTipo));
        Assert.Equal(new MudancaSazonal("FIRE", "STEEL", fim - Dia), z.Mudanca);
        Assert.Equal(EfeitoSazonal.Perdeu, z.EfeitoAtivo);
        Assert.Null(z.DoTipo);
    }

    [Fact]
    public void Aponta_o_pokemon_do_time_que_e_do_tipo_do_dia_e_a_melhor_hunt_dele()
    {
        var app = Criar();
        app.Receber(Welcome(e =>
        {
            e["level"] = 20;
            e["diaSazonal"] = new JsonObject { ["tipo"] = "WATER", ["fim"] = 10 * Dia };
        }), 0);
        var d = app.Modelo().Sazonal!.DoTipo!;
        Assert.Equal("2", d.Pokemon.Id.Texto);
        Assert.True(d.XpH > 0);
        Assert.False(string.IsNullOrEmpty(d.HuntNome));
        Assert.True(d.AtivoXpH > 0);
    }

    [Fact]
    public void Sem_dia_sazonal_conhecido_nao_ha_resumo()
    {
        var app = Criar();
        app.Receber(Welcome(), 0);
        Assert.Null(app.Modelo().Sazonal);
    }

    [Fact]
    public void Projeta_a_sessao_antiga_para_o_nivel_de_hoje_no_ranking_e_no_historico()
    {
        var antiga = Fechada("bellsprout", 0, s =>
        {
            s.MsAtivo = Hora;
            s.Abates = 300;
            s.XpPokemon = 2400;
            s.Pokemon = new PokemonDaSessao("1", 4, 3);
            s.Sazonal = new SazonalDaSessao(null, false);
        });
        Salvar(antiga);
        var app = Criar();
        app.Receber(Welcome(), 0);
        var linha = app.Modelo().Ranking!.Linhas.First(l => l.Slug == "bellsprout");
        Assert.Equal((1, 1), (linha.Projecao!.Sessoes, linha.Projecao.Reconstruidas));
        Assert.True(linha.Projecao.AbatesH > 0);
        var p = app.ProjecoesPorSessao[antiga.Id];
        Assert.Equal(((double?)3, (double?)5, true), (p.NivelEpoca, p.NivelAgora, p.Reconstruida));
        Assert.True(p.AbatesHAgora > 0);
    }

    [Fact]
    public void No_ranking_a_sessao_de_outro_pokemon_e_projetada_para_o_pokemon_ativo()
    {
        var deOutro = Fechada("geodude", 0, s =>
        {
            s.MsAtivo = Hora;
            s.Abates = 300;
            s.Pokemon = new PokemonDaSessao("2", 7, 8);
            s.Sazonal = new SazonalDaSessao(null, false);
        });
        Salvar(deOutro);
        var app = Criar();
        app.Receber(Welcome(), 0);
        var linha = app.Modelo().Ranking!.Linhas.First(l => l.Slug == "geodude");
        var propria = app.ProjecoesPorSessao[deOutro.Id];
        Assert.Equal(8, propria.NivelAgora);
        Assert.True(linha.Projecao!.AbatesH < propria.AbatesHAgora / 2);
    }

    private static void Perto(double esperado, double? real)
    {
        Assert.NotNull(real);
        Assert.True(Math.Abs(esperado - real!.Value) <= 1e-9 * Math.Max(1, Math.Abs(esperado)), $"esperado {esperado}, veio {real}");
    }

    private static Fonte FonteDe(string s) => s switch
    {
        "real" => Fonte.Real,
        "real-pouca-amostra" => Fonte.RealPoucaAmostra,
        "simulado" => Fonte.Simulado,
        "estimado" => Fonte.Estimado,
        _ => Fonte.Teorico,
    };

    [Fact]
    public void Ranking_bate_com_a_extensao()
    {
        var esperado = Fixture.Json("ranking-extensao.json");
        foreach (var s in Fixture.Json("ranking-sessoes.json").AsArray())
            _repo.Salvar(JsonSessao.Desserializar(s!.ToJsonString())!);
        var app = Criar();
        var welcome = Welcome(e =>
        {
            e["diaSazonal"] = esperado["diaSazonal"]!.DeepClone();
            e["level"] = esperado["nivelTreinador"]!.DeepClone();
        });
        app.Receber(welcome, T0);
        foreach (var b in Fixture.Json("batalha-bellsprout.json").AsArray())
        {
            var em = T0 + b!["em"]!.GetValue<long>();
            app.Receber(new JsonObject { ["t"] = b["t"]!.DeepClone(), ["ev"] = b["ev"]!.DeepClone() }, em);
            _agora = em;
        }
        Assert.Equal(esperado["agora"]!.GetValue<long>(), _agora);
        var m = app.Modelo();
        var r = m.Ranking!;

        var linhas = esperado["ranking"]!.AsArray();
        Assert.Equal(linhas.Select(l => l!["slug"]!.GetValue<string>()), r.Linhas.Select(l => l.Slug));
        foreach (var (e, l) in linhas.Zip(r.Linhas))
        {
            Assert.Equal(FonteDe(e!["fonte"]!.GetValue<string>()), l.Fonte);
            Perto(e["xpH"]!.GetValue<double>(), l.XpH);
            Perto(e["xpTimeH"]!.GetValue<double>(), l.XpTimeH);
            Perto(e["goldH"]!.GetValue<double>(), l.GoldH);
            Perto(e["lucroH"]!.GetValue<double>(), l.LucroH);
            Perto(e["abatesH"]!.GetValue<double>(), l.AbatesH);
            Assert.Equal(e["sessoes"]!.GetValue<int>(), l.Sessoes);
            Assert.Equal(FonteDe(e["medido"]!["fonte"]!.GetValue<string>()), l.Medido!.Fonte);
            Assert.Equal(e["medido"]!["msAtivo"]!.GetValue<long>(), l.Medido.MsAtivo);
            Perto(e["medido"]!["abatesH"]!.GetValue<double>(), l.Medido.AbatesH);
            Perto(e["projecao"]!["abatesH"]!.GetValue<double>(), l.Projecao!.AbatesH);
            Assert.Equal((e["projecao"]!["sessoes"]!.GetValue<int>(), e["projecao"]!["reconstruidas"]!.GetValue<int>()), (l.Projecao.Sessoes, l.Projecao.Reconstruidas));
        }
        Perto(esperado["fatorEficiencia"]!.GetValue<double>(), r.FatorEficiencia);
        Perto(esperado["calibracao"]!["fator"]!.GetValue<double>(), r.Calibracao?.Fator);
        Assert.Equal(esperado["calibracao"]!["sessoes"]!.GetValue<int>(), r.Calibracao!.Sessoes);

        var outras = esperado["sessao"]!["outras"]!;
        var ref_ = m.Sessao!.Referencia.Outras;
        void Lista(string k, IReadOnlyList<double> v)
        {
            var e = outras[k]!.AsArray().Select(x => x!.GetValue<double>()).ToList();
            Assert.Equal(e.Count, v.Count);
            foreach (var (a, b) in e.Zip(v))
                Perto(a, b);
        }
        Lista("xp", ref_.Xp);
        Lista("lucro", ref_.Lucro);
        Lista("gold", ref_.Gold);
        Lista("abates", ref_.Abates);
        Assert.Equal(esperado["sessao"]!["sugestao"]?.GetValue<string>(), m.Sessao.Sugestao?.Id.Texto);

        var z = esperado["sazonal"]!;
        var mz = m.Sazonal!;
        Assert.Equal(new MudancaSazonal(z["mudanca"]!["de"]!.GetValue<string>(), z["mudanca"]!["para"]!.GetValue<string>(), z["mudanca"]!["desde"]!.GetValue<long>()), mz.Mudanca);
        Assert.Equal(EfeitoSazonal.Perdeu, mz.EfeitoAtivo);
        Assert.Equal("perdeu", z["efeitoAtivo"]!.GetValue<string>());
        var dt = z["doTipo"]!;
        Assert.Equal((dt["pokemon"]!.GetValue<string>(), dt["huntSlug"]!.GetValue<string>(), dt["ativoHuntNome"]!.GetValue<string>()),
            (mz.DoTipo!.Pokemon.Id.Texto, mz.DoTipo.HuntSlug, mz.DoTipo.AtivoHuntNome));
        Perto(dt["xpH"]!.GetValue<double>(), mz.DoTipo.XpH);
        Perto(dt["ativoXpH"]!.GetValue<double>(), mz.DoTipo.AtivoXpH);
        Assert.Equal(mz.Mudanca, m.AvisoSazonal);

        var rec = esperado["recomendacao"]!;
        Assert.Equal(rec["melhor"]!.GetValue<string>(), m.Recomendacao!.Melhor.Slug);
        Perto(rec["ganho"]!.GetValue<double>(), m.Recomendacao.Ganho);
        Assert.Equal((rec["vale"]!.GetValue<bool>(), rec["jaEsta"]!.GetValue<bool>()), (m.Recomendacao.Vale, m.Recomendacao.JaEsta));
        Assert.Equal(rec["motivos"]!.AsArray().Select(x => x!.GetValue<string>()), m.Recomendacao.Motivos);
        Assert.Null(m.Resumo.MelhorHunt);
        Assert.Equal(esperado["nivelTreinador"]!.GetValue<double>(), m.NivelTreinador);
    }

    [Fact]
    public void Sem_catalogo_o_ranking_usa_estimado_ou_teorico_e_simula_quando_o_catalogo_chega()
    {
        var app = Criar(comCatalogo: false);
        app.Receber(Welcome(e => e["diaSazonal"] = new JsonObject { ["tipo"] = "WATER", ["fim"] = T0 + Hora }), T0);
        var sem = app.Modelo();
        Assert.All(sem.Ranking!.Linhas, l => Assert.Contains(l.Fonte, new[] { Fonte.Estimado, Fonte.Teorico }));
        Assert.Null(sem.Sazonal!.DoTipo);
        var (especies, itens) = CatalogoTests.Catalogos();
        app.DefinirCatalogos(especies, itens);
        Assert.All(app.Modelo().Ranking!.Linhas, l => Assert.Equal(Fonte.Simulado, l.Fonte));
    }

    [Fact]
    public void Deltas_de_estado_em_rajada_recalculam_uma_vez_a_cada_10s()
    {
        var app = Criar();
        app.Receber(Welcome(), T0);
        app.Modelo();
        Assert.Equal(1, app.CalculosDeAnalise);
        for (var i = 0; i < 50; i++)
        {
            _agora = T0 + i * 100;
            app.Receber(Fixture.J($$$"""{"t":"estado","estado":{"gold":{{{i}}}}}"""), _agora);
            app.Modelo();
        }
        Assert.Equal(1, app.CalculosDeAnalise);
        _agora = T0 + 10_000;
        app.Receber(Fixture.J("""{"t":"estado","estado":{"gold":99}}"""), _agora);
        app.Modelo();
        app.Modelo();
        Assert.Equal(2, app.CalculosDeAnalise);
    }

    [Fact]
    public void Delta_dentro_da_janela_recalcula_quando_ela_fecha_mesmo_sem_outro_delta()
    {
        var app = Criar();
        app.Receber(Welcome(), T0);
        app.Modelo();
        _agora = T0 + 3_000;
        app.Receber(Fixture.J("""{"t":"estado","estado":{"gold":7}}"""), _agora);
        app.Modelo();
        Assert.Equal(1, app.CalculosDeAnalise);
        _agora = T0 + 10_000;
        app.Modelo();
        Assert.Equal(2, app.CalculosDeAnalise);
        app.Modelo();
        Assert.Equal(2, app.CalculosDeAnalise);
    }

    [Fact]
    public void Modelo_informa_a_hunt_atual_e_se_ha_ativo_sem_sessao_ao_vivo()
    {
        var app = Criar();
        app.Receber(Welcome(), T0);
        var m = app.Modelo();
        Assert.Equal(("bellsprout", true), (m.HuntAtual, m.TemAtivo));
    }

    [Fact]
    public void Sem_nivel_ou_sem_ativo_o_modelo_sai_sem_recomendacao_de_liberadas_nem_dica_do_tipo()
    {
        var semNivel = Criar();
        semNivel.Receber(Welcome(e =>
        {
            e.Remove("level");
            e["diaSazonal"] = new JsonObject { ["tipo"] = "WATER", ["fim"] = T0 + Hora };
        }), T0);
        var m = semNivel.Modelo();
        Assert.Null(m.NivelTreinador);
        Assert.Null(m.Recomendacao);
        Assert.Null(m.Sazonal!.DoTipo);
        Assert.NotNull(m.Ranking);

        var semAtivo = Criar();
        semAtivo.Receber(Welcome(e =>
        {
            e.Remove("activeId");
            e["pokemons"] = new JsonArray();
            e["diaSazonal"] = new JsonObject { ["tipo"] = "WATER", ["fim"] = T0 + Hora };
        }), T0);
        var a = semAtivo.Modelo();
        Assert.Null(a.Recomendacao);
        Assert.Null(a.Resumo.MelhorHunt);
        Assert.All(a.Ranking!.Linhas, l => Assert.NotEqual(Fonte.Simulado, l.Fonte));
        Assert.Null(a.Sazonal!.EfeitoAtivo);
    }

    [Fact]
    public void Aviso_sazonal_confirmado_nao_volta_e_fica_no_banco()
    {
        const long fim = 10 * Dia;
        Salvar(Fechada("bellsprout", fim - Dia - Hora, s => s.Sazonal = new SazonalDaSessao("FIRE", false)));
        var welcome = Welcome(e => e["diaSazonal"] = new JsonObject { ["tipo"] = "STEEL", ["fim"] = fim });
        var app = Criar();
        app.Receber(welcome.DeepClone(), 0);
        var aviso = app.Modelo().AvisoSazonal!;
        Assert.Equal(fim - Dia, aviso.Desde);
        app.ConfirmarAvisoSazonal(aviso.Desde);
        var depois = app.Modelo();
        Assert.Null(depois.AvisoSazonal);
        Assert.NotNull(depois.Sazonal!.Mudanca);
        Assert.Equal((fim - Dia).ToString(System.Globalization.CultureInfo.InvariantCulture), _banco.LerMeta(AplicacaoConta.ChaveSazonalVisto));

        var outra = Criar();
        outra.Receber(welcome.DeepClone(), 0);
        Assert.Null(outra.Modelo().AvisoSazonal);
    }

    [Fact]
    public void Meta_do_treinador_usa_o_ritmo_simulado_antes_de_5_min()
    {
        var app = Criar();
        app.Receber(Welcome(), T0);
        _agora = T0 + 30_000;
        app.Receber(Fixture.J("""{"t":"batalha","ev":[{"k":"morte","quem":"selvagem","xp":5,"ouro":10}]}"""), _agora);
        var m = app.Modelo();
        Assert.True(m.Sessao!.Taxas.MsAtivo < 300_000);
        Assert.NotNull(m.Meta!.MsAte);

        var semCatalogo = Criar(comCatalogo: false);
        semCatalogo.Receber(Welcome(), T0);
        semCatalogo.Receber(Fixture.J("""{"t":"batalha","ev":[{"k":"morte","quem":"selvagem","xp":5,"ouro":10}]}"""), _agora);
        Assert.Null(semCatalogo.Modelo().Meta!.MsAte);
    }
}
