using PokeIdleDeck.Painel.Automacao;
using PokeIdleDeck.Painel.Dominio;
using PokeIdleDeck.Painel.Protocolo;
using PokeIdleDeck.Painel.Registro;
using static PokeIdleDeck.Painel.Tests.Automacao.FakesAutomacao;

namespace PokeIdleDeck.Painel.Tests.Automacao;

public class ServicoAutomacaoTests
{
    private static readonly PreferenciasAutomacao P0 = PreferenciasAutomacao.Padrao;

    private static readonly EstadoPasse PassePronto = new(1, 1, false, false, false);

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
            Func<string, string?>? melhorDaHunt = null,
            Func<IReadOnlyList<CandidataRotacao>>? candidatas = null,
            Action<ModoAutomacao, string>? mudarModo = null)
        {
            Jogador = j ?? JogadorDe();
            S = new ServicoAutomacao(new DependenciasAutomacao(
                () => prefs,
                () => Jogador,
                (_, c) => { Postados.Add(c); return SituacaoComando.Enviado; },
                melhorDaHunt ?? (_ => null),
                candidatas ?? (() => Array.Empty<CandidataRotacao>()),
                null,
                null,
                null,
                () => Agora,
                Log,
                MudarModo: mudarModo,
                Passe: () => PassePronto));
        }
    }

    [Fact]
    public void Com_a_chave_geral_desligada_nao_envia_nada()
    {
        var s = new Cenario(P0 with { MelhorAtivo = true, Passe = true }, melhorDaHunt: _ => "2");
        s.S.Tique();
        Assert.Empty(s.Postados);
    }

    [Fact]
    public void Com_a_chave_ligada_viaja_e_coleta_o_passe()
    {
        var s = new Cenario(P0 with { Modo = ModoAutomacao.Automatico, Passe = true });
        Assert.True(s.S.Viajar("b"));
        s.S.Tique();
        Assert.Equal(new[] { "hunt.select", "passe.resgatar" }, s.Postados.Select(c => c.T));
        var m = s.S.Modelo();
        Assert.True(m.Ligada);
        Assert.Equal("b", m.Viagem?.Alvo);
        s.S.AoResultado(1, true, null);
        Assert.Equal(SituacaoComando.Confirmado, s.S.Modelo().Comandos[^1].Situacao);
        s.S.CancelarViagem();
        Assert.Equal(FimViagem.Cancelada, s.S.Modelo().UltimaViagem?.Fim);
    }

    [Fact]
    public void Na_torre_eterna_nao_viaja_nem_troca_o_ativo_mas_coleta_o_passe()
    {
        var s = new Cenario(
            P0 with
            {
                Modo = ModoAutomacao.Automatico,
                Passe = true,
                MelhorAtivo = true,
                Rotacao = P0.Rotacao with { Ligada = true, Criterio = CriterioRotacao.Xp },
            },
            JogadorDe(level: 300, huntSlug: "torre_005", naTorre: true),
            melhorDaHunt: _ => "2",
            candidatas: () => new[] { new CandidataRotacao("h200", 200, 1, 99, 1) });
        Assert.False(s.S.Viajar("h200"));
        s.S.Tique();
        Assert.Equal(new[] { "passe.resgatar" }, s.Postados.Select(c => c.T));
        Assert.Single(s.Log.Linhas, l => l.Msg.Contains("Torre"));
    }

    [Fact]
    public void Excecao_num_modulo_nao_para_os_outros()
    {
        var s = new Cenario(
            P0 with { Modo = ModoAutomacao.Automatico, Passe = true, Rotacao = P0.Rotacao with { Ligada = true, ReavaliarMin = 1 } },
            candidatas: () => throw new InvalidOperationException("quebrou"));
        s.S.Tique();
        s.Agora = 120_000;
        s.S.Tique();
        Assert.Contains(s.Postados, c => c.T == "passe.resgatar");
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

    private static ServicoAutomacao ComPasseEPrey(PreferenciasAutomacao p, Jogador j, List<Comando> postados) => new(new DependenciasAutomacao(
        () => p, () => j, (_, c) => { postados.Add(c); return SituacaoComando.Enviado; }, _ => null,
        () => Array.Empty<CandidataRotacao>(), null, null, null, () => 0, new LogMemoria(),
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
        () => p, () => j, (_, c) => { postados.Add(c); return SituacaoComando.Enviado; }, _ => null,
        () => Array.Empty<CandidataRotacao>(),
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
