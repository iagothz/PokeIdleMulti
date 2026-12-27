using PokeIdleDeck.Painel.Dominio;

namespace PokeIdleDeck.Painel.Analise;

public enum Classificacao
{
    Vantagem,
    Neutro,
    Desvantagem,
    Desconhecido,
}

public sealed record TiposPokemon(IReadOnlyList<string> Ataque, IReadOnlyList<string> Defesa);

public sealed record AvaliacaoTipo(double? Ofensiva, double? Defensiva, Classificacao Classificacao, bool Perigo, int EspeciesConhecidas, int EspeciesTotal);

public sealed record SugestaoTime(PokemonJogador Pokemon, AvaliacaoTipo Avaliacao, double Pontuacao);

public static class DicasTipo
{
    private const double DefensivaMinima = 0.25;
    private const double FatorNivelMinimo = 0.01;

    public static TiposPokemon? TiposDoPokemon(PokemonJogador? pk, CatalogoEspecies catalogo)
    {
        if (pk is null)
            return null;
        var especie = catalogo.Obter(pk.SpeciesId);
        var defesa = (pk.Tipos is { Count: > 0 } t ? t : especie?.Tipos ?? []).Select(x => x.ToUpperInvariant()).ToList();
        IReadOnlyList<string> ataque = especie?.TiposAtaque is { Count: > 0 } a ? a : defesa;
        if (ataque.Count == 0 && defesa.Count == 0)
            return null;
        return new TiposPokemon(ataque, defesa);
    }

    public static Classificacao Classificar(double? ofensiva) => ofensiva switch
    {
        null => Classificacao.Desconhecido,
        >= 1.5 => Classificacao.Vantagem,
        < 1 => Classificacao.Desvantagem,
        _ => Classificacao.Neutro,
    };

    public static AvaliacaoTipo AvaliarHunt(Hunt hunt, TiposPokemon? tipos, CatalogoEspecies catalogo, IReadOnlyDictionary<string, IReadOnlyDictionary<string, double>> tabela)
    {
        double pesoTotal = 0, ofensiva = 0, defensiva = 0;
        var conhecidas = 0;
        foreach (var (pokeId, pontos) in hunt.Especies)
        {
            var esp = catalogo.Obter(pokeId);
            if (esp is null || esp.Tipos.Count == 0 || tipos is null)
                continue;
            var peso = Js.OuUm(Math.Max(0, pontos));
            conhecidas++;
            pesoTotal += peso;
            ofensiva += Tipos.MelhorEfetividade(tipos.Ataque, esp.Tipos, tabela) * peso;
            defensiva += Tipos.MelhorEfetividade(esp.TiposAtaque, tipos.Defesa, tabela) * peso;
        }

        double? of = pesoTotal > 0 ? ofensiva / pesoTotal : null;
        double? df = pesoTotal > 0 ? defensiva / pesoTotal : null;
        return new AvaliacaoTipo(of, df, Classificar(of), df >= 2, conhecidas, hunt.Especies.Count);
    }

    public static double? PontuarParaHunt(AvaliacaoTipo avaliacao, double? nivel, Hunt hunt)
    {
        if (avaliacao.Ofensiva is not double ofensiva)
            return null;
        var defensiva = Math.Max(avaliacao.Defensiva ?? 1, DefensivaMinima);
        var fatorNivel = nivel is not double n || hunt.Nivel <= 0 || n >= hunt.Nivel ? 1 : Math.Sqrt(Math.Max(n / hunt.Nivel, FatorNivelMinimo));
        return ofensiva / Math.Sqrt(defensiva) * fatorNivel;
    }

    public static SugestaoTime? MelhorDoTime(Hunt hunt, IReadOnlyList<PokemonJogador> time, CatalogoEspecies catalogo, IReadOnlyDictionary<string, IReadOnlyDictionary<string, double>> tabela)
    {
        SugestaoTime? melhor = null;
        foreach (var pokemon in time)
        {
            var avaliacao = AvaliarHunt(hunt, TiposDoPokemon(pokemon, catalogo), catalogo, tabela);
            if (PontuarParaHunt(avaliacao, pokemon.Level, hunt) is not double pontuacao)
                continue;
            if (melhor is null || pontuacao > melhor.Pontuacao)
                melhor = new SugestaoTime(pokemon, avaliacao, pontuacao);
        }

        return melhor;
    }
}
