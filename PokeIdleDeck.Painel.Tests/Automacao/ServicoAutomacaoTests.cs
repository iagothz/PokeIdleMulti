using System.Text.Json.Nodes;
using PokeIdleDeck.Painel.Automacao;
using PokeIdleDeck.Painel.Dominio;
using PokeIdleDeck.Painel.Protocolo;
using PokeIdleDeck.Painel.Registro;
using static PokeIdleDeck.Painel.Tests.Automacao.FakesAutomacao;

namespace PokeIdleDeck.Painel.Tests.Automacao;

public class ServicoAutomacaoTests
{
    private static readonly PreferenciasAutomacao P0 = PreferenciasAutomacao.Padrao;

    private static PreferenciasReposicao Repor() => new(true, 0, new[] { PreferenciasAutomacao.RegraPadrao(KindCompra.Ball, 1) });

    private sealed class Cenario
    {
        public List<Comando> Postados { get; } = new();

        public LogMemoria Log { get; } = new();

        public long Agora { get; set; }

        public ServicoAutomacao S { get; }

        public Jogador? Jogador { get; set; }

        public Cenario(
            PreferenciasAutomacao prefs,
            Jogador? j = null,
            Func<KindCompra, long, double?>? preco = null,
            Func<string, string?>? melhorDaHunt = null,
            Func<IReadOnlyList<CandidataRotacao>>? candidatas = null,
            Func<string, int?>? especiePorNome = null,
            Action<ModoAutomacao, string>? mudarModo = null,
            Func<long, InfoItem?>? infoItem = null)
        {
            Jogador = j ?? JogadorDe();
            S = new ServicoAutomacao(new DependenciasAutomacao(
                () => prefs,
                () => Jogador,
                (_, c) => { Postados.Add(c); return SituacaoComando.Enviado; },
                preco ?? ((_, _) => 100),
                melhorDaHunt ?? (_ => null),
                candidatas ?? (() => Array.Empty<CandidataRotacao>()),
                especiePorNome ?? (_ => null),
                null,
                null,
                null,
                () => Agora,
                Log,
                MudarModo: mudarModo,
                InfoItem: infoItem));
        }
    }

    private static JsonNode? Ev(string json) => JsonNode.Parse(json);

    [Fact]
    public void Com_a_chave_geral_desligada_nao_envia_nada()
    {
        var s = new Cenario(P0 with { AutoBallDex = true, Reposicao = Repor() });
        s.S.AoEventosBatalha(new[] { Ev("""{"k":"spawn","speciesId":99}""") });
        s.S.Tique();
        Assert.Empty(s.Postados);
    }

    [Fact]
    public void Com_a_chave_ligada_viaja_liga_a_bola_e_repoe()
    {
        var s = new Cenario(P0 with { Modo = ModoAutomacao.Automatico, AutoBallDex = true, Reposicao = Repor() });
        Assert.True(s.S.Viajar("b"));
        s.S.AoEventosBatalha(new[] { Ev("""{"k":"spawn","speciesId":99}"""), Ev("""{"k":"morte"}"""), null });
        s.S.Tique();
        Assert.Equal(new[] { "hunt.select", "auto.set", "shop.buy" }, s.Postados.Select(c => c.T));
        var m = s.S.Modelo();
        Assert.True(m.Ligada);
        Assert.Equal("b", m.Viagem?.Alvo);
        s.S.AoResultado(1, true, null);
        Assert.Equal(SituacaoComando.Confirmado, s.S.Modelo().Comandos[^1].Situacao);
        s.S.CancelarViagem();
        Assert.Equal(FimViagem.Cancelada, s.S.Modelo().UltimaViagem?.Fim);
    }

