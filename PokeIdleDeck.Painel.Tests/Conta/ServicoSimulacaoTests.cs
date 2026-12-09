using System.Text.Json.Nodes;
using PokeIdleDeck.Painel.Analise;
using PokeIdleDeck.Painel.Conta;
using PokeIdleDeck.Painel.Dominio;
using PokeIdleDeck.Painel.Dominio.Sessao;
using static PokeIdleDeck.Painel.Tests.Analise.Dados;

namespace PokeIdleDeck.Painel.Tests.Conta;

public sealed class ServicoSimulacaoTests
{
    private const long Hora = 3_600_000;
    private const long Dia = 86_400_000;

    private static (ServicoSimulacao Servico, EstadoJogo Estado) Criar(Action<JsonObject>? extra = null)
    {
        var w = Welcome.DeepClone().AsObject();
        extra?.Invoke(w["estado"]!.AsObject());
        var estado = new EstadoJogo(new LogMemoria());
        estado.AplicarMensagem(w);
        return (new ServicoSimulacao(() => estado, () => Especies), estado);
    }

    private static Sessao NovaSessao(string slug, long inicio = 0, Action<Sessao>? extra = null)
    {
        var s = Sessao.NovaSessao(slug, slug, inicio);
        s.MsAtivo = Hora;
        s.Abates = 100;
        s.Pokemon = new PokemonDaSessao("1", 4, 5);
        s.Sazonal = new SazonalDaSessao(null, false);
        extra?.Invoke(s);
        return s;
    }

    private static ResultadoSimulacao Simular(ServicoSimulacao sv, PokemonJogador pk, Hunt h, AjustesCombate? a = null) => sv.SimuladorPara(pk, a)!(h)!;

    [Fact]
    public void Simula_a_hunt_para_um_pokemon_do_jogador()
    {
        var (sv, estado) = Criar();
        Assert.True(Simular(sv, estado.PokemonAtivo()!, estado.HuntPorSlug("geodude")!).AbatesH > 0);
        Assert.Null(sv.SimuladorPara(Pokemon("""{"id":"x","speciesId":999}""")));
    }

    [Fact]
    public void Calibra_com_as_sessoes_que_registraram_o_pokemon()
    {
        var (sv, estado) = Criar();
        var sim = Simular(sv, estado.PokemonAtivo()!, estado.HuntPorSlug("bellsprout")!);
        var sessao = NovaSessao("bellsprout", 0, s => s.Abates = (int)Js.Round(sim.AbatesH * 0.5));
        var semPokemon = NovaSessao("bellsprout", 0, s =>
        {
            s.Id = "b";
            s.Abates = sessao.Abates;
            s.Pokemon = null;
        });
        var inexistente = NovaSessao("inexistente", 0, s =>
        {
            s.Id = "c";
            s.Abates = sessao.Abates;
        });
        var c = sv.Calibracao([sessao, semPokemon, inexistente]);
        Assert.Equal(1, c?.Sessoes);
        Assert.Equal(0.5, c!.Fator, 2);
    }

    [Fact]
    public void Projeta_a_sessao_de_outro_pokemon_para_o_pokemon_pedido()
    {
        var (sv, estado) = Criar();
        var hunt = estado.HuntPorSlug("geodude")!;
        var charmander = estado.Jogador()!.Pokemons[0];
        var squirtle = estado.Jogador()!.Pokemons[1];
        var sessao = NovaSessao("geodude");
        var propria = sv.Projetar(sessao, null)!;
        var outra = sv.Projetar(sessao, null, squirtle)!;
        var simCharmander = Simular(sv, charmander, hunt).AbatesH;
        var simSquirtle = Simular(sv, squirtle, hunt).AbatesH;
        Assert.True(Math.Abs(simSquirtle - simCharmander) >= 0.5);
        Assert.Equal(simSquirtle / simCharmander, outra.AbatesHAgora / propria.AbatesHAgora, 6);
        Assert.Equal(8, outra.NivelAgora);
        Assert.Equal(5, propria.NivelAgora);
    }

