using PokeIdleDeck.Painel.Analise;
using PokeIdleDeck.Painel.Dominio;
using PokeIdleDeck.Painel.Dominio.Sessao;

namespace PokeIdleDeck.Painel.Conta;

public sealed record AnaliseDoPokemon(
    PokemonJogador Pokemon,
    double AbatesH,
    double XpPokemonH,
    double XpTreinadorH,
    double GoldH,
    double TAbateS,
    double AcoesPorAbate,
    double? SegundosParaDesmaiar);

public sealed record AnaliseDeHunt(string Slug, string Nome, double Nivel, AnaliseDoPokemon Analise);

public sealed class ServicoSimulacao(Func<EstadoJogo> estado, Func<CatalogoEspecies?> especies)
{
    private const long DiaMs = 86_400_000;

    private sealed record Caso(Sessao Sessao, PokemonJogador Pokemon, Hunt Hunt, AjustesCombate Dia);

    public Func<Hunt, ResultadoSimulacao?>? SimuladorPara(PokemonJogador pk, AjustesCombate? ajustes = null)
    {
        if (especies() is not { } catalogo || Atacantes.De(pk, catalogo) is not { } atacante)
            return null;
        var e = estado();
        var parametros = (ajustes ?? AjustesCombate.Nenhum).Aplicar(e.ParametrosCombate);
        var tabela = e.TabelaTipos;
        return hunt => Simulador.SimularHunt(atacante, hunt, catalogo, tabela, parametros);
    }

    public double FatorBikeAtual() => Bicicleta.FatorBike(estado().Jogador()?.Bicicleta);

    private double FatorDaSessao(Sessao s) => s.Bicicleta.Definido ? Bicicleta.FatorBike(s.Bicicleta.Valor) : FatorBikeAtual();

    public Calibracao? Calibracao(IReadOnlyList<Sessao> sessoes)
    {
        var atual = FatorBikeAtual();
        var casos = CasosDeCalibracao(sessoes);
        var amostras = new List<AmostraComponentes>();
        foreach (var c in casos)
        {
            if (SimuladorPara(c.Pokemon, c.Dia)?.Invoke(c.Hunt) is not { } sim)
                continue;
            amostras.Add(new AmostraComponentes(
                c.Sessao.Abates,
                c.Sessao.MsAtivo,
                c.Sessao.GolpesDados,
                sim.AcoesPorAbateMedio * c.Sessao.Abates,
                (c.Sessao.Fases?.DeslocamentoMs ?? 0) * FatorDaSessao(c.Sessao) / atual,
                c.Sessao.Fases?.EsperaMs ?? 0,
                c.Sessao.Fases?.Ondas ?? 0));
        }
        var componentes = Calibracoes.CalibrarComponentes(amostras);
        var ajustes = new AjustesCombate(
            componentes?.FatorDano is double fd && fd != 0 ? fd : null,
            componentes?.DeslocamentoPorAbateS,
            componentes?.EsperaPorOndaS);
        var residual = Calibracoes.Calibrar(casos
            .Select(c =>
            {
                var deslocamento = ajustes.DeslocamentoPorAbateS is double d
                    ? new AjustesCombate(DeslocamentoPorAbateS: d * atual / FatorDaSessao(c.Sessao))
                    : null;
                var sim = SimuladorPara(c.Pokemon, ajustes.Com(c.Dia).Com(deslocamento))?.Invoke(c.Hunt);
                return sim is null ? null : new AmostraCalibracao(c.Sessao.Abates, c.Sessao.MsAtivo, sim.AbatesH);
            })
            .OfType<AmostraCalibracao>()
            .ToList());
        return residual is null ? null : residual with { Componentes = componentes, Ajustes = ajustes };
    }

    public ProjecaoSessao? Projetar(Sessao sessao, Calibracao? calibracao, PokemonJogador? para = null)
    {
        var e = estado();
        var hunt = e.HuntPorSlug(sessao.HuntSlug);
        var dia = DiaDaSessao(sessao);
        if (hunt is null || dia is null || sessao.Pokemon is not { } registro)
            return null;
        var atual = e.Jogador()?.Pokemons.FirstOrDefault(p => p.Id.Texto == registro.Id);
        if (atual is null || Projecao.PokemonNaEpoca(sessao, atual) is not { } epoca)
            return null;
        var ajustes = calibracao?.Ajustes ?? AjustesCombate.Nenhum;
        var deslocamentoEpoca = ajustes.DeslocamentoPorAbateS is double d
            ? new AjustesCombate(DeslocamentoPorAbateS: d * FatorBikeAtual() / FatorDaSessao(sessao))
            : null;
        var simEpoca = SimuladorPara(epoca.Pokemon, ajustes.Com(dia).Com(deslocamentoEpoca))?.Invoke(hunt);
        var alvo = para ?? atual;
        var simAgora = SimuladorPara(alvo, ajustes)?.Invoke(hunt);
        if (simEpoca is null || simAgora is null)
            return null;
        return Projecao.ProjetarSessao(sessao, simEpoca.AbatesH, simAgora.AbatesH, epoca.Pokemon.Level, alvo.Level, epoca.Reconstruida);
    }

