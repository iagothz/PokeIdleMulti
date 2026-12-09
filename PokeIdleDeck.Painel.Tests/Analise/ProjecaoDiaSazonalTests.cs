using PokeIdleDeck.Painel.Analise;
using PokeIdleDeck.Painel.Dominio;
using PokeIdleDeck.Painel.Dominio.Sessao;
using static PokeIdleDeck.Painel.Tests.Analise.Dados;

namespace PokeIdleDeck.Painel.Tests.Analise;

public sealed class ProjecaoDiaSazonalTests
{
    private const long Hora = 3_600_000;
    private const long Fim = 10 * DiaSazonal.DiaMs;
    private const long Inicio = Fim - DiaSazonal.DiaMs;

    private static Sessao SessaoBase(Action<Sessao>? extra = null)
    {
        var s = Sessao.NovaSessao("h", "H", 0);
        s.MsAtivo = Hora;
        s.Abates = 600;
        s.Pokemon = new PokemonDaSessao("9", 6, 200, 210);
        s.Sazonal = new SazonalDaSessao("FIRE", false);
        extra?.Invoke(s);
        return s;
    }

    private static readonly PokemonJogador Atual = Pokemon("""{"id":"9","speciesId":6,"level":468,"ivs":{"atk":20},"stats":{"atk":2000}}""");

    private static ProjecaoSessao P(double abatesHAgora, bool reconstruida = false) => new(0, abatesHAgora, 1, null, null, null, reconstruida);

    [Fact]
    public void Copia_so_os_campos_de_combate_do_pokemon()
    {
        var f = Projecao.FichaDe(Pokemon("""{"id":9,"speciesId":6,"level":207,"ivs":{"atk":31},"quality":1.2,"nome":"X"}"""));
        Assert.Equal(("9", (double?)6, (double?)207, (double?)1.2), (f.Id, f.SpeciesId, f.Level, f.Quality));
        Assert.Equal(new Dictionary<string, double> { ["atk"] = 31 }, f.Ivs);
        Assert.Null(f.Stats);
        Assert.Null(f.Potencia);
    }

    [Fact]
    public void Usa_a_ficha_gravada_recalculando_os_stats_no_nivel_medio_da_sessao()
    {
        var r = Projecao.PokemonNaEpoca(SessaoBase(s => s.Ficha = new FichaCombate { Id = "9", Level = 200, Ivs = new() { ["atk"] = 31 }, Stats = new() { ["atk"] = 900 } }), Atual)!;
        Assert.False(r.Reconstruida);
        Assert.Equal(("9", (double?)205, (double?)31), (r.Pokemon.Id.Texto, r.Pokemon.Level, r.Pokemon.Ivs?.Atk));
        Assert.Null(r.Pokemon.Stats);
        var mesmoNivel = Projecao.PokemonNaEpoca(SessaoBase(s =>
        {
            s.Pokemon = new PokemonDaSessao("9", null, 200);
            s.Ficha = new FichaCombate { Id = "9", Level = 200, Stats = new() { ["atk"] = 900 } };
        }), Atual)!;
        Assert.Equal(new Stats(null, 900, null, null, null, null), mesmoNivel.Pokemon.Stats);
    }

    [Fact]
    public void Sem_ficha_reconstroi_pelo_pokemon_de_hoje_no_nivel_da_epoca()
    {
        var r = Projecao.PokemonNaEpoca(SessaoBase(), Atual)!;
        Assert.True(r.Reconstruida);
        Assert.Equal(("9", (double?)205, (double?)20), (r.Pokemon.Id.Texto, r.Pokemon.Level, r.Pokemon.Ivs?.Atk));
        Assert.Null(r.Pokemon.Stats);
        Assert.Null(Projecao.PokemonNaEpoca(SessaoBase(), null));
        Assert.Null(Projecao.PokemonNaEpoca(SessaoBase(s => s.Pokemon = null), Atual));
    }

    [Fact]
    public void Multiplica_o_medido_pela_razao_simulacao_de_hoje_sobre_a_da_epoca()
    {
        var p = Projecao.ProjetarSessao(SessaoBase(), 500, 650, 205, 468, false)!;
        Assert.Equal(600, p.AbatesHMedido, 6);
        Assert.Equal(1.3, p.Razao, 10);
        Assert.Equal(780, p.AbatesHAgora, 6);
        Assert.Equal(((double?)205, (double?)468, "FIRE"), (p.NivelEpoca, p.NivelAgora, p.TipoSazonal));
        Assert.Null(Projecao.ProjetarSessao(SessaoBase(), 0, 650, 1, 2, false));
        Assert.Null(Projecao.ProjetarSessao(SessaoBase(s => s.Abates = 0), 1, 1, 1, 2, false));
    }

