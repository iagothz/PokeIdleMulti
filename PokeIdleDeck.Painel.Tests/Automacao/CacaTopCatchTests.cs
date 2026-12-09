using PokeIdleDeck.Painel.Analise;
using PokeIdleDeck.Painel.Automacao;
using PokeIdleDeck.Painel.Dominio;
using static PokeIdleDeck.Painel.Tests.Automacao.FakesAutomacao;

namespace PokeIdleDeck.Painel.Tests.Automacao;

public class CacaTopCatchTests
{
    private static Hunt H(string slug, double nivel, params int[] ids) =>
        new(slug, slug, nivel, null, null, ids.Select(i => new EspecieHunt(i, 1)).ToList());

    private static readonly Hunt[] Hunts = { H("geodude", 1, 74), H("pidgey", 2, 16), H("onix", 30, 95) };

    private static Jogador Jg(string huntSlug = "longe", bool vip = true, string auto = """{"autoBallSemParar":true,"ballIds":[1]}""") =>
        JogadorDe(huntSlug: huntSlug, vip: vip, capturadas: new HashSet<int>(), automacao: Auto(auto));

    private sealed class Cenario
    {
        public ContextoFalso C { get; }

        public string? Semana { get; set; } = "2026-11-29";

        public HashSet<string>? Capturadas { get; set; } = new();

        public List<string> Viagens { get; } = new();

        public bool Ocupada { get; set; }

        public ResultadoViagem? Ultima { get; set; }

        public long LimiteMs { get; set; } = 20 * 60_000;

        public CacaTopCatch Caca { get; }

        public Cenario(Jogador? j = null)
        {
            C = new ContextoFalso(j ?? Jg());
            Caca = new CacaTopCatch(C, new OpcoesCaca(
                () => Semana,
                pulados => Capturadas is null ? null : AlvosTopCatch.Calcular(Hunts, 100, Capturadas, pulados),
                () => LimiteMs,
                Viagens.Add,
                () => Ocupada,
                () => Ultima));
        }
    }

    [Fact]
    public void Vai_para_a_primeira_hunt_com_especie_que_falta()
    {
        var s = new Cenario();
        s.Caca.Tique();
        Assert.Equal(new[] { "geodude" }, s.Viagens);
        Assert.Equal(FaseCaca.Indo, s.Caca.Status!.Fase);
        Assert.Equal(3, s.Caca.Status.Restantes);
        Assert.True(s.Caca.Ativa());
    }

    [Fact]
    public void Fica_na_hunt_ate_capturar_e_entao_segue_para_a_proxima()
    {
        var s = new Cenario(Jg("geodude"));
        s.Caca.Tique();
        Assert.Empty(s.Viagens);
        Assert.Equal(FaseCaca.Cacando, s.Caca.Status!.Fase);
        Assert.Equal(0, s.Caca.Status.Desde);
        s.C.AgoraMs = 60_000;
        s.Caca.Tique();
        Assert.Empty(s.Viagens);
        s.Capturadas!.Add("74");
        s.Caca.Tique();
        Assert.Equal(new[] { "pidgey" }, s.Viagens);
    }

    [Fact]
    public void Pula_a_hunt_quando_o_tempo_esgota_sem_captura()
    {
        var s = new Cenario(Jg("geodude"));
        s.Caca.Tique();
        s.C.AgoraMs = 20 * 60_000;
        s.Caca.Tique();
        s.Caca.Tique();
        Assert.Equal(new[] { "pidgey" }, s.Viagens);
        Assert.Equal(new[] { "geodude" }, s.Caca.Status!.Pulados);
    }

    [Fact]
    public void Limite_zero_nunca_desiste_da_hunt()
    {
        var s = new Cenario(Jg("geodude")) { LimiteMs = 0 };
        s.Caca.Tique();
        s.C.AgoraMs = 10 * 3_600_000;
        s.Caca.Tique();
        Assert.Empty(s.Viagens);
        Assert.Equal(FaseCaca.Cacando, s.Caca.Status!.Fase);
        Assert.Empty(s.Caca.Status.Pulados);
    }

    [Fact]
    public void Pula_a_hunt_depois_de_duas_viagens_que_nao_chegaram()
    {
        var s = new Cenario();
        s.Caca.Tique();
        s.Ultima = new ResultadoViagem("geodude", FimViagem.TempoEsgotado, 1, 3);
        s.Caca.Tique();
        Assert.Empty(s.Caca.Status!.Pulados);
        s.Ultima = new ResultadoViagem("geodude", FimViagem.TempoEsgotado, 2, 3);
        s.Caca.Tique();
        Assert.Equal(new[] { "geodude" }, s.Caca.Status!.Pulados);
        s.Caca.Tique();
        Assert.Equal("pidgey", s.Viagens[^1]);
    }

    [Fact]
    public void Espera_a_lista_da_semana_e_conclui_quando_nao_falta_nada()
    {
        var s = new Cenario { Capturadas = null };
        s.Caca.Tique();
        Assert.Equal(FaseCaca.AguardandoLista, s.Caca.Status!.Fase);
        s.Capturadas = new HashSet<string> { "74", "16", "95" };
        s.Caca.Tique();
        Assert.Equal(FaseCaca.Concluido, s.Caca.Status!.Fase);
        Assert.False(s.Caca.Ativa());
    }

    [Fact]
    public void Nao_viaja_enquanto_outra_viagem_esta_em_curso()
    {
        var s = new Cenario { Ocupada = true };
        s.Caca.Tique();
        Assert.Empty(s.Viagens);
        Assert.Equal(FaseCaca.Indo, s.Caca.Status!.Fase);
    }

    [Fact]
    public void Liga_lancar_sem_parar_quando_chega_sem_bola_automatica()
    {
        var s = new Cenario(Jg("geodude", auto: """{"autoBallAteCapturar":true}"""));
        s.Caca.Tique();
        Assert.Single(s.C.Enviados);
        var o = s.C.Enviados[0].Comando.Corpo();
        Assert.Equal("auto.set", s.C.Enviados[0].Comando.T);
        Assert.True(o["autoBallSemParar"]!.GetValue<bool>());
        Assert.False(o["autoBallAteCapturar"]!.GetValue<bool>());
        Assert.Equal("[1]", o["ballIds"]!.ToJsonString());
        s.Caca.Tique();
        Assert.Single(s.C.Enviados);
    }

    [Fact]
    public void Sem_vip_nao_caca_e_a_virada_da_semana_limpa_as_puladas()
    {
        var sem = new Cenario(Jg(vip: false));
        sem.Caca.Tique();
        Assert.Equal(FaseCaca.SemVip, sem.Caca.Status!.Fase);
        Assert.Empty(sem.Viagens);
        var s = new Cenario(Jg("geodude"));
        s.Caca.Pular("geodude");
        s.Caca.Tique();
        Assert.Equal(new[] { "geodude" }, s.Caca.Status!.Pulados);
        s.Semana = "2026-12-06";
        s.Caca.Tique();
        Assert.Empty(s.Caca.Status!.Pulados);
    }

    [Fact]
    public void Na_simulacao_liga_lancar_sem_parar_uma_vez_so()
    {
        var s = new Cenario(Jg("geodude", auto: """{"autoBallAteCapturar":true}"""));
        s.C.Simulando = true;
        s.Caca.Tique();
        s.C.AgoraMs = 6000;
        s.Caca.Tique();
        Assert.Single(s.C.Enviados);
    }
}