    [Fact]
    public void Com_sem_parar_arremessa_nos_caidos_do_evento_de_morte_mesmo_com_vip_sem_ligar_o_lancar_sem_parar()
    {
        var s = new Cenario(P0 with { Modo = ModoAutomacao.Automatico, BolaSemParar = true },
            JogadorDe(capturadas: new HashSet<int> { 11 }, bolas: new Dictionary<string, long> { ["2"] = 3, ["4"] = 8 }),
            preco: (_, id) => id * 100,
            especiePorNome: _ => 11);
        s.S.AoEventosBatalha(new[] { Ev("""{"k":"morte","quem":"selvagem","slot":1318,"nome":"Metapod"}""") });
        s.S.Tique();
        Assert.Equal(new[] { """{"t":"ball.throw","ballId":2,"slot":1318}""" }, s.Postados.Select(c => c.ParaJson()));
    }

    [Fact]
    public void Com_a_chave_geral_desligada_nao_arremessa_nos_caidos()
    {
        var s = new Cenario(P0 with { BolaSemParar = true });
        s.S.AoEventosBatalha(new[] { Ev("""{"k":"morte","quem":"selvagem","slot":1,"nome":"Metapod"}""") });
        s.S.Tique();
        Assert.Empty(s.Postados);
    }

    [Fact]
    public void Na_torre_eterna_nao_viaja_nao_repoe_nem_troca_o_ativo_mas_segue_com_a_bola()
    {
        var s = new Cenario(
            P0 with
            {
                Modo = ModoAutomacao.Automatico,
                AutoBallDex = true,
                MelhorAtivo = true,
                Rotacao = P0.Rotacao with { Ligada = true, Criterio = CriterioRotacao.Xp },
                Reposicao = Repor(),
            },
            JogadorDe(level: 300, huntSlug: "torre_005", naTorre: true),
            melhorDaHunt: _ => "2",
            candidatas: () => new[] { new CandidataRotacao("h200", 200, 1, 99, 1) });
        Assert.False(s.S.Viajar("h200"));
        s.S.AoEventosBatalha(new[] { Ev("""{"k":"spawn","speciesId":99}""") });
        s.S.Tique();
        Assert.Equal(new[] { "auto.set" }, s.Postados.Select(c => c.T));
        Assert.Single(s.Log.Linhas, l => l.Msg.Contains("Torre"));
    }

    [Fact]
    public void Excecao_num_modulo_nao_para_os_outros()
    {
        var s = new Cenario(
            P0 with { Modo = ModoAutomacao.Automatico, Reposicao = Repor(), Rotacao = P0.Rotacao with { Ligada = true, ReavaliarMin = 1 } },
            JogadorDe(bolas: new Dictionary<string, long> { ["1"] = 0 }),
            candidatas: () => throw new InvalidOperationException("quebrou"));
        s.S.Tique();
        s.Agora = 120_000;
        s.S.Tique();
        Assert.Contains(s.Postados, c => c.T == "shop.buy");
        Assert.Contains(s.Log.Linhas, l => l.Nivel == NivelLog.Error && l.Ctx != null && Equals(l.Ctx["modulo"], "rotacao"));
        s.S.Tique();
    }

    [Fact]
    public void Excecao_num_modulo_anterior_nao_impede_a_rotacao_que_vem_depois()
    {
        var s = new Cenario(
            P0 with { Modo = ModoAutomacao.Automatico, MelhorAtivo = true, Rotacao = P0.Rotacao with { Ligada = true, Criterio = CriterioRotacao.Xp, ReavaliarMin = 1 } },
            JogadorDe(level: 300),
            melhorDaHunt: _ => throw new InvalidOperationException("quebrou"),
            candidatas: () => new[] { new CandidataRotacao("h200", 200, 1, 99, 1) });
        s.S.Tique();
        s.Agora = 120_000;
        s.S.Tique();
        Assert.Contains(s.Log.Linhas, l => l.Nivel == NivelLog.Error && l.Ctx != null && Equals(l.Ctx["modulo"], "melhor-ativo"));
        Assert.Contains(s.Postados, c => c.T == "hunt.select" && c.ParaJson().Contains("h200"));
    }

    [Fact]
    public void Sem_jogador_cancela_a_viagem_e_recusa_viajar()
    {
        var s = new Cenario(P0 with { Modo = ModoAutomacao.Automatico });
        Assert.True(s.S.Viajar("b"));
        s.S.Tique();
        s.Jogador = null;
        s.Postados.Clear();
        s.S.Tique();
        Assert.Empty(s.Postados);
        Assert.Null(s.S.Modelo().Viagem);
        Assert.False(s.S.Viajar("b"));
    }

