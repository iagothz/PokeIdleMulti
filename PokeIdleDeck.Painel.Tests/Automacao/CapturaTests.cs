using System.Text.Json.Nodes;
using PokeIdleDeck.Painel.Automacao;
using PokeIdleDeck.Painel.Registro;
using static PokeIdleDeck.Painel.Tests.Automacao.FakesAutomacao;

namespace PokeIdleDeck.Painel.Tests.Automacao;

public class CapturaTests
{
    private static JsonNode? Ev(string json) => JsonNode.Parse(json);

    private static JsonNode? Morte(int slot, string nome) => Ev($$"""{"k":"morte","quem":"selvagem","slot":{{slot}},"nome":"{{nome}}"}""");

    private static List<string> Comandos(ContextoFalso c) => c.Enviados.Select(e =>
    {
        var o = e.Comando.Corpo();
        return e.Comando.T == "ball.throw" ? $"{o["slot"]}:{o["ballId"]}" : e.Comando.T;
    }).ToList();

    private static (ContextoFalso C, CapturaCaidos Cc) Preparar(Jogadorzinho j, Func<string, int?>? porNome = null, Func<long?>? bola = null)
    {
        var c = new ContextoFalso(j.J);
        return (c, new CapturaCaidos(c, porNome ?? (_ => null), bola ?? (() => 4)));
    }

    private sealed record Jogadorzinho(PokeIdleDeck.Painel.Dominio.Jogador J);

    private static Jogadorzinho Jg(bool vip = true, IReadOnlySet<int>? capturadas = null) => new(JogadorDe(vip: vip, capturadas: capturadas));

    private static Dictionary<string, long> Bolas(params (string Id, long Q)[] b) => b.ToDictionary(x => x.Id, x => x.Q);

    [Fact]
    public void Liga_ate_capturar_com_vip_preservando_as_outras_automacoes()
    {
        var c = new ContextoFalso(JogadorDe(automacao: Auto("""{"autoRevive":true,"reviveIds":[7],"hpLimiar":0.3}""")));
        var a = new AutoBallDex(c);
        Assert.Equal(DecisaoAutoBall.JaCapturada, a.AoSpawn(10));
        Assert.Equal(DecisaoAutoBall.Ligou, a.AoSpawn(99));
        Assert.Equal(
            """{"t":"auto.set","autoBallAteCapturar":true,"autoBallSemParar":false,"autoBall":false,"ballIds":[1],"autoRevive":true,"reviveIds":[7],"autoPotion":false,"potionIds":[],"hpLimiar":0.3,"autoVoltarHunt":false,"pvpAutoFila":false}""",
            c.Json()[0]);
        Assert.Equal(DecisaoAutoBall.Espera, a.AoSpawn(99));
        c.AgoraMs = 6000;
        c.JogadorAtual = JogadorDe(automacao: Auto("""{"autoBallAteCapturar":true}"""));
        Assert.Equal(DecisaoAutoBall.JaLigado, a.AoSpawn(99));
    }

    [Fact]
    public void Nao_envia_nada_sem_vip_ou_sem_bola()
    {
        var sem = new ContextoFalso(JogadorDe(vip: false));
        Assert.Equal(DecisaoAutoBall.SemVip, new AutoBallDex(sem).AoSpawn(99));
        var semBola = new ContextoFalso(JogadorDe(bolas: new Dictionary<string, long>()));
        Assert.Equal(DecisaoAutoBall.SemBola, new AutoBallDex(semBola).AoSpawn(99));
        Assert.Empty(sem.Enviados.Concat(semBola.Enviados));
    }

    [Fact]
    public void Monta_o_pacote_igual_ao_do_jogo()
    {
        var p = AutoBallDex.PacoteAutoSet(Auto() with { AutoPotion = true })!;
        Assert.Equal("auto.set", p.T);
        Assert.True(p.Corpo()["autoPotion"]!.GetValue<bool>());
    }