    [Fact]
    public void Agrega_as_sessoes_da_hunt_pesando_pelo_tempo()
    {
        var r = Projecao.AgregarProjecoes([new(Hora, 0, P(600)), new(3 * Hora, 0, P(1000, true))], 0)!;
        Assert.Equal(900, r.AbatesH, 6);
        Assert.Equal((2, 4 * Hora, 1), (r.Sessoes, r.MsAtivo, r.Reconstruidas));
        Assert.Equal(4 * Hora, r.MsEfetivo, 6);
        Assert.Null(Projecao.AgregarProjecoes([], 0));
    }

    [Fact]
    public void Sessoes_antigas_perdem_peso_pela_idade_meia_vida_de_6h()
    {
        const long agora = 48 * Hora;
        var r = Projecao.AgregarProjecoes([new(9 * Hora, agora - 36 * Hora, P(1100)), new(Hora / 4, agora, P(950))], agora)!;
        var pesoAntiga = 9 * Hora * Math.Pow(0.5, 6);
        Assert.Equal(pesoAntiga + Hora / 4, r.MsEfetivo, 3);
        Assert.Equal((1100 * pesoAntiga + 950 * (Hora / 4)) / r.MsEfetivo, r.AbatesH, 6);
        Assert.True(r.AbatesH < 1010);
        var antigas = Projecao.AgregarProjecoes([new(Hora, 0, P(700))], 1e15)!;
        Assert.Equal((700d, 0d), (antigas.AbatesH, antigas.MsEfetivo));
        Assert.Equal(9.25 * Hora, r.MsAtivo, 6);
    }

    private static Sessao S(long inicio, string? tipo = null)
    {
        var s = Sessao.NovaSessao("h", "H", inicio);
        if (tipo is not null)
            s.Sazonal = new SazonalDaSessao(tipo, false);
        return s;
    }

    [Fact]
    public void Detecta_a_troca_pelo_tipo_da_ultima_sessao_do_dia_anterior() =>
        Assert.Equal(new MudancaSazonal("FIRE", "STEEL", Inicio), DiaSazonal.Mudanca([S(Inicio - 5000, "GRASS"), S(Inicio - 1000, "FIRE")], "STEEL", Fim));

    [Fact]
    public void Nao_avisa_quando_o_tipo_e_o_mesmo_sem_sessoes_de_ontem_ou_sem_dia_conhecido()
    {
        Assert.Null(DiaSazonal.Mudanca([S(Inicio - 1000, "STEEL")], "STEEL", Fim));
        Assert.Null(DiaSazonal.Mudanca([S(Inicio - DiaSazonal.DiaMs - 1, "FIRE")], "STEEL", Fim));
        Assert.Null(DiaSazonal.Mudanca([S(Inicio - 1000)], "STEEL", Fim));
        Assert.Null(DiaSazonal.Mudanca([S(Inicio - 1000, "FIRE")], null, Fim));
        Assert.Null(DiaSazonal.Mudanca([S(Inicio - 1000, "FIRE")], "STEEL", null));
    }

    [Fact]
    public void Ignora_sessoes_do_proprio_dia() => Assert.Null(DiaSazonal.Mudanca([S(Inicio + 10, "STEEL")], "STEEL", Fim));

    [Fact]
    public void Diz_se_o_ativo_perdeu_ou_ganhou_o_bonus_do_dia()
    {
        var m = new MudancaSazonal("FIRE", "STEEL", 0);
        Assert.Equal(EfeitoSazonal.Perdeu, DiaSazonal.EfeitoNoAtivo(["FIRE", "FLYING"], m));
        Assert.Equal(EfeitoSazonal.Ganhou, DiaSazonal.EfeitoNoAtivo(["STEEL"], m));
        Assert.Null(DiaSazonal.EfeitoNoAtivo(["WATER"], m));
        Assert.Null(DiaSazonal.EfeitoNoAtivo(["FIRE", "STEEL"], m));
    }

    [Fact]
    public void Ajustar_a_bike_nao_altera_a_sessao_original()
    {
        var s = SessaoBase(x =>
        {
            x.Bicicleta = Talvez<Raridade?>.De(null);
            x.Fases = x.Fases with { DeslocamentoMs = 600_000 };
        });
        var ajustada = Bicicleta.AjustarSessaoABike(s, 2);
        Assert.Equal((Hora, 600_000L), (s.MsAtivo, s.Fases.DeslocamentoMs));
        Assert.Equal((Hora - 300_000, 300_000L), (ajustada.MsAtivo, ajustada.Fases.DeslocamentoMs));
    }
}
