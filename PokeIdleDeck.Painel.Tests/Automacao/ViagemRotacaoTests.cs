using PokeIdleDeck.Painel.Analise;
using PokeIdleDeck.Painel.Automacao;
using static PokeIdleDeck.Painel.Tests.Automacao.FakesAutomacao;

namespace PokeIdleDeck.Painel.Tests.Automacao;

public class ViagemRotacaoTests
{
    private const long Min = 60_000;

    private static CandidataRotacao C(string slug, double nivel, double? lucro, double xp, double gold, Confianca? conf = null) =>
        new(slug, nivel, lucro, xp, gold, conf);

    private static readonly CandidataRotacao[] Hunts =
    {
        C("h100", 100, 500, 10, 600),
        C("h150", 150, 900, 5, 900),
        C("h200", 200, 700, 30, 800),
    };

    [Fact]
    public void Tenta_a_cada_segundo_ate_chegar()
    {
        var c = new ContextoFalso(JogadorDe(huntSlug: "a"));
        var v = new Viagem(c);
        v.Iniciar("b");
        c.AgoraMs = 500;
        v.Tique();
        c.AgoraMs = 1000;
        v.Tique();
        Assert.Equal(new[] { """{"t":"hunt.select","slug":"b"}""", """{"t":"hunt.select","slug":"b"}""" }, c.Json());
        c.JogadorAtual = JogadorDe(huntSlug: "b");
        v.Tique();
        Assert.Null(v.Status);
        Assert.Equal("b", v.Ultimo!.Alvo);
        Assert.Equal(FimViagem.Chegou, v.Ultimo.Fim);
        Assert.Equal(2, v.Ultimo.Tentativas);
    }

    [Fact]
    public void Para_no_tempo_maximo_ao_cancelar_e_na_troca_manual()
    {
        var c = new ContextoFalso(JogadorDe(huntSlug: "a"));
        var v = new Viagem(c, 1000, 3000);
        v.Iniciar("b");
        c.AgoraMs = 3000;
        v.Tique();
        Assert.Equal(FimViagem.TempoEsgotado, v.Ultimo!.Fim);
        v.Iniciar("b");
        v.Cancelar();
        Assert.Equal(FimViagem.Cancelada, v.Ultimo!.Fim);
        v.Iniciar("b");
        c.JogadorAtual = JogadorDe(huntSlug: "z");
        v.Tique();
        Assert.Equal(FimViagem.TrocaManual, v.Ultimo!.Fim);
    }

    [Fact]
    public void Nao_considera_chegada_enquanto_esta_no_centro_e_troca_o_alvo_ao_reiniciar()
    {
        var c = new ContextoFalso(JogadorDe(huntSlug: "b", noCentro: true));
        var v = new Viagem(c);
        v.Iniciar("b");
        Assert.Equal("b", v.Status!.Alvo);
        v.Iniciar("c");
        Assert.Equal("c", v.Status!.Alvo);
    }

    [Fact]
    public void Escolhe_pela_regra_entre_as_liberadas()
    {
        Assert.Equal("h150", Rotacao.EscolherHunt(Hunts, 199, CriterioRotacao.Lucro)?.Slug);
        Assert.Equal("h200", Rotacao.EscolherHunt(Hunts, 200, CriterioRotacao.Xp)?.Slug);
        Assert.Equal("h200", Rotacao.EscolherHunt(Hunts, 200, CriterioRotacao.Nivel)?.Slug);
        Assert.Null(Rotacao.EscolherHunt(Hunts, 50, CriterioRotacao.Lucro));
    }

    [Fact]
    public void So_viaja_quando_o_nivel_libera_uma_hunt_nova()
    {
        var c = new ContextoFalso(JogadorDe(level: 149, huntSlug: "h100"));
        var destinos = new List<string>();
        var r = new Rotacao(c, new OpcoesRotacao(() => CriterioRotacao.Lucro, () => Hunts, destinos.Add));
        Assert.Null(r.Tique());
        c.JogadorAtual = JogadorDe(level: 150, huntSlug: "h100");
        Assert.Equal("h150", r.Tique());
        c.JogadorAtual = JogadorDe(level: 151, huntSlug: "h150");
        Assert.Null(r.Tique());
        Assert.Equal(new[] { "h150" }, destinos);
    }

    [Fact]
    public void Com_diferenca_de_ate_5_por_cento_entre_as_melhores_desempata_pelo_gold_h()
    {
        var perto = new[]
        {
            C("a", 1, 50, 100, 60),
            C("b", 1, 80, 95, 90),
            C("c", 1, 999, 94, 999),
            C("d", 1, null, 96, 70),
        };
        Assert.Equal("b", Rotacao.EscolherHunt(perto, 10, CriterioRotacao.Xp, 0.05)?.Slug);
        Assert.Equal("a", Rotacao.EscolherHunt(perto, 10, CriterioRotacao.Xp)?.Slug);
        Assert.Equal("b", Rotacao.EscolherHunt(new[] { C("a", 1, 100, 1, 0), C("b", 1, 96, 5, 0) }, 10, CriterioRotacao.Lucro, 0.05)?.Slug);
    }

    [Fact]
    public void No_empate_fica_na_hunt_atual_em_vez_de_trocar_so_pelo_desempate()
    {
        var empate = new[]
        {
            C("spinarak", 1, 830, 35.9, 900, Confianca.Alta),
            C("pineco", 1, 1100, 35.3, 1200, Confianca.Alta),
        };
        Assert.Equal("pineco", Rotacao.EscolherHunt(empate, 10, CriterioRotacao.Xp, 0.05)?.Slug);
        Assert.Equal("spinarak", Rotacao.EscolherHunt(empate, 10, CriterioRotacao.Xp, 0.05, "spinarak")?.Slug);
        Assert.Equal("pineco", Rotacao.EscolherHunt(empate, 10, CriterioRotacao.Xp, 0.05, "outra")?.Slug);
    }