    [Fact]
    public void Viajar_do_usuario_funciona_em_manual_e_o_tique_nao_cancela()
    {
        var s = new Cenario(P0);
        Assert.True(s.S.Viajar("b"));
        s.Agora = 1_000;
        s.S.Tique();
        s.Agora = 2_000;
        s.S.Tique();
        var v = s.S.Modelo().Viagem;
        Assert.NotNull(v);
        Assert.Equal(OrigensAutomacao.Usuario, v!.Dono);
        Assert.Equal(3, v.Tentativas);
        Assert.All(s.Postados, c => Assert.Equal("hunt.select", c.T));
    }

    [Fact]
    public void Hunt_select_da_rotacao_sai_com_origem_rotacao()
    {
        var s = new Cenario(
            P0 with { Modo = ModoAutomacao.Automatico, Viagem = false, Rotacao = P0.Rotacao with { Ligada = true, Criterio = CriterioRotacao.Xp, ReavaliarMin = 1 } },
            JogadorDe(level: 300, huntSlug: "a"),
            candidatas: () => new[] { new CandidataRotacao("h200", 200, 1, 99, 1) });
        s.S.Tique();
        s.Agora = 120_000;
        s.S.Tique();
        var linha = s.S.Modelo().Comandos.First(c => c.T == "hunt.select");
        Assert.Equal(OrigensAutomacao.Rotacao, linha.Origem);
        Assert.Equal(SituacaoComando.Enviado, linha.Situacao);
    }

    [Fact]
    public void Recuo_chama_MudarModo_com_o_aviso()
    {
        (ModoAutomacao Modo, string Aviso)? mudou = null;
        var s = new Cenario(P0 with { Modo = ModoAutomacao.Automatico }, mudarModo: (m, a) => mudou = (m, a));
        for (var i = 0; i < Guardiao.FalhasParaRecuar; i++)
        {
            s.S.Viajar("b" + i);
            s.S.AoResultado(s.S.Emissor.ProximoId - 1, false, MotivoRecusa.Erro);
        }
        Assert.Equal(ModoAutomacao.Recomendar, mudou?.Modo);
        Assert.Equal("Voltei para Recomendar depois de 5 comandos recusados seguidos; o último motivo foi erro ao enviar.", mudou?.Aviso);
    }

    [Fact]
    public void Cura_ligada_no_automatico_configura_o_jogo_pelo_tique()
    {
        var s = new Cenario(
            P0 with { Modo = ModoAutomacao.Automatico, Cura = new PreferenciasCura(true, 50, false) },
            JogadorDe(itens: new Dictionary<string, long> { ["7"] = 3 }),
            infoItem: id => id == 7 ? new InfoItem("heal", 10) : null);
        s.S.Tique();
        var auto = Assert.Single(s.Postados, c => c.T == "auto.set");
        Assert.Contains("\"potionIds\":[7]", auto.ParaJson());
        Assert.Equal(OrigensAutomacao.Cura, s.S.Modelo().Comandos[0].Origem);
    }

    private static ServicoAutomacao ComPasseEPrey(PreferenciasAutomacao p, Jogador j, List<Comando> postados) => new(new DependenciasAutomacao(
        () => p, () => j, (_, c) => { postados.Add(c); return SituacaoComando.Enviado; }, (_, _) => 100, _ => null,
        () => Array.Empty<CandidataRotacao>(), _ => null, null, null, null, () => 0, new LogMemoria(),
        Passe: () => new EstadoPasse(1, 1, false, false, false),
        Prey: () => new PreyDoDia("2026-12-11", [null, null], 1),
        HuntAtual: () => null,
        MelhoresHunts: () => []));

