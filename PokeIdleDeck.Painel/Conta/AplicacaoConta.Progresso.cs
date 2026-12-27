using PokeIdleDeck.Painel.Analise;
using PokeIdleDeck.Painel.Dominio;
using PokeIdleDeck.Painel.Dominio.Sessao;

namespace PokeIdleDeck.Painel.Conta;

public sealed record RefinoStat(string Stat, double Pontos, double Proximo);

public sealed record AtivoNoProgresso(PokemonJogador Pokemon, double XpH, ProgressoEvolucao? Evolucao, IReadOnlyList<RefinoStat> Refino);

public sealed record ReceptorNoProgresso(ReceptorXp Receptor, PokemonJogador? Pokemon, double XpH, PrevisaoNivel? Previsao);

public sealed record CurvaDaHunt(string HuntNome, string? TipoSazonal, Curva Curva, ProjecaoCurva Projecao, BonusNoTempo Bonus);

public enum RitmoProgresso
{
    Sessao,
    Simulado,
    Nenhum,
}

public sealed record ModeloProgresso(
    double? NivelTreinador,
    double? XpTreinador,
    double XpTreinadorH,
    AtivoNoProgresso? Ativo,
    IReadOnlyList<PokemonTravado> Travados,
    RitmoProgresso Ritmo,
    RitmoXp RitmoTreinador,
    RitmoXp RitmoPokemon,
    IReadOnlyList<BonusAtivo> BonusAtivos,
    CurvaDaHunt? CurvaNivel,
    IReadOnlyList<ReceptorNoProgresso> XpShare);

public sealed partial class AplicacaoConta
{
    private sealed record RitmosCompletos(RitmoXp Treinador, RitmoXp Pokemon, BonusNoTempo Bonus, Multiplicadores Mult, long Agora);

    private RitmosCompletos RitmosDeXpCompletos(Hunt? hunt, double abatesH, double medidoTreinador, double medidoPokemon)
    {
        var agora = _agora();
        var entrada = EntradaMultiplicadores.De(_estado.Bonus(agora), agora);
        var mult = Multiplicadores.Calcular(entrada);
        var faixas = Multiplicadores.FaixasDeBonus(entrada);
        var xpBasePorAbate = hunt is null ? 0 : FormulasJogo.XpDoNivel(hunt.Nivel);
        var xpHBase = abatesH > 0 ? abatesH * xpBasePorAbate : 0;
        RitmoXp Ritmo(QuemGanhaXp quem, double medido) =>
            xpHBase > 0 ? new RitmoXp(xpHBase, faixas, quem) : new RitmoXp(Math.Max(0, medido), [FaixaBonus.Neutra], quem);
        return new RitmosCompletos(
            Ritmo(QuemGanhaXp.XpTreinador, medidoTreinador),
            Ritmo(QuemGanhaXp.XpPokemon, medidoPokemon),
            new BonusNoTempo(xpBasePorAbate, faixas),
            mult,
            agora);
    }

    private static double XpHAgora(RitmoXp r) => r.XpHBase * Multiplicadores.FaixaEm(r.Faixas, 0).Faixa.De(r.Quem);