    [Fact]
    public void Evita_destino_com_confianca_baixa_quando_ha_alternativa_medida()
    {
        var lista = new[]
        {
            C("medida", 1, 100, 100, 100, Confianca.Media),
            C("chute", 1, 100, 120, 100, Confianca.Baixa),
        };
        Assert.Equal("medida", Rotacao.EscolherHunt(lista, 10, CriterioRotacao.Xp, 0.05)?.Slug);
        Assert.Equal("chute", Rotacao.EscolherHunt(new[] { lista[1] }, 10, CriterioRotacao.Xp, 0.05)?.Slug);
        Assert.Equal("chute", Rotacao.EscolherHunt(lista, 10, CriterioRotacao.Xp, 0.05, null, true)?.Slug);
    }

    private static readonly CandidataRotacao[] Candidatas =
    {
        C("atual", 100, 100, 32, 100),
        C("melhor", 90, 100, 37, 100),
    };

    private static (ContextoFalso C, Rotacao R, List<string> Destinos) Periodica(bool ocupada = false, long intervalo = 15 * Min)
    {
        var c = new ContextoFalso(JogadorDe(level: 100, huntSlug: "atual"));
        var destinos = new List<string>();
        var r = new Rotacao(c, new OpcoesRotacao(() => CriterioRotacao.Xp, () => Candidatas, destinos.Add, () => ocupada, () => intervalo, () => 0.05));
        return (c, r, destinos);
    }

    [Fact]
    public void A_cada_15_min_vai_para_a_melhor_hunt_liberada()
    {
        var (c, r, destinos) = Periodica();
        Assert.Null(r.Tique());
        c.AgoraMs = 15 * Min - 1;
        Assert.Null(r.Tique());
        c.AgoraMs = 15 * Min;
        Assert.Equal("melhor", r.Tique());
        Assert.Equal(new[] { "melhor" }, destinos);
    }

    [Fact]
    public void Conta_os_15_min_de_novo_quando_a_hunt_muda()
    {
        var (c, r, destinos) = Periodica();
        r.Tique();
        c.AgoraMs = 10 * Min;
        c.JogadorAtual = JogadorDe(level: 100, huntSlug: "outra");
        Assert.Null(r.Tique());
        c.AgoraMs = 20 * Min;
        Assert.Null(r.Tique());
        c.AgoraMs = 25 * Min;
        Assert.Equal("melhor", r.Tique());
        Assert.Equal(new[] { "melhor" }, destinos);
    }

    [Fact]
    public void Com_intervalo_0_so_troca_quando_libera_hunt_nova()
    {
        var (c, r, destinos) = Periodica(false, 0);
        r.Tique();
        c.AgoraMs = 120 * Min;
        Assert.Null(r.Tique());
        Assert.Empty(destinos);
    }

    [Fact]
    public void Nao_reavalia_durante_uma_viagem()
    {
        var (c, r, destinos) = Periodica(true);
        r.Tique();
        c.AgoraMs = 30 * Min;
        Assert.Null(r.Tique());
        Assert.Empty(destinos);
    }

    [Fact]
    public void Fica_onde_esta_quando_a_atual_ja_e_a_escolhida()
    {
        var c = new ContextoFalso(JogadorDe(level: 100, huntSlug: "melhor"));
        var destinos = new List<string>();
        var r = new Rotacao(c, new OpcoesRotacao(() => CriterioRotacao.Xp, () => Candidatas, destinos.Add, IntervaloMs: () => 15 * Min));
        r.Tique();
        c.AgoraMs = 15 * Min;
        Assert.Null(r.Tique());
        Assert.Empty(destinos);
    }

    [Fact]
    public void Na_simulacao_tenta_uma_vez_e_encerra_como_simulada_sem_aviso()
    {
        var c = new ContextoFalso(JogadorDe(huntSlug: "a")) { Simulando = true };
        var v = new Viagem(c, 1000, 3000);
        v.Iniciar("b");
        c.AgoraMs = 1000;
        v.Tique();
        c.AgoraMs = 2000;
        v.Tique();
        Assert.Single(c.Enviados);
        c.AgoraMs = 3000;
        v.Tique();
        Assert.Equal(FimViagem.Simulada, v.Ultimo!.Fim);
        Assert.DoesNotContain(c.Memoria.Linhas, l => l.Nivel == PokeIdleDeck.Painel.Registro.NivelLog.Warn);
    }

    [Fact]
    public void Melhores_ordena_pelo_valor_e_usa_a_confianca_so_no_empate()
    {
        CandidataRotacao[] todas =
        [
            new("fraca-medida", 20, 100, 1, 1, Confianca.Alta),
            new("empate-baixa", 90, 500, 1, 1, Confianca.Baixa),
            new("empate-alta", 80, 500, 1, 1, Confianca.Alta),
            new("otima-sem-medicao", 250, 9_000, 1, 1, Confianca.Baixa),
            new("acima-do-nivel", 400, 99_000, 1, 1, Confianca.Alta),
        ];
        Assert.Equal(new[] { "otima-sem-medicao", "empate-alta", "empate-baixa", "fraca-medida" }, Rotacao.Melhores(todas, 300, CriterioRotacao.Lucro));
    }
}