    [Fact]
    public void Calibra_dano_deslocamento_e_espera_pelos_componentes_medidos()
    {
        var (sv, estado) = Criar();
        var hunt = estado.HuntPorSlug("geodude")!;
        var sim = Simular(sv, estado.PokemonAtivo()!, hunt);
        var sessao = NovaSessao("geodude", 0, s =>
        {
            s.GolpesDados = (int)Js.Round(sim.AcoesPorAbateMedio * 100 / 4);
            s.Fases = new Fases(1_000_000, 150_000, 80_000, 40);
        });
        var c = sv.Calibracao([sessao])!;
        Assert.Equal(4, c.Componentes!.FatorDano!.Value, 1);
        Assert.Equal((1.5, 2.0), (c.Ajustes!.DeslocamentoPorAbateS!.Value, c.Ajustes.EsperaPorOndaS!.Value));
        Assert.True(Simular(sv, estado.PokemonAtivo()!, hunt, c.Ajustes).AcoesPorAbateMedio < sim.AcoesPorAbateMedio);
    }

    [Fact]
    public void Converte_o_deslocamento_medido_de_bike_para_a_bike_atual()
    {
        var (sv, estado) = Criar(e => e["bicicleta"] = new JsonObject { ["equipadaRar"] = "comum" });
        var hunt = estado.HuntPorSlug("geodude")!;
        Sessao Base(Action<Sessao>? x = null) => NovaSessao("geodude", 0, s =>
        {
            s.Fases = new Fases(1_000_000, 300_000, 80_000, 40);
            x?.Invoke(s);
        });
        var aPe = sv.Calibracao([Base(s => s.Bicicleta = Talvez<Raridade?>.De(null))])!;
        Assert.Equal(1.5, aPe.Ajustes!.DeslocamentoPorAbateS!.Value, 10);
        var mesma = sv.Calibracao([Base(s => s.Bicicleta = Talvez<Raridade?>.De(Raridade.Comum))])!;
        Assert.Equal(3, mesma.Ajustes!.DeslocamentoPorAbateS!.Value, 10);
        Assert.Equal(3, sv.Calibracao([Base()])!.Ajustes!.DeslocamentoPorAbateS!.Value, 10);
        Assert.Equal(mesma.Fator, aPe.Fator, 6);
        Assert.True(Simular(sv, estado.PokemonAtivo()!, hunt, aPe.Ajustes).AbatesH > Simular(sv, estado.PokemonAtivo()!, hunt, mesma.Ajustes).AbatesH);
    }

    [Fact]
    public void Simula_cada_sessao_no_seu_proprio_dia_sazonal()
    {
        const long fim = 10 * Dia;
        var (sv, estado) = Criar(e => e["diaSazonal"] = new JsonObject { ["tipo"] = "FIRE", ["fim"] = fim });
        var hunt = estado.HuntPorSlug("geodude")!;
        var pk = estado.PokemonAtivo()!;
        var semBonus = Simular(sv, pk, hunt, new AjustesCombate(TipoSazonal: Talvez<string?>.De(null)));
        var comFogo = Simular(sv, pk, hunt);
        Assert.True(comFogo.AcoesPorAbateMedio < semBonus.AcoesPorAbateMedio);
        Sessao Base(long inicio, Action<Sessao> x) => NovaSessao("geodude", inicio, s =>
        {
            s.Id = $"s-{inicio}";
            s.Fases = new Fases(1_000_000, 100_000, 10_000, 10);
            s.Sazonal = null;
            x(s);
        });
        var diaSemBonus = Base(1_000, s =>
        {
            s.GolpesDados = (int)Js.Round(semBonus.AcoesPorAbateMedio * 100);
            s.Sazonal = new SazonalDaSessao(null, false);
        });
        Assert.Equal(1, sv.Calibracao([diaSemBonus])!.Componentes!.FatorDano!.Value, 1);
        var deHoje = Base(fim - 1_000, s => s.GolpesDados = (int)Js.Round(comFogo.AcoesPorAbateMedio * 100));
        var antiga = Base(fim - 3 * Dia, s => s.GolpesDados = 1);
        var c2 = sv.Calibracao([deHoje, antiga])!;
        Assert.Equal(1, c2.Sessoes);
        Assert.Equal(1, c2.Componentes!.FatorDano!.Value, 1);
    }

