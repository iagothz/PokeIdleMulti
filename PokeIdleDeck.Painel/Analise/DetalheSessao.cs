using System.Globalization;
using PokeIdleDeck.Painel.Dominio;
using PokeIdleDeck.Painel.Dominio.Sessao;

namespace PokeIdleDeck.Painel.Analise;

public sealed record NomesDetalhe(Func<long, string> Bola, Func<long, string> Item, Func<int, string> Especie);

public sealed record LinhaQuantidade(string Nome, double Qtd, double? Valor);

public sealed record TotaisDetalhe(double XpTreinador, double XpPokemon, double Gold, double Lucro, double Custo, double VendasAuto);

public sealed record ContagensDetalhe(int Abates, int Capturas, int Fugas, int Desmaios, double XpPerdido, int ShiniesVistos, int Shinies);

public sealed record CombateDetalhe(int GolpesDados, double DanoCausado, int GolpesRecebidos, int GolpesSuperEfetivos, double DanoRecebido);

public sealed record PokemonDoDetalhe(string Nome, double? NivelInicial, double? NivelFinal);

public sealed record ResultadoDetalheSessao(
    string Id,
    string HuntSlug,
    string HuntNome,
    long Inicio,
    long Fim,
    long MsAtivo,
    long MsTotal,
    Taxas Taxas,
    TotaisDetalhe Totais,
    ContagensDetalhe Contagens,
    CombateDetalhe Combate,
    PokemonDoDetalhe? Pokemon,
    string? Sazonal,
    Raridade? Bicicleta,
    IReadOnlyList<string>? Bonus,
    IReadOnlyList<LinhaQuantidade> Consumo,
    IReadOnlyList<LinhaQuantidade> Drops,
    IReadOnlyList<LinhaQuantidade> Spawns);

public static class DetalheSessao
{
    private const double HoraMs = 3_600_000;

    private static long? Id(string chave) => long.TryParse(chave, NumberStyles.Integer, CultureInfo.InvariantCulture, out var id) ? id : null;

    private static IEnumerable<LinhaQuantidade> Ordenar(IEnumerable<LinhaQuantidade> linhas) =>
        linhas.OrderByDescending(l => l.Valor ?? 0).ThenByDescending(l => l.Qtd);

    private static IEnumerable<LinhaQuantidade> Linhas(IReadOnlyDictionary<string, int> mapa, Func<long, string> nome, Func<long, double>? preco) =>
        Ordenar(mapa.Where(kv => kv.Value > 0).Select(kv =>
        {
            var id = Id(kv.Key) ?? 0;
            return new LinhaQuantidade(nome(id), kv.Value, preco is null ? null : Math.Max(0, Js.OuZero(preco(id))) * kv.Value);
        }));

    public static ResultadoDetalheSessao Detalhar(Sessao s, Precos precos, NomesDetalhe nomes)
    {
        var taxas = Taxas.De(s, precos);
        var horas = s.MsAtivo / HoraMs;
        var ficha = s.Pokemon;
        return new ResultadoDetalheSessao(
            s.Id,
            s.HuntSlug,
            s.HuntNome,
            s.Inicio,
            s.Fim,
            s.MsAtivo,
            Math.Max(0, s.Fim - s.Inicio),
            taxas,
            new TotaisDetalhe(s.XpTreinador, s.XpPokemon, s.Gold, taxas.LucroRealH * horas, taxas.CustoH * horas, s.VendasAuto),
            new ContagensDetalhe(s.Abates, s.Capturas, s.Fugas, s.Desmaios, s.XpPerdido, s.ShiniesVistos, s.Shinies),
            new CombateDetalhe(s.GolpesDados, s.DanoCausado, s.GolpesRecebidos, s.GolpesSuperEfetivos, s.DanoRecebido),
            ficha is null ? null : new PokemonDoDetalhe(ficha.SpeciesId is double sp ? nomes.Especie((int)sp) : $"#{ficha.Id}", ficha.Level, ficha.LevelFinal ?? ficha.Level),
            s.Sazonal?.Tipo,
            s.Bicicleta.Definido ? s.Bicicleta.Valor : null,
            s.Bonus?.Ativos,
            Linhas(s.Bolas, nomes.Bola, precos.Bola)
                .Concat(Linhas(s.Pocoes, nomes.Item, precos.Item))
                .Concat(Linhas(s.Revives, nomes.Item, precos.Item))
                .Concat(Linhas(s.Tokens, nomes.Item, precos.Item))
                .ToList(),
            Ordenar(s.Drops.Where(kv => kv.Value.Qtd > 0).Select(kv => new LinhaQuantidade(
                kv.Value.Nome ?? nomes.Item(Id(kv.Key) ?? 0),
                kv.Value.Qtd,
                Id(kv.Key) is long id ? Math.Max(0, Js.OuZero(precos.Item(id))) * kv.Value.Qtd : 0))).ToList(),
            Linhas(s.Spawns, id => nomes.Especie((int)id), null).ToList());
    }
}
