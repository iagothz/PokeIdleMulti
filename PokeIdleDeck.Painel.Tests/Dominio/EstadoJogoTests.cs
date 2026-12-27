using PokeIdleDeck.Painel.Dominio;
using PokeIdleDeck.Painel.Registro;
using static PokeIdleDeck.Painel.Tests.Fixture;

namespace PokeIdleDeck.Painel.Tests.Dominio;

public class EstadoJogoTests
{
    private readonly LogMemoria _log = new();

    [Fact]
    public void Le_pokedex_automacoes_nativas_e_VIP_do_jogador()
    {
        var estado = new EstadoJogo(_log);
        estado.AplicarMensagem(J("""
            {"t":"welcome","estado":{"cheio":true,"nick":"a",
              "pokedex":{"1":{"k":3,"c":1},"4":{"k":9,"c":0},"x":{"c":5},"7":"lixo"},
              "automation":{"autoBallSemParar":1,"autoRevive":true,"ballIds":[1,"2",-3],"hpLimiar":0.4},
              "loja":{"vip":true}}}
            """));
        var j = estado.Jogador()!;
        Assert.Equal(new[] { 1 }, j.EspeciesCapturadas.ToArray());
        Assert.False(j.Automacao.AutoBallSemParar);
        Assert.False(j.Automacao.AutoBallAteCapturar);
        Assert.True(j.Automacao.AutoRevive);
        Assert.Equal(new long[] { 1, 2 }, j.Automacao.BallIds);
        Assert.Equal(0.4, j.Automacao.HpLimiar);
        Assert.True(j.Vip);
    }

    [Fact]
    public void Usa_padroes_quando_pokedex_e_automacoes_nao_vieram()
    {
        var estado = new EstadoJogo(_log);
        estado.AplicarMensagem(J("""{"t":"welcome","estado":{"cheio":true,"nick":"a"}}"""));
        var j = estado.Jogador()!;
        Assert.Empty(j.EspeciesCapturadas);
        Assert.False(j.Automacao.AutoBallAteCapturar);
        Assert.Empty(j.Automacao.BallIds);
        Assert.False(j.Vip);
    }

    [Fact]
    public void Le_o_welcome_hunts_validas_tabela_de_tipos_bolas_e_jogador()
    {
        var estado = new EstadoJogo(_log);
        Assert.Equal(ResultadoAplicacao.Welcome, estado.AplicarMensagem(Json("welcome.json")));
        Assert.True(estado.RecebeuWelcome);
        Assert.Equal(new[] { "bellsprout", "oddish", "geodude" }, estado.Hunts.Select(h => h.Slug));
        Assert.Equal(new[] { new EspecieHunt(74, 4) }, estado.HuntPorSlug("geodude")!.Especies);
        Assert.Equal(2, estado.TabelaTipos["FIRE"]["GRASS"]);
        Assert.Equal(300, estado.Bolas[2].PriceGold);
        Assert.Equal(10, estado.ItensJogo[90001].NpcPrice);
        var j = estado.Jogador()!;
        Assert.Equal(("Iagoths", 4d, "1", "bellsprout", false), (j.Nick, j.Level, j.ActiveId, j.HuntSlug, j.NoCentro));
        Assert.Equal(4, estado.PokemonAtivo()!.SpeciesId);
        Assert.Contains(_log.Mensagens(NivelLog.Warn), m => m.Contains("Hunts ignoradas"));
    }

    [Fact]
    public void Acha_o_pokemon_ativo_e_o_nivel_no_formato_real_do_jogo()
    {
        var estado = new EstadoJogo(_log);
        estado.AplicarMensagem(J("""
            {"t":"welcome","estado":{"cheio":true,"nick":"a","activeId":77,
              "pokemons":[{"id":76,"speciesId":1,"level":10},{"id":77,"speciesId":4,"level":200}]}}
            """));
        Assert.Equal(("77", 200d), (estado.PokemonAtivo()!.Id.Texto, estado.PokemonAtivo()!.Level));
        estado.AplicarMensagem(J("""{"t":"estado","estado":{"pkMud":[{"id":77,"speciesId":4,"level":201}]}}"""));
        Assert.Equal(201, estado.PokemonAtivo()!.Level);
        Assert.Equal(2, estado.Jogador()!.Pokemons.Count);
        estado.AplicarMensagem(J("""{"t":"estado","estado":{"pkFora":[76]}}"""));
        Assert.Equal(new[] { "77" }, estado.Jogador()!.Pokemons.Select(p => p.Id.Texto));
    }

