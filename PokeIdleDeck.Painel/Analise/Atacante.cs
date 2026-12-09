using PokeIdleDeck.Painel.Dominio;

namespace PokeIdleDeck.Painel.Analise;

public sealed record Atacante(
    Especie Especie,
    double Nivel,
    Ivs Ivs,
    double Qualidade,
    double Mult,
    Bases? StatsProntos = null,
    double? HpCombate = null,
    string? TmElemental = null,
    bool? TmFisico = null,
    bool? TmAoe = null);

public static class Atacantes
{
    private static Bases? StatsCompletos(Stats? s) =>
        s is { Hp: double hp, Atk: double atk, Def: double def, SpAtk: double spAtk, SpDef: double spDef, Speed: double speed }
            ? new Bases(hp, atk, def, spAtk, spDef, speed)
            : null;

    public static Atacante? De(PokemonJogador pk, CatalogoEspecies catalogo)
    {
        var especie = catalogo.Obter(pk.SpeciesId);
        if (especie?.Bases is not { } b)
            return null;
        var r = pk.Refino;
        var bases = new Bases(
            b.Hp + (r?.Hp ?? 0),
            b.Atk + (r?.Atk ?? 0),
            b.Def + (r?.Def ?? 0),
            b.SpAtk + (r?.SpAtk ?? 0),
            b.SpDef + (r?.SpDef ?? 0),
            b.Speed);
        return new Atacante(
            especie with { Bases = bases },
            pk.Level ?? 1,
            pk.Ivs is { } ivs ? Ivs.De(ivs) : Ivs.De(Combate.IvMedio),
            pk.Quality ?? 1,
            Combate.MultDeNascenca(pk.Potencia, pk.Shiny),
            StatsCompletos(pk.Stats),
            pk.MaxHp,
            pk.TmElemental,
            pk.TmFisico,
            pk.TmAoe);
    }
}