    [Theory]
    [InlineData(ModoAutomacao.Automatico, true, false, 2)]
    [InlineData(ModoAutomacao.Automatico, false, false, 0)]
    [InlineData(ModoAutomacao.Automatico, true, true, 1)]
    [InlineData(ModoAutomacao.Automatico, false, true, 0)]
    [InlineData(ModoAutomacao.Recomendar, true, true, 0)]
    [InlineData(ModoAutomacao.Recomendar, true, false, 0)]
    [InlineData(ModoAutomacao.Manual, true, false, 0)]
    public void Passe_e_prey_so_saem_no_automatico_ligados_e_na_torre_so_o_passe(ModoAutomacao modo, bool ligados, bool naTorre, int esperados)
    {
        var postados = new List<Comando>();
        var s = ComPasseEPrey(P0 with { Modo = modo, Passe = ligados, Prey = ligados }, JogadorDe(naTorre: naTorre), postados);
        s.Tique();
        Assert.Equal(new[] { "passe.resgatar", "prey.roletar" }.Take(esperados), postados.Select(c => c.T));
        Assert.Equal(1, s.Modelo().Passe!.Degrau);
        Assert.Equal(1, s.Modelo().Prey!.Dia.Liberadas);
    }

    private static readonly Hunt HuntDaConta = new("a", "A", 1, null, null, [new(1, 1)]);
    private static readonly Hunt MelhorHunt = new("m", "M", 1, null, null, [new(2, 1)]);

    private static ServicoAutomacao ComListaDoPrey(PreferenciasAutomacao p, Jogador j, List<Comando> postados, Func<long>? agora = null) => new(new DependenciasAutomacao(
        () => p, () => j, (_, c) => { postados.Add(c); return SituacaoComando.Enviado; }, (_, _) => 100, _ => null,
        () => Array.Empty<CandidataRotacao>(), _ => null,
        _ => new DestinoFarm("longe", null),
        () => "2026-12-11",
        _ => [new PokeIdleDeck.Painel.Analise.AlvoTopCatch("a", "A", 1, [1])],
        agora ?? (() => 0), new LogMemoria(),
        Passe: () => new EstadoPasse(1, 1, false, false, false),
        Prey: () => new PreyDoDia("2026-12-11", [new([1, 2], null, "dano", 1, 0), null], 1),
        HuntAtual: () => HuntDaConta,
        MelhoresHunts: () => [MelhorHunt]));

    private static readonly PreferenciasAutomacao SoPrey = P0 with { Modo = ModoAutomacao.Automatico, Prey = true };

    [Fact]
    public void Prey_nao_escolhe_pela_hunt_que_o_farm_vai_deixar_no_mesmo_tique()
    {
        var postados = new List<Comando>();
        ComListaDoPrey(SoPrey with { Farm = new PreferenciasFarm(true, "1", "Item") }, JogadorDe(), postados).Tique();
        Assert.Contains(postados, c => c.T == "hunt.select");
        Assert.DoesNotContain(postados, c => c.T == "prey.escolher");
    }

    [Fact]
    public void Prey_ignora_a_hunt_temporaria_do_top_catch()
    {
        var postados = new List<Comando>();
        ComListaDoPrey(SoPrey with { TopCatch = new PreferenciasTopCatch(true, 20) }, JogadorDe(automacao: Auto("""{"autoBallSemParar":true,"ballIds":[1]}""")), postados).Tique();
        Assert.Contains("\"pk\":2", Assert.Single(postados, c => c.T == "prey.escolher").ParaJson());
    }

    [Fact]
    public void Pedido_do_passe_recusado_tenta_de_novo_em_1_min()
    {
        var postados = new List<Comando>();
        long agora = 0;
        var s = ComListaDoPrey(P0 with { Modo = ModoAutomacao.Automatico, Passe = true }, JogadorDe(), postados, () => agora);
        s.Tique();
        s.AoResultado(1, false, MotivoRecusa.Timeout);
        agora = ColetaPasse.SeguradoMs - 1;
        s.Tique();
        Assert.Single(postados);
        agora = ColetaPasse.SeguradoMs;
        s.Tique();
        Assert.Equal(2, postados.Count);
    }

    [Fact]
    public void Modelo_avisa_que_esta_na_torre() =>
        Assert.True(ComListaDoPrey(SoPrey, JogadorDe(naTorre: true), []).Modelo().NaTorre);
}
