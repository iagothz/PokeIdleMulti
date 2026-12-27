using System.Text.Json.Nodes;
using PokeIdleDeck.Painel.Dominio.Sessao;
using PokeIdleDeck.Painel.Registro;
using static PokeIdleDeck.Painel.Tests.Fixture;
using Modelo = PokeIdleDeck.Painel.Dominio.Sessao.Sessao;

namespace PokeIdleDeck.Painel.Tests.Dominio.Sessao;

public class RastreadorSessaoTests
{
    internal static (RastreadorSessao R, List<Modelo> Salvas, LogMemoria Log) Criar(long sessaoMinimaMs = 0, long pausaMaximaMs = 60_000, Action<Modelo>? aoSalvar = null)
    {
        var salvas = new List<Modelo>();
        var log = new LogMemoria();
        var r = new RastreadorSessao(
            new OpcoesRastreador(pausaMaximaMs, sessaoMinimaMs, () => 999_999, aoSalvar ?? salvas.Add, slug => slug == "geodude" ? "Geodude" : null),
            log);
        return (r, salvas, log);
    }

    internal static void Reproduzir(RastreadorSessao r)
    {
        foreach (var m in Json("batalha-bellsprout.json").AsArray())
            r.ProcessarEventos(m!["ev"]!.AsArray().ToList(), (long)m["em"]!);
    }

    private static List<JsonNode?> Ev(params string[] json) => json.Select(j => JsonNode.Parse(j)).ToList();

    private static Dictionary<string, int> Mapa(params (string, int)[] itens) => itens.ToDictionary(i => i.Item1, i => i.Item2);

    [Fact]
    public void Conta_a_sessao_do_mesmo_jeito_que_o_painel_SESSAO_do_jogo()
    {
        var (r, _, _) = Criar();
        Reproduzir(r);
        var s = r.SessaoAtual!;
        Assert.Equal(("bellsprout", "Bellsprout"), (s.HuntSlug, s.HuntNome));
        Assert.Equal((3, 24d, 24d, 123d), (s.Abates, s.XpTreinador, s.XpPokemon, s.Gold));
        Assert.Equal((1, 1, 0), (s.Capturas, s.ShiniesVistos, s.Shinies));
        Assert.Equal(Mapa(("1", 1), ("2", 1)), s.Bolas);
        Assert.Equal(Mapa(("11", 1)), s.Pocoes);
        Assert.Equal(Mapa(("12", 1)), s.Revives);
        Assert.Equal(Mapa(("69", 2)), s.Spawns);
        Assert.Equal(2, s.Drops.Count);
        Assert.Equal(new DropSessao("Bronze Boss Token", 1), s.Drops["70000"]);
        Assert.Equal(new DropSessao("Seed", 2), s.Drops["nome:Seed"]);
        Assert.Equal(1, r.EventosInvalidos);
    }

    [Fact]
    public void Conta_como_ativo_so_o_tempo_ate_a_pausa_maxima_entre_eventos()
    {
        var (r, _, _) = Criar(pausaMaximaMs: 60_000);
        Reproduzir(r);
        Assert.Equal(8000 + 60_000 + 30_000, r.SessaoAtual!.MsAtivo);
    }

    [Fact]
    public void Ignora_eventos_de_combate_sem_hunt_definida()
    {
        var (r, _, _) = Criar();
        r.ProcessarEventos(Ev("""{"k":"morte","quem":"selvagem","xp":8,"ouro":41,"drops":[]}"""), 10);
        Assert.Null(r.SessaoAtual);
    }