    [Fact]
    public void PacoteAutoSet_preserva_campos_de_revive_e_pocao()
    {
        var atual = Auto("""{"autoRevive":true,"reviveIds":[3],"hpLimiar":0.4}""");
        var o = AutoBallDex.PacoteAutoSet(atual with { AutoBallSemParar = true, BallIds = new long[] { 2 } })!.Corpo();
        Assert.True(o["autoRevive"]!.GetValue<bool>());
        Assert.Equal("[3]", o["reviveIds"]!.ToJsonString());
        Assert.Equal(0.4, o["hpLimiar"]!.GetValue<double>());
        Assert.True(o["autoBallSemParar"]!.GetValue<bool>());
    }

    [Fact]
    public void Arremessa_pelo_evento_de_morte_so_em_especies_fora_da_pokedex_uma_por_intervalo()
    {
        var porNome = new Dictionary<string, int> { ["pineco"] = 204, ["sunkern"] = 191 };
        var (c, cc) = Preparar(Jg(vip: false, capturadas: new HashSet<int> { 204 }), n => porNome.TryGetValue(n.ToLowerInvariant(), out var id) ? id : null);
        cc.AoEventos(new[] { Morte(1, "Pineco"), Morte(2, "Sunkern"), Morte(3, "Desconhecido") });
        Assert.Equal("Sunkern", cc.Tique());
        Assert.Null(cc.Tique());
        c.AgoraMs = CapturaCaidos.IntervaloCliqueMs;
        cc.Tique();
        Assert.Equal(new[] { "2:4", "2:4" }, Comandos(c));
    }

    [Fact]
    public void Ignora_morte_do_seu_pokemon_do_safari_e_sem_slot()
    {
        var (c, cc) = Preparar(Jg());
        cc.AoEventos(new[]
        {
            Ev("""{"k":"morte","quem":"jogador"}"""),
            Ev("""{"k":"morte","quem":"selvagem","slot":5,"nome":"Pineco","safari":true}"""),
            Ev("""{"k":"morte","quem":"selvagem","nome":"Pineco"}"""),
            null,
            Ev("\"x\""),
        });
        Assert.Null(cc.Tique(todas: true));
        Assert.Empty(c.Enviados);
    }

    [Fact]
    public void O_caido_some_depois_de_30_s_no_chao()
    {
        var (c, cc) = Preparar(Jg());
        cc.AoEventos(new[] { Morte(9, "Pineco") });
        c.AgoraMs = CapturaCaidos.TempoNoChaoMs;
        Assert.Null(cc.Tique(todas: true));
    }

    [Fact]
    public void Tira_o_caido_da_lista_quando_e_capturado_quando_foge_e_ao_trocar_de_hunt()
    {
        var (c, cc) = Preparar(Jg());
        cc.AoEventos(new[] { Morte(1, "Pineco"), Morte(2, "Sunkern"), Morte(3, "Oddish") });
        cc.Tique(todas: true);
        cc.AoEventos(new[] { Ev("""{"k":"bola","ballId":4,"slot":3,"sucesso":true}""") });
        c.AgoraMs = 2000;
        cc.Tique(todas: true);
        cc.AoEventos(new[] { Ev("""{"k":"bola","ballId":4,"slot":2,"sucesso":false}"""), Ev("""{"k":"fugiu","nome":"Sunkern","level":30}""") });
        c.AgoraMs = 4000;
        cc.Tique(todas: true);
        cc.AoEventos(new[] { Ev("""{"k":"hunt","slug":"b"}""") });
        c.AgoraMs = 6000;
        Assert.Null(cc.Tique(todas: true));
        Assert.Equal(new[] { "3:4", "2:4", "1:4" }, Comandos(c));
    }

    [Fact]
    public void Desiste_depois_do_maximo_de_arremessos_no_mesmo_caido()
    {
        var (c, cc) = Preparar(Jg(vip: false, capturadas: new HashSet<int>()), _ => 191);
        cc.AoEventos(new[] { Morte(1, "Sunkern") });
        for (var i = 0; i < 30; i++)
        {
            c.AgoraMs = i * 1100;
            cc.Tique();
        }
        Assert.Equal(CapturaCaidos.MaximoCliquesPorCaido, c.Enviados.Count);
    }

