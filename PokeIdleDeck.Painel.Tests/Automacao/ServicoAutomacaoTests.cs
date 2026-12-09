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
            Func<string, int?>? especiePorNome = null)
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
                Log));
        }
    }

    private static JsonNode? Ev(string json) => JsonNode.Parse(json);

    [Fact]
    public void Com_a_chave_geral_desligada_nao_envia_nada()
    {
        var s = new Cenario(P0 with { AutoBallDex = true, Reposicao = Repor() });
        Assert.False(s.S.Viajar("b"));
        s.S.AoEventosBatalha(new[] { Ev("""{"k":"spawn","speciesId":99}""") });
        s.S.Tique();
        Assert.Empty(s.Postados);
    }

    [Fact]
    public void Com_a_chave_ligada_viaja_liga_a_bola_e_repoe()
    {
        var s = new Cenario(P0 with { Ligada = true, AutoBallDex = true, Reposicao = Repor() });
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
        var s = new Cenario(P0 with { Ligada = true, BolaSemParar = true },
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
                Ligada = true,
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
            P0 with { Ligada = true, Reposicao = Repor(), Rotacao = P0.Rotacao with { Ligada = true, ReavaliarMin = 1 } },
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
            P0 with { Ligada = true, MelhorAtivo = true, Rotacao = P0.Rotacao with { Ligada = true, Criterio = CriterioRotacao.Xp, ReavaliarMin = 1 } },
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
        var s = new Cenario(P0 with { Ligada = true });
        Assert.True(s.S.Viajar("b"));
        s.S.Tique();
        s.Jogador = null;
        s.Postados.Clear();
        s.S.Tique();
        Assert.Empty(s.Postados);
        Assert.Null(s.S.Modelo().Viagem);
        Assert.False(s.S.Viajar("b"));
    }
}