    [Fact]
    public void Salva_ao_trocar_de_hunt_e_descarta_sessoes_curtas()
    {
        var (r, salvas, log) = Criar(sessaoMinimaMs: 50_000);
        Reproduzir(r);
        r.DefinirHunt("geodude", null, 240_000);
        var s = Assert.Single(salvas);
        Assert.Equal(("bellsprout", false, 3), (s.HuntSlug, s.Aberta, s.Abates));
        Assert.Equal(240_000, s.Fim);
        Assert.Equal(("geodude", "Geodude"), (r.SessaoAtual!.HuntSlug, r.SessaoAtual.HuntNome));
        r.ProcessarEventos(Ev("""{"k":"spawn","speciesId":74}"""), 241_000);
        r.DefinirHunt(null, null, 242_000);
        Assert.Single(salvas);
        Assert.Contains("Sessão curta descartada", log.Mensagens(NivelLog.Info));
    }

    [Fact]
    public void Faz_checkpoint_de_sessoes_abertas_e_mantem_a_mesma_hunt_sem_reiniciar()
    {
        var (r, salvas, _) = Criar(sessaoMinimaMs: 1000);
        Reproduzir(r);
        r.DefinirHunt("bellsprout");
        r.Checkpoint();
        var s = Assert.Single(salvas);
        Assert.Equal((true, 3), (s.Aberta, s.Abates));
        Assert.Equal(r.SessaoAtual!.Id, s.Id);
    }

    [Fact]
    public void Nao_faz_checkpoint_de_sessao_abaixo_do_minimo_nem_sem_sessao()
    {
        var (r, salvas, _) = Criar(sessaoMinimaMs: 10_000_000);
        r.Checkpoint();
        Reproduzir(r);
        r.Checkpoint();
        Assert.Empty(salvas);
    }

    [Fact]
    public void Contem_falhas_ao_salvar()
    {
        var (r, _, log) = Criar(aoSalvar: _ => throw new IOException("disco cheio"));
        Reproduzir(r);
        r.Encerrar("teste");
        Assert.NotEmpty(log.Mensagens(NivelLog.Error));
    }

    [Fact]
    public void Conta_golpes_recebidos_dos_selvagens_sem_contar_como_tempo_ativo()
    {
        var (r, _, _) = Criar();
        r.DefinirHunt("bellsprout", "Bellsprout", 0);
        r.ProcessarEventos(Ev("""{"k":"spawn","speciesId":69}"""), 1000);
        r.ProcessarEventos(
            Ev(
                """{"k":"ataque","por":"selvagem","slot":3,"tipo":"GRASS","dano":120,"ef":2}""",
                """{"k":"ataque","por":"selvagem","slot":3,"tipo":"GRASS","dano":30,"ef":0.5}""",
                """{"k":"ataque","por":"selvagem","slot":4,"tipo":"POISON","dano":200,"ef":4}""",
                """{"k":"ataque","por":"jogador","slot":3,"tipo":"FIRE","dano":622,"ef":2.5}""",
                """{"k":"ataque","por":"selvagem","dano":"x","ef":"y"}"""),
            50_000);
        var s = r.SessaoAtual!;
        Assert.Equal((4, 2, 350d, 0L), (s.GolpesRecebidos, s.GolpesSuperEfetivos, s.DanoRecebido, s.MsAtivo));
    }

    [Fact]
    public void Conta_desmaios_do_seu_pokemon_xp_perdido_e_fugas_de_captura()
    {
        var (r, _, _) = Criar();
        r.DefinirHunt("bellsprout", "Bellsprout", 0);
        r.ProcessarEventos(
            Ev(
                """{"k":"morte","quem":"jogador"}""",
                """{"k":"morte","quem":"jogador"}""",
                """{"k":"xpPerdido","qtd":150}""",
                """{"k":"xpPerdido","qtd":-5}""",
                """{"k":"xpPerdido","qtd":"x"}""",
                """{"k":"fugiu","nome":"Bellsprout","level":3}""",
                """{"k":"capturado","pokemon":{}}"""),
            1000);
        var s = r.SessaoAtual!;
        Assert.Equal((2, 150d, 1, 1), (s.Desmaios, s.XpPerdido, s.Fugas, s.Capturas));
    }