    [Fact]
    public void Le_dados_de_combate_dos_pokemons_e_parametros_de_combate_e_captura_do_welcome()
    {
        var estado = new EstadoJogo(_log);
        var p0 = estado.ParametrosCombate;
        Assert.Equal((1.5, 5d, 1.8, 1d), (p0.AmpliacaoHunt, p0.MultHpSelvagem, p0.MultDanoSelvagem, p0.MultDanoExtra));
        estado.AplicarMensagem(J("""
            {"t":"welcome","ampliacaoHunt":2,"multHpSelvagem":"4","multDanoSelvagem":"x","chanceShiny":0.001,
             "captura":{"base":0.01,"piso":0.002,"teto":0.2,"raridadeDiv":20},
             "catalogoBolas":[{"id":3,"name":"Ultra","priceGold":800,"catchRate":3}],
             "estado":{"nick":"a","activeId":1,"pokemons":[{
               "id":1,"speciesId":4,"level":30,
               "ivs":{"hp":10,"atk":20,"def":"x","spAtk":32,"spDef":1,"speed":15},
               "quality":1.3,"potencia":2,"shiny":true,"refino":{"atk":5},
               "stats":{"hp":90,"atk":80,"def":70,"spAtk":60,"spDef":50,"speed":40},
               "maxHp":1080,"tmElemental":"water","tmFisico":true,"tmAoe":1}]}}
            """));
        var p = estado.ParametrosCombate;
        Assert.Equal((2d, 4d, 1.8), (p.AmpliacaoHunt, p.MultHpSelvagem, p.MultDanoSelvagem));
        Assert.Equal(0.001, estado.ChanceShiny);
        Assert.Equal(new ParametrosCaptura(0.01, 0.002, 0.2, 20), estado.Captura);
        Assert.Equal(3, estado.Bolas[3].CatchRate);
        var a = estado.PokemonAtivo()!;
        Assert.Equal(new Stats(10, 20, null, 32, 1, 15), a.Ivs);
        Assert.Equal(1.3, a.Quality);
        Assert.Equal(2, a.Potencia);
        Assert.Equal(new Stats(null, 5, null, null, null, null), a.Refino);
        Assert.Equal(80, a.Stats!.Atk);
        Assert.Equal(1080, a.MaxHp);
        Assert.Equal("WATER", a.TmElemental);
        Assert.True(a.TmFisico);
        Assert.True(a.TmAoe);
    }

    [Fact]
    public void Inclui_o_dia_sazonal_e_o_Shield_do_Novato_nos_parametros_de_combate()
    {
        var estado = new EstadoJogo(_log);
        estado.AplicarMensagem(J("""
            {"t":"welcome","estado":{"nick":"a","level":209,"diaSazonal":{"tipo":"FIRE","fim":123},
              "loja":{"medianaServidor":520,"alvoAtrasados":100}}}
            """));
        Assert.Equal(("FIRE", true), (estado.ParametrosCombate.TipoSazonal, estado.ParametrosCombate.EscudoSazonal));
        estado.AplicarMensagem(J("""{"t":"estado","estado":{"level":600,"loja":{"alvoAtrasados":1296}}}"""));
        Assert.False(estado.ParametrosCombate.EscudoSazonal);
        Assert.Equal(123, estado.FimDiaSazonal);
        estado.AplicarMensagem(J("""{"t":"estado","estado":{"level":1300,"diaSazonal":{"tipo":"XYZ"}}}"""));
        Assert.Equal(((string?)null, false), (estado.ParametrosCombate.TipoSazonal, estado.ParametrosCombate.EscudoSazonal));
        Assert.Null(estado.FimDiaSazonal);
    }