    [Fact]
    public void Simula_a_sessao_no_nivel_medio_entre_o_inicial_e_o_final()
    {
        var (sv, estado) = Criar();
        var hunt = estado.HuntPorSlug("geodude")!;
        var nivelMedio = Simular(sv, estado.PokemonAtivo()! with { Level = 9 }, hunt);
        var sessao = NovaSessao("geodude", 0, s =>
        {
            s.GolpesDados = (int)Js.Round(nivelMedio.AcoesPorAbateMedio * 100);
            s.Fases = new Fases(1_000_000, 100_000, 10_000, 10);
            s.Pokemon = new PokemonDaSessao("1", 4, 5, 13);
        });
        Assert.Equal(1, sv.Calibracao([sessao])!.Componentes!.FatorDano!.Value, 1);
    }

    [Fact]
    public void Analisa_o_time_na_hunt_do_melhor_para_o_pior_XP()
    {
        var (sv, estado) = Criar();
        var hunt = estado.HuntPorSlug("geodude")!;
        var time = sv.AnalisarTime(hunt, estado.Jogador()!.Pokemons, new Calibracao(1, 1), Multiplicadores.Neutros);
        Assert.Equal(["Squirtle", "Charmander"], time.Select(t => t.Pokemon.Nome));
        Assert.Equal(time[0].AbatesH * FormulasJogo.XpDoNivel(hunt.Nivel), time[0].XpPokemonH, 6);
        Assert.True(time[0].TAbateS > 0);
    }

    [Fact]
    public void Com_slots_no_estado_analisa_so_a_equipe()
    {
        var (sv, estado) = Criar(e =>
        {
            var pks = e["pokemons"]!.AsArray();
            pks[0]!.AsObject()["slot"] = 0;
        });
        Assert.Equal(["Charmander"], sv.Equipe(estado.Jogador()!).Select(p => p.Nome));
    }

    [Fact]
    public void Melhores_hunts_ordena_pelo_criterio_e_respeita_o_limite()
    {
        var (sv, estado) = Criar();
        var pk = estado.PokemonAtivo()!;
        var xp = sv.MelhoresHunts(pk, estado.Hunts, "xp", 2, null, Multiplicadores.Neutros);
        Assert.Equal(2, xp.Count);
        Assert.True(xp[0].Analise.XpPokemonH >= xp[1].Analise.XpPokemonH);
        var gold = sv.MelhoresHunts(pk, estado.Hunts, "gold", 10, null, Multiplicadores.Neutros);
        Assert.True(gold.Zip(gold.Skip(1)).All(p => p.First.Analise.GoldH >= p.Second.Analise.GoldH));
        Assert.Empty(sv.MelhoresHunts(Pokemon("""{"id":"x","speciesId":999}"""), estado.Hunts, "xp", 3, null, Multiplicadores.Neutros));
    }

    [Fact]
    public void Sessao_de_pokemon_fora_do_time_ou_de_hunt_sumida_e_pulada()
    {
        var (sv, estado) = Criar();
        var sim = Simular(sv, estado.PokemonAtivo()!, estado.HuntPorSlug("bellsprout")!);
        var abates = (int)Js.Round(sim.AbatesH * 0.5);
        var foraDoTime = NovaSessao("bellsprout", 0, s =>
        {
            s.Id = "fora";
            s.Abates = abates * 10;
            s.Pokemon = new PokemonDaSessao("77", null, 5);
        });
        var sumida = NovaSessao("hunt-que-sumiu", 0, s =>
        {
            s.Id = "sumida";
            s.Abates = abates * 10;
        });
        var valida = NovaSessao("bellsprout", 0, s => s.Abates = abates);
        var c = sv.Calibracao([foraDoTime, sumida, valida])!;
        Assert.Equal(1, c.Sessoes);
        Assert.Equal(0.5, c.Fator, 2);
        Assert.Null(sv.Projetar(foraDoTime, c));
        Assert.Null(sv.Projetar(sumida, c));
        Assert.NotNull(sv.Projetar(valida, c));
    }
}