    [Fact]
    public void Mede_fases_golpes_dados_e_dano_causado_pelo_seu_pokemon()
    {
        var (r, _, _) = Criar();
        r.DefinirHunt("bellsprout", "Bellsprout", 0);
        r.ProcessarEventos(Ev("""{"k":"spawn","speciesId":69}"""), 0);
        r.ProcessarEventos(Ev("""{"k":"ataque","por":"jogador","dano":300,"ef":2}"""), 2_000);
        r.ProcessarEventos(Ev("""{"k":"ataque","por":"jogador","dano":200,"ef":1}"""), 3_000);
        r.ProcessarEventos(Ev("""{"k":"morte","quem":"selvagem","xp":8,"ouro":41,"drops":[]}"""), 4_000);
        r.ProcessarEventos(Ev("""{"k":"spawn","speciesId":69}"""), 7_000);
        var s = r.SessaoAtual!;
        Assert.Equal((2, 500d), (s.GolpesDados, s.DanoCausado));
        Assert.Equal(new Fases(2_000, 2_000, 3_000, 2), s.Fases);
    }

    [Fact]
    public void Soma_o_gold_das_capturas_vendidas_automaticamente()
    {
        var (r, _, _) = Criar();
        r.DefinirHunt("bellsprout", "Bellsprout", 0);
        r.ProcessarEventos(
            Ev(
                """{"k":"capturado","pokemon":{},"vendidoAuto":1500}""",
                """{"k":"capturado","pokemon":{},"vendidoAuto":"x"}""",
                """{"k":"capturado","pokemon":{}}"""),
            1000);
        Assert.Equal((3, 1500d), (r.SessaoAtual!.Capturas, r.SessaoAtual.VendasAuto));
    }

    [Fact]
    public void Registra_o_dia_sazonal_visto_no_inicio_da_sessao()
    {
        var (r, _, _) = Criar();
        r.RegistrarSazonal(new SazonalDaSessao("FIRE", true));
        Assert.Null(r.SessaoAtual);
        r.DefinirHunt("bellsprout", "Bellsprout", 0);
        r.RegistrarSazonal(new SazonalDaSessao("FIRE", true));
        r.RegistrarSazonal(new SazonalDaSessao("FIRE", true));
        Assert.Equal(new SazonalDaSessao("FIRE", true), r.SessaoAtual!.Sazonal);
    }

    [Fact]
    public void Registra_o_primeiro_pokemon_ativo_visto_na_sessao()
    {
        var (r, _, _) = Criar();
        r.RegistrarPokemon(new PokemonDaSessao("9", 4, 30));
        Assert.Null(r.SessaoAtual);
        r.DefinirHunt("bellsprout", "Bellsprout", 0);
        r.RegistrarPokemon(new PokemonDaSessao("9", 4, 30));
        r.RegistrarPokemon(new PokemonDaSessao("10", 7, 50));
        Assert.Equal(new PokemonDaSessao("9", 4, 30), r.SessaoAtual!.Pokemon);
    }

    [Fact]
    public void Acompanha_o_nivel_final_do_mesmo_pokemon_ao_longo_da_sessao()
    {
        var (r, _, _) = Criar();
        r.DefinirHunt("bellsprout", "Bellsprout", 0);
        r.RegistrarPokemon(new PokemonDaSessao("9", 6, 207));
        r.RegistrarPokemon(new PokemonDaSessao("9", 6, 209));
        r.RegistrarPokemon(new PokemonDaSessao("9", 6, 211));
        r.RegistrarPokemon(new PokemonDaSessao("10", 7, 300));
        Assert.Equal(new PokemonDaSessao("9", 6, 207, 211), r.SessaoAtual!.Pokemon);
    }

    [Fact]
    public void Registra_tokens_gastos_ao_entrar_num_boss_como_o_jogo()
    {
        var (r, _, _) = Criar();
        r.DefinirHunt("bellsprout", "Bellsprout", 0);
        r.ProcessarEventos(Ev("""{"k":"bossEntrou"}""", """{"k":"bossEntrou","entrada":{"itemId":70011,"qtd":3}}"""), 1000);
        Assert.Equal(Mapa(("70000", 1), ("70011", 3)), r.SessaoAtual!.Tokens);
    }