    [Fact]
    public void Aplica_deltas_de_estado_e_notifica_ouvintes()
    {
        var estado = new EstadoJogo(_log);
        estado.AplicarMensagem(Json("welcome.json"));
        var chamadas = 0;
        estado.Alterado += _ => chamadas++;
        estado.AplicarMensagem(J("""{"t":"estado","estado":{"gold":5000,"huntSlug":"geodude","activeId":2}}"""));
        Assert.Equal(1, chamadas);
        var j = estado.Jogador()!;
        Assert.Equal((5000d, "geodude", "Iagoths"), (j.Gold, j.HuntSlug, j.Nick));
        Assert.Equal(7, estado.PokemonAtivo()!.SpeciesId);
        Assert.Equal(2, j.Pokemons.Count);
    }

    [Fact]
    public void Le_o_inventario_de_itens_e_bolas_e_acompanha_os_deltas()
    {
        var estado = new EstadoJogo(_log);
        estado.AplicarMensagem(J("""{"t":"welcome","estado":{"nick":"a","items":{"11":30,"12":"4","x":"lixo"},"balls":{"1":9}}}"""));
        Assert.Equal(new Dictionary<string, long> { ["11"] = 30, ["12"] = 4 }, estado.Jogador()!.Itens);
        Assert.Equal(new Dictionary<string, long> { ["1"] = 9 }, estado.Jogador()!.Bolas);
        estado.AplicarMensagem(J("""{"t":"estado","estado":{"items":{"11":29,"12":4}}}"""));
        Assert.Equal(new Dictionary<string, long> { ["11"] = 29, ["12"] = 4 }, estado.Jogador()!.Itens);
        estado.AplicarMensagem(J("""{"t":"estado","estado":{"items":"quebrado"}}"""));
        Assert.Empty(estado.Jogador()!.Itens);
    }

    [Fact]
    public void Expoe_os_bonus_do_jogador_os_tipos_de_boost_e_o_evento_de_farm_vigente()
    {
        var estado = new EstadoJogo(_log);
        estado.AplicarMensagem(J("""
            {"t":"welcome","tiposBoost":[{"chave":"xp","mult":2},{"chave":"ruim"},"lixo"],
             "estado":{"nick":"a","loja":{"vipAte":500,"boosts":{"xp":400,"loot":"x"}},"guildBonusPct":"12",
               "guild":{"boostAte":300},"evento":{"farmPct":20,"xpTreinadorPct":10,"xpPokemonPct":10,"terminaEm":1000}}}
            """));
        var b = estado.Bonus(100);
        Assert.Equal(new[] { new TipoBoost("xp", 2) }, b.TiposBoost);
        Assert.Equal(500, b.Loja.VipAte);
        Assert.Equal(new Dictionary<string, double> { ["xp"] = 400 }, b.Loja.Boosts);
        Assert.Equal(12, b.GuildBonusPct);
        Assert.Equal(300, b.GuildBoostAte);
        Assert.Equal(20, b.FarmEventoPct);
        Assert.Equal(new EventoXp(10, 10, 1000), b.Evento);
        Assert.Null(b.BonusXp);
        Assert.Null(b.AtrasadosAlvo);
        Assert.Null(b.NivelTreinador);
        Assert.Equal(0, estado.Bonus(2000).FarmEventoPct);
        var vazio = new EstadoJogo(_log).Bonus(0);
        Assert.Empty(vazio.TiposBoost);
        Assert.Null(vazio.Loja.VipAte);
        Assert.Empty(vazio.Loja.Boosts);
        Assert.Equal(0, vazio.FarmEventoPct);
        Assert.Null(vazio.Evento);
        Assert.Null(vazio.GuildBonusPct);
    }