    [Fact]
    public void Sem_parar_arremessa_em_qualquer_caido_revezando_entre_eles()
    {
        var (c, cc) = Preparar(Jg(capturadas: new HashSet<int> { 204 }), n => n == "Pineco" ? 204 : null);
        cc.AoEventos(new[] { Morte(1, "Pineco"), Morte(2, "Desconhecido") });
        for (var i = 0; i < 4; i++)
        {
            c.AgoraMs = i * 1100;
            cc.Tique(todas: true);
        }
        Assert.Equal(new[] { "2:4", "1:4", "2:4", "1:4" }, Comandos(c));
    }

    [Fact]
    public void Sem_bola_nao_arremessa_e_avisa_uma_vez()
    {
        var (c, cc) = Preparar(Jg(), _ => null, () => null);
        cc.AoEventos(new[] { Morte(1, "Pineco") });
        cc.Tique(todas: true);
        c.AgoraMs = 2000;
        cc.Tique(todas: true);
        Assert.Empty(c.Enviados);
        Assert.Single(c.Memoria.Linhas, l => l.Nivel == NivelLog.Warn);
    }

    private static double? Preco(long id) => id switch { 1 => 50, 2 => 300, 4 => 1200, _ => null };

    [Fact]
    public void Usa_a_bola_escolhida_enquanto_houver_estoque()
    {
        Assert.Equal(4, CapturaCaidos.EscolherBola(JogadorDe(bolas: Bolas(("2", 5), ("4", 9))), 4, Preco));
    }

    [Fact]
    public void Sem_escolha_ou_sem_estoque_da_escolhida_usa_a_mais_barata_que_tiver()
    {
        Assert.Equal(2, CapturaCaidos.EscolherBola(JogadorDe(bolas: Bolas(("1", 0), ("2", 5), ("4", 9))), null, Preco));
        Assert.Equal(2, CapturaCaidos.EscolherBola(JogadorDe(bolas: Bolas(("2", 5), ("4", 0))), 4, Preco));
    }

    [Fact]
    public void Ignora_bola_sem_preco_em_gold_como_a_Beast_Ball()
    {
        double? ComBeast(long id) => id == 8 ? 0 : Preco(id);
        Assert.Equal(2, CapturaCaidos.EscolherBola(JogadorDe(bolas: Bolas(("8", 20), ("2", 5))), null, ComBeast));
        Assert.Equal(2, CapturaCaidos.EscolherBola(JogadorDe(bolas: Bolas(("9", 20), ("2", 5))), null, Preco));
        Assert.Equal(2, CapturaCaidos.EscolherBola(JogadorDe(bolas: Bolas(("8", 20), ("2", 5), ("4", 0))), 4, ComBeast));
        Assert.Null(CapturaCaidos.EscolherBola(JogadorDe(bolas: Bolas(("8", 20), ("9", 3))), null, ComBeast));
    }

    [Fact]
    public void Sem_nenhuma_bola_devolve_null()
    {
        Assert.Null(CapturaCaidos.EscolherBola(JogadorDe(bolas: Bolas(("1", 0))), null, Preco));
    }

    [Fact]
    public void A_preferencia_da_bola_vem_vazia_e_so_aceita_id_positivo()
    {
        Assert.Null(PreferenciasAutomacao.Padrao.BolaCaidos);
        Assert.Equal(4, PreferenciasAutomacao.Ler(JsonNode.Parse("""{"bolaCaidos":4}""")).BolaCaidos);
        Assert.Null(PreferenciasAutomacao.Ler(JsonNode.Parse("""{"bolaCaidos":-1}""")).BolaCaidos);
        Assert.Null(PreferenciasAutomacao.Ler(JsonNode.Parse("""{"bolaCaidos":"x"}""")).BolaCaidos);
    }

    [Fact]
    public void Na_simulacao_nao_repete_o_pacote_para_a_mesma_especie()
    {
        var c = new ContextoFalso(JogadorDe()) { Simulando = true };
        var a = new AutoBallDex(c);
        Assert.Equal(DecisaoAutoBall.Ligou, a.AoSpawn(99));
        c.AgoraMs = 6000;
        Assert.Equal(DecisaoAutoBall.JaLigado, a.AoSpawn(99));
        Assert.Equal(DecisaoAutoBall.Ligou, a.AoSpawn(98));
        Assert.Equal(2, c.Enviados.Count);
    }
}