    [Fact]
    public void Rejeita_ids_invalidos_de_consumiveis()
    {
        var (r, _, _) = Criar();
        r.DefinirHunt("bellsprout", "Bellsprout", 0);
        r.ProcessarEventos(Ev("""{"k":"cura","itemId":"abc"}""", """{"k":"cura","itemId":-1}""", """{"k":"revive"}""", """{"k":"bola","ballId":1.5}"""), 1);
        var s = r.SessaoAtual!;
        Assert.Empty(s.Pocoes);
        Assert.Empty(s.Revives);
        Assert.Empty(s.Bolas);
    }

    [Fact]
    public void Completa_sessoes_da_versao_1_com_os_campos_novos_zerados()
    {
        var antiga = JsonSessao.Desserializar("""
            {"id":"bellsprout-0","schemaVersion":1,"huntSlug":"bellsprout","huntNome":"Bellsprout","inicio":0,"fim":0,"msAtivo":0,
             "xpTreinador":0,"xpPokemon":0,"gold":0,"abates":0,"capturas":0,"shiniesVistos":0,"shinies":0,
             "bolas":{},"pocoes":{},"revives":{},"drops":{},"spawns":{},"aberta":true}
            """)!;
        var s = Modelo.Normalizar(antiga);
        Assert.Equal(Modelo.VersaoSessao, s.SchemaVersion);
        Assert.Equal((0, 0, 0d, 0, 0d, 0, 0, 0d), (s.GolpesRecebidos, s.GolpesSuperEfetivos, s.DanoRecebido, s.Desmaios, s.XpPerdido, s.Fugas, s.GolpesDados, s.DanoCausado));
        Assert.Empty(s.Tokens);
        Assert.Equal(Fases.Zeradas, s.Fases);
        Assert.Empty(s.Trechos);
        Assert.Equal("bellsprout", s.HuntSlug);
    }

    [Fact]
    public void Mantem_sessoes_atuais_intactas()
    {
        var atual = Modelo.NovaSessao("x", "X", 5);
        atual.GolpesRecebidos = 7;
        atual.Tokens["70000"] = 2;
        Assert.Equal(JsonSessao.Serializar(atual), JsonSessao.Serializar(Modelo.Normalizar(atual)));
    }

    [Fact]
    public void Conta_o_tempo_desde_o_ultimo_evento_ate_agora_com_o_teto_da_pausa()
    {
        var (r, _, _) = Criar(pausaMaximaMs: 60_000);
        Assert.Null(r.SessaoAoVivo(0));
        r.DefinirHunt("bellsprout", "Bellsprout", 0);
        r.ProcessarEventos(Ev("""{"k":"spawn","speciesId":69}"""), 0);
        r.ProcessarEventos(Ev("""{"k":"morte","quem":"selvagem","xp":8,"ouro":41,"drops":[]}"""), 10_000);
        Assert.Equal(10_000, r.SessaoAtual!.MsAtivo);
        var vivo = r.SessaoAoVivo(25_000)!;
        Assert.Equal(25_000, vivo.MsAtivo);
        Assert.Equal(15_000, vivo.Fases.EsperaMs);
        Assert.Equal(70_000, r.SessaoAoVivo(500_000)!.MsAtivo);
        Assert.Equal(10_000, r.SessaoAtual!.MsAtivo);
    }

    [Fact]
    public void Sem_eventos_de_combate_ainda_o_tempo_ao_vivo_e_zero()
    {
        var (r, _, _) = Criar();
        r.DefinirHunt("bellsprout", "Bellsprout", 0);
        Assert.Equal(0, r.SessaoAoVivo(30_000)!.MsAtivo);
    }
}