    private static double? NivelMedio(double? inicial, double? final)
    {
        if (inicial is not double i)
            return final;
        return final is double f ? Js.Round((i + f) / 2) : i;
    }

    private List<Caso> CasosDeCalibracao(IReadOnlyList<Sessao> sessoes)
    {
        var e = estado();
        var pokemons = e.Jogador()?.Pokemons ?? [];
        var casos = new List<Caso>();
        foreach (var sessao in sessoes)
        {
            var hunt = e.HuntPorSlug(sessao.HuntSlug);
            var dia = DiaDaSessao(sessao);
            if (sessao.Pokemon is not { } registro || hunt is null || dia is null)
                continue;
            var atual = pokemons.FirstOrDefault(p => p.Id.Texto == registro.Id);
            var nivel = NivelMedio(registro.Level, registro.LevelFinal);
            var mesmoNivel = atual?.Level == nivel;
            var pk = atual ?? Projecao.SoId(registro.Id);
            if (registro.SpeciesId is double esp)
                pk = pk with { SpeciesId = (int)esp };
            if (nivel is double n)
                pk = pk with { Level = n };
            if (!mesmoNivel)
                pk = pk with { Stats = null, MaxHp = null };
            casos.Add(new Caso(sessao, pk, hunt, dia));
        }
        return casos;
    }

    private AjustesCombate? DiaDaSessao(Sessao sessao)
    {
        if (sessao.Sazonal is { } z)
            return new AjustesCombate(TipoSazonal: Talvez<string?>.De(z.Tipo), EscudoSazonal: z.Escudo);
        var fim = estado().FimDiaSazonal;
        var deHoje = fim is double f && sessao.Inicio >= f - DiaMs && sessao.Inicio < f;
        return deHoje ? AjustesCombate.Nenhum : null;
    }

    public IReadOnlyList<AnaliseDeHunt> MelhoresHunts(PokemonJogador pokemon, IReadOnlyList<Hunt> hunts, string criterio, int limite, Calibracao? calibracao, Multiplicadores mult)
    {
        if (SimuladorPara(pokemon, calibracao?.Ajustes) is not { } simular)
            return [];
        var lista = new List<AnaliseDeHunt>();
        foreach (var hunt in hunts)
            if (simular(hunt) is { } sim)
                lista.Add(new AnaliseDeHunt(hunt.Slug, string.IsNullOrEmpty(hunt.Nome) ? hunt.Slug : hunt.Nome, hunt.Nivel, Analisar(pokemon, hunt, sim, calibracao, mult)));
        return lista
            .OrderByDescending(a => criterio == "xp" ? a.Analise.XpPokemonH : a.Analise.GoldH)
            .Take(limite)
            .ToList();
    }

    public IReadOnlyList<PokemonJogador> Equipe(Jogador j)
    {
        if (!j.Pokemons.Any(p => p.Slot is not null))
            return j.Pokemons;
        return j.Pokemons.Where(p => p.Slot is not null || p.Id.Texto == j.ActiveId).ToList();
    }

    public IReadOnlyList<AnaliseDoPokemon> AnalisarTime(Hunt hunt, IReadOnlyList<PokemonJogador> time, Calibracao? calibracao, Multiplicadores mult) =>
        time
            .Select(pk => SimuladorPara(pk, calibracao?.Ajustes)?.Invoke(hunt) is { } sim ? Analisar(pk, hunt, sim, calibracao, mult) : null)
            .OfType<AnaliseDoPokemon>()
            .OrderByDescending(a => a.XpPokemonH)
            .ToList();

    private static AnaliseDoPokemon Analisar(PokemonJogador pokemon, Hunt hunt, ResultadoSimulacao sim, Calibracao? calibracao, Multiplicadores mult)
    {
        var ajuste = calibracao?.Fator ?? 1;
        var abatesH = sim.AbatesH * ajuste;
        var xp = FormulasJogo.XpDoNivel(hunt.Nivel);
        return new AnaliseDoPokemon(
            pokemon,
            abatesH,
            abatesH * xp * mult.XpPokemon,
            abatesH * xp * mult.XpTreinador,
            abatesH * FormulasJogo.OuroPorAbate(hunt.Nivel, mult.BonusLootPct),
            sim.TAbateMedioS / ajuste,
            sim.AcoesPorAbateMedio,
            sim.SegundosParaDesmaiar);
    }
}