    private ModeloProgresso? MontarProgresso(Sessao? atual, Precos precos)
    {
        var jogador = _estado.Jogador();
        if (jogador is null)
            return null;
        var ativo = _estado.PokemonAtivo();
        var taxas = atual is not null && atual.MsAtivo >= ModeloConta.AmostraRitmoMs ? Analise.Taxas.De(atual, precos) : null;
        var simulado = ativo is null ? null : _cacheTime?.Linhas.FirstOrDefault(l => l.Pokemon.Id.Texto == ativo.Id.Texto);
        var ritmo = taxas is not null ? RitmoProgresso.Sessao : simulado is not null ? RitmoProgresso.Simulado : RitmoProgresso.Nenhum;
        var hunt = _estado.HuntPorSlug(atual?.HuntSlug ?? jogador.HuntSlug);
        var ritmos = RitmosDeXpCompletos(
            hunt,
            taxas?.AbatesH ?? simulado?.AbatesH ?? 0,
            taxas?.XpTreinadorH ?? simulado?.XpTreinadorH ?? 0,
            taxas?.XpPokemonH ?? simulado?.XpPokemonH ?? 0);
        var xpTreinadorH = XpHAgora(ritmos.Treinador);
        var xpPokemonH = XpHAgora(ritmos.Pokemon);
        var especie = _especies.Obter(ativo?.SpeciesId);
        var xpPorAbate = ritmos.Bonus.XpBasePorAbate * ritmos.Mult.XpPokemon;
        AtivoNoProgresso? noProgresso = ativo is null
            ? null
            : new AtivoNoProgresso(
                ativo,
                xpPokemonH,
                especie is null ? null : Progressao.ProgressoEvolucao(ativo, especie.EvolveLevel, especie.EvolvesToId, xpPorAbate, ritmos.Pokemon),
                RefinoDe(ativo.Refino));
        var xpShare = XpShare.ReceptoresXp(jogador.ActiveId, jogador.Casas, jogador.Pokemons).Select(receptor =>
        {
            var pokemon = jogador.Pokemons.FirstOrDefault(p => p.Id.Texto == receptor.PokemonId);
            var ritmoReceptor = ritmos.Pokemon with { XpHBase = ritmos.Pokemon.XpHBase * receptor.Pct };
            return new ReceptorNoProgresso(
                receptor,
                pokemon,
                xpPokemonH * receptor.Pct,
                pokemon is null ? null : Metas.PrevisaoDeNivel(new ProgressoXp(pokemon.Level, pokemon.Xp, pokemon.XpNivel, pokemon.XpProximo), ritmoReceptor));
        }).ToList();
        return new ModeloProgresso(
            jogador.Level,
            jogador.Xp,
            xpTreinadorH,
            noProgresso,
            Progressao.PokemonsTravados(jogador.Pokemons, jogador.Level, jogador.Xp, ritmos.Treinador),
            ritmo,
            ritmos.Treinador,
            ritmos.Pokemon,
            ritmos.Mult.Ativos,
            ativo is not null && hunt is not null ? CurvaDaHuntMemo(hunt, ativo, atual, jogador.Level) : null,
            xpShare);
    }

    private static IReadOnlyList<RefinoStat> RefinoDe(Stats? refino)
    {
        if (refino is null)
            return [];
        (string Nome, double? Pontos)[] campos =
        [
            ("hp", refino.Hp), ("atk", refino.Atk), ("def", refino.Def),
            ("spAtk", refino.SpAtk), ("spDef", refino.SpDef), ("speed", refino.Speed),
        ];
        return campos
            .Where(c => c.Pontos is not null)
            .Select(c => new RefinoStat(c.Nome, c.Pontos!.Value, Progressao.CustoRefino(c.Pontos!.Value).Proximo))
            .ToList();
    }

    private const long JanelaCurvaMs = 5_000;
    private readonly Memo<CurvaDaHunt?> _memoCurva = new();

    private CurvaDaHunt? CurvaDaHuntMemo(Hunt hunt, PokemonJogador ativo, Sessao? atual, double? nivelTreinador) =>
        _memoCurva.Obter(
            [_versaoSessoes, hunt.Slug, ativo.Id.Texto, ativo.Level, nivelTreinador, _estado.ParametrosCombate.TipoSazonal, atual?.Id, _agora() / JanelaCurvaMs],
            () => CurvaDaHunt(hunt, ativo, atual, nivelTreinador));

    private CurvaDaHunt? CurvaDaHunt(Hunt hunt, PokemonJogador ativo, Sessao? atual, double? nivelTreinador)
    {
        if (ativo.Level is not double nivel)
            return null;
        var tipoSazonal = _estado.ParametrosCombate.TipoSazonal;
        var trechos = CurvaNivel.TrechosDaHunt(_sessoes.Values, atual, hunt.Slug, ativo.Id.Texto, Talvez<string?>.De(tipoSazonal));
        if (CurvaNivel.Ajustar(trechos) is not { } ajustada)
            return null;
        var ritmos = RitmosDeXpCompletos(hunt, 0, 0, 0);
        var curva = ajustada with { XpPorAbate = ritmos.Bonus.XpBasePorAbate * ritmos.Mult.XpPokemon };
        double? limite = nivelTreinador is double t ? t + Progressao.FolgaNivelPokemon : null;
        return new CurvaDaHunt(
            string.IsNullOrEmpty(hunt.Nome) ? hunt.Slug : hunt.Nome,
            tipoSazonal,
            curva,
            CurvaNivel.Projetar(curva, new NivelXp(nivel, ativo.Xp), limite, ritmos.Bonus),
            ritmos.Bonus);
    }
}