    [Fact]
    public void Expoe_o_bonus_de_XP_do_servidor_o_alvo_dos_Atrasados_e_o_nivel_do_treinador()
    {
        var estado = new EstadoJogo(_log);
        estado.AplicarMensagem(J("""
            {"t":"welcome","estado":{"nick":"a","level":"1200","loja":{"atrasados":{"alvo":4000}},
              "bonusXp":{"tr":750,"pk":"750","partes":[
                {"id":"vip","tr":1.5,"pk":1.5},{"id":"atrasados","tr":500,"pk":500},
                {"id":"boostXp","tr":2,"pk":1,"ate":900},{"tr":3},"lixo"]}}}
            """));
        var b = estado.Bonus(100);
        Assert.Equal((750d, 750d), (b.BonusXp!.Tr, b.BonusXp.Pk));
        Assert.Equal(new[] { new ParteBonusXp("vip", 1.5, 1.5, null), new ParteBonusXp("atrasados", 500, 500, null), new ParteBonusXp("boostXp", 2, 1, 900) }, b.BonusXp.Partes);
        Assert.Equal(4000, b.AtrasadosAlvo);
        Assert.Equal(1200, b.NivelTreinador);
        estado.AplicarMensagem(J("""{"t":"estado","estado":{"bonusXp":"quebrado","loja":{}}}"""));
        var depois = estado.Bonus(100);
        Assert.Null(depois.BonusXp);
        Assert.Null(depois.AtrasadosAlvo);
    }

    [Fact]
    public void Ignora_mensagens_fora_do_formato_sem_lancar()
    {
        var estado = new EstadoJogo(_log);
        Assert.Equal(ResultadoAplicacao.Ignorada, estado.AplicarMensagem(J("""{"t":"estado","estado":"x"}""")));
        Assert.Equal(ResultadoAplicacao.Welcome, estado.AplicarMensagem(J("""{"t":"welcome","hunts":"x","tabelaTipos":5}""")));
        Assert.Equal(ResultadoAplicacao.Ignorada, estado.AplicarMensagem(J("""{"t":"batalha","ev":"x"}""")));
        Assert.Equal(ResultadoAplicacao.Batalha, estado.AplicarMensagem(J("""{"t":"batalha","ev":[]}""")));
        Assert.Equal(ResultadoAplicacao.Ignorada, estado.AplicarMensagem(null));
        Assert.Null(estado.Jogador());
        Assert.Null(estado.PokemonAtivo());
        Assert.Single(_log.Mensagens(NivelLog.Warn));
    }

    [Fact]
    public void Descarta_pokemons_invalidos_e_isola_falhas_de_ouvintes()
    {
        var estado = new EstadoJogo(_log);
        estado.Alterado += _ => throw new InvalidOperationException("ouvinte quebrado");
        estado.AplicarMensagem(J("""{"t":"welcome","estado":{"nick":"raiz","pokemons":[{"id":"a"},"lixo"]}}"""));
        var j = estado.Jogador()!;
        Assert.Equal(("raiz", (string?)null), (j.Nick, j.HuntSlug));
        Assert.Single(j.Pokemons);
        Assert.Equal("a", estado.PokemonAtivo()!.Id.Texto);
        Assert.NotEmpty(_log.Mensagens(NivelLog.Error));
    }

    [Fact]
    public void O_estado_do_jogador_traz_casas_bike_e_item_segurado()
    {
        var estado = new EstadoJogo(_log);
        estado.AplicarMensagem(J("""
            {"t":"welcome","estado":{"cheio":true,"nick":"a","pokemons":[{"id":1,"heldItemId":70050},{"id":2}],
              "casa":{"lista":[{"id":9,"rar":"comum","postos":[2]}]},"bicicleta":{"equipada":3,"equipadaRar":"mitica"}}}
            """));
        var j = estado.Jogador()!;
        var casa = Assert.Single(j.Casas);
        Assert.Equal(("9", Raridade.Comum), (casa.Id, casa.Raridade));
        Assert.Equal(new string?[] { "2" }, casa.Postos);
        Assert.Equal(Raridade.Mitica, j.Bicicleta);
        Assert.Equal(70050, j.Pokemons[0].HeldItemId);
    }

    [Fact]
    public void Sem_os_campos_fica_sem_casas_e_a_pe()
    {
        var estado = new EstadoJogo(_log);
        estado.AplicarMensagem(J("""{"t":"welcome","estado":{"cheio":true,"nick":"a"}}"""));
        Assert.Empty(estado.Jogador()!.Casas);
        Assert.Null(estado.Jogador()!.Bicicleta);
    }
}
