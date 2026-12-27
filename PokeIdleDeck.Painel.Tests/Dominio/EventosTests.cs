using System.Text.Json.Nodes;
using PokeIdleDeck.Painel.Dominio;
using static PokeIdleDeck.Painel.Tests.Fixture;

namespace PokeIdleDeck.Painel.Tests.Dominio;

public class EventosTests
{
    private static T Lido<T>(string json) where T : Evento
    {
        var r = Assert.IsType<LerResultado.Lido>(Eventos.Ler(J(json)));
        return Assert.IsType<T>(r.Evento);
    }

    private static void Invalido(string json) => Assert.IsType<LerResultado.Invalido>(Eventos.Ler(J(json)));

    [Fact]
    public void Hunt_exige_slug_nao_vazio()
    {
        var e = Lido<EventoHunt>("""{"k":"hunt","slug":"bellsprout","nome":"Bellsprout","extra":1}""");
        Assert.Equal(new EventoHunt("bellsprout", "Bellsprout"), e);
        Assert.Null(Lido<EventoHunt>("""{"k":"hunt","slug":"a","nome":5}""").Nome);
        Invalido("""{"k":"hunt","slug":""}""");
        Invalido("""{"k":"hunt"}""");
    }

    [Fact]
    public void Spawn_coage_species_e_opcionais_viram_nulo()
    {
        var e = Lido<EventoSpawn>("""{"k":"spawn","speciesId":"69","nome":"Bellsprout","level":1,"tipos":["GRASS","POISON"]}""");
        Assert.Equal(69, e.SpeciesId);
        Assert.Equal(1, e.Level);
        Assert.Equal(["GRASS", "POISON"], e.Tipos!);
        var ruim = Lido<EventoSpawn>("""{"k":"spawn","speciesId":7,"level":"x","tipos":["A",1]}""");
        Assert.Null(ruim.Level);
        Assert.Null(ruim.Tipos);
        Invalido("""{"k":"spawn","speciesId":"abc"}""");
        Invalido("""{"k":"spawn"}""");
    }

    [Fact]
    public void Morte_exige_quem_numeros_invalidos_viram_zero_e_drops_ruins_viram_lista_vazia()
    {
        var e = Lido<EventoMorte>("""{"k":"morte","quem":"selvagem","xp":"8","ouro":"x","drops":[{"itemId":"70000","nome":"Token","qtd":2}]}""");
        Assert.Equal(8, e.Xp);
        Assert.Equal(0, e.Ouro);
        Assert.Null(e.XpTreinador);
        Assert.Equal([new DropEvento(70000, "Token", 2)], e.Drops);
        Assert.Empty(Lido<EventoMorte>("""{"k":"morte","quem":"jogador","drops":[{"itemId":1},5]}""").Drops);
        Assert.Empty(Lido<EventoMorte>("""{"k":"morte","quem":"jogador"}""").Drops);
        Assert.Equal(new DropEvento(null, null, null), Lido<EventoMorte>("""{"k":"morte","quem":"j","drops":[{"itemId":"x","nome":1,"qtd":{}}]}""").Drops[0]);
        Invalido("""{"k":"morte","quem":1}""");
    }

    [Fact]
    public void Boss_morto_tem_valor_e_drops()
    {
        var e = Lido<EventoBossMorto>("""{"k":"bossMorto","xp":100,"valor":5000,"drops":[]}""");
        Assert.Equal(100, e.Xp);
        Assert.Equal(5000, e.Valor);
        Assert.Empty(e.Drops);
    }

    [Fact]
    public void Bola_aceita_id_numero_ou_texto()
    {
        Assert.Equal(new IdJogo("3", true), Lido<EventoBola>("""{"k":"bola","ballId":3,"shiny":true}""").BallId);
        Assert.Equal(new IdJogo("ultra", false), Lido<EventoBola>("""{"k":"bola","ballId":"ultra"}""").BallId);
        var ruim = Lido<EventoBola>("""{"k":"bola","ballId":{},"shiny":"sim"}""");
        Assert.Null(ruim.BallId);
        Assert.Null(ruim.Shiny);
    }

    [Fact]
    public void Capturado_le_o_pokemon_sem_coagir()
    {
        var e = Lido<EventoCapturado>("""{"k":"capturado","pokemon":{"shiny":false,"speciesId":69,"level":"5","quality":80},"vendidoAuto":"120"}""");
        Assert.Equal(new PokemonCapturado(false, 69, null, 80), e.Pokemon);
        Assert.Equal(120, e.VendidoAuto);
        Assert.Null(Lido<EventoCapturado>("""{"k":"capturado","pokemon":7}""").Pokemon);
    }

    [Fact]
    public void Ataque_sem_por_vira_texto_vazio()
    {
        var e = Lido<EventoAtaque>("""{"k":"ataque","tipo":"FIRE","dano":622,"ef":"x"}""");
        Assert.Equal(new EventoAtaque("", "FIRE", 622, 0), e);
    }

    [Fact]
    public void Boss_entrou_le_a_entrada()
    {
        Assert.Equal(new EntradaBossEvento(new IdJogo("70000", true), 3), Lido<EventoBossEntrou>("""{"k":"bossEntrou","entrada":{"itemId":70000,"qtd":"3"}}""").Entrada);
        Assert.Null(Lido<EventoBossEntrou>("""{"k":"bossEntrou","entrada":[]}""").Entrada);
    }

    [Fact]
    public void Xp_perdido_fugiu_cura_e_revive()
    {
        Assert.Equal(50, Lido<EventoXpPerdido>("""{"k":"xpPerdido","qtd":50}""").Qtd);
        Lido<EventoFugiu>("""{"k":"fugiu"}""");
        Assert.Equal(new IdJogo("12", true), Lido<EventoCura>("""{"k":"cura","itemId":12}""").ItemId);
        Assert.Null(Lido<EventoRevive>("""{"k":"revive"}""").ItemId);
    }

    [Fact]
    public void Tipo_desconhecido_volta_Desconhecido()
    {
        Assert.IsType<LerResultado.Desconhecido>(Eventos.Ler(J("""{"k":"novidade"}""")));
        Assert.IsType<LerResultado.Desconhecido>(Eventos.Ler(J("""{"k":3}""")));
        Assert.IsType<LerResultado.Desconhecido>(Eventos.Ler(J("[1]")));
    }

    [Fact]
    public void Nao_objeto_volta_Invalido()
    {
        Assert.IsType<LerResultado.Invalido>(Eventos.Ler(null));
        Assert.IsType<LerResultado.Invalido>(Eventos.Ler(J("5")));
        Assert.IsType<LerResultado.Invalido>(Eventos.Ler(J("\"x\"")));
    }

    [Fact]
    public void Fixture_batalha_tem_13_lidos_1_desconhecido_e_1_invalido()
    {
        var resultados = Json("batalha-bellsprout.json").AsArray().SelectMany(m => m!["ev"]!.AsArray()).Select(Eventos.Ler).ToList();
        Assert.Equal(13, resultados.Count(r => r is LerResultado.Lido));
        Assert.Equal(1, resultados.Count(r => r is LerResultado.Desconhecido));
        Assert.Equal(1, resultados.Count(r => r is LerResultado.Invalido));
    }
}
