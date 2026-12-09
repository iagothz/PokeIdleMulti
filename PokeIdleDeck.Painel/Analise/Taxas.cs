using System.Globalization;
using PokeIdleDeck.Painel.Dominio.Sessao;

namespace PokeIdleDeck.Painel.Analise;

public sealed record Precos(Func<long, double> Bola, Func<long, double> Item);

public sealed record Custos(double Bolas, double Pocoes, double Revives, double Total);

public sealed record DropSessaoAgregado(string? Nome, long Qtd);

public interface IContadores
{
    long MsAtivo { get; }
    double XpTreinador { get; }
    double XpPokemon { get; }
    double Gold { get; }
    int Abates { get; }
    IReadOnlyDictionary<string, int> BolasUsadas { get; }
    IReadOnlyDictionary<string, int> PocoesUsadas { get; }
    IReadOnlyDictionary<string, int> RevivesUsados { get; }
    double VendasAuto { get; }
}

public sealed record ContadoresAgregados(
    int Sessoes,
    long MsAtivo,
    double XpTreinador,
    double XpPokemon,
    double Gold,
    int Abates,
    IReadOnlyDictionary<string, int> Bolas,
    IReadOnlyDictionary<string, int> Pocoes,
    IReadOnlyDictionary<string, int> Revives,
    IReadOnlyDictionary<string, DropSessaoAgregado> Drops,
    double VendasAuto) : IContadores
{
    public IReadOnlyDictionary<string, int> BolasUsadas => Bolas;
    public IReadOnlyDictionary<string, int> PocoesUsadas => Pocoes;
    public IReadOnlyDictionary<string, int> RevivesUsados => Revives;
}

public sealed record Taxas(
    long MsAtivo,
    double XpTreinadorH,
    double XpPokemonH,
    double GoldH,
    double AbatesH,
    double AbatesMin,
    double CustoH,
    double LucroLiquidoH,
    double VendasAutoH,
    double LucroRealH,
    double CustoPorAbate,
    Custos Custos)
{
    public const long MsMinimoRitmo = 60_000;

    private static double SomaPreco(IReadOnlyDictionary<string, int> mapa, Func<long, double> preco) =>
        mapa.Sum(kv => long.TryParse(kv.Key, NumberStyles.Integer, CultureInfo.InvariantCulture, out var id) ? Math.Max(0, Js.OuZero(preco(id))) * kv.Value : 0);

    public static Custos CustosDe(IReadOnlyDictionary<string, int> bolas, IReadOnlyDictionary<string, int> pocoes, IReadOnlyDictionary<string, int> revives, Precos precos)
    {
        var b = SomaPreco(bolas, precos.Bola);
        var p = SomaPreco(pocoes, precos.Item);
        var r = SomaPreco(revives, precos.Item);
        return new Custos(b, p, r, b + p + r);
    }

    public static Taxas De(IContadores c, Precos precos)
    {
        var horas = Math.Max(c.MsAtivo, MsMinimoRitmo) / 3_600_000.0;
        var custos = CustosDe(c.BolasUsadas, c.PocoesUsadas, c.RevivesUsados, precos);
        double PorHora(double v) => v / horas;
        return new Taxas(
            c.MsAtivo,
            PorHora(c.XpTreinador),
            PorHora(c.XpPokemon),
            PorHora(c.Gold),
            PorHora(c.Abates),
            PorHora(c.Abates) / 60,
            PorHora(custos.Total),
            PorHora(c.Gold - custos.Total),
            PorHora(c.VendasAuto),
            PorHora(c.Gold + c.VendasAuto - custos.Total),
            c.Abates > 0 ? custos.Total / c.Abates : 0,
            custos);
    }

    public static Taxas De(Sessao s, Precos precos) => De(Contadores(s), precos);

    public static ContadoresAgregados Contadores(Sessao s) =>
        new(1, s.MsAtivo, s.XpTreinador, s.XpPokemon, s.Gold, s.Abates, s.Bolas, s.Pocoes, s.Revives, new Dictionary<string, DropSessaoAgregado>(), s.VendasAuto);

    public static ContadoresAgregados Agregar(IReadOnlyList<Sessao> sessoes)
    {
        var bolas = new Dictionary<string, int>();
        var pocoes = new Dictionary<string, int>();
        var revives = new Dictionary<string, int>();
        var drops = new Dictionary<string, DropSessaoAgregado>();
        long ms = 0;
        double xpT = 0, xpP = 0, gold = 0, vendas = 0;
        var abates = 0;
        foreach (var s in sessoes)
        {
            vendas += s.VendasAuto;
            ms += s.MsAtivo;
            xpT += s.XpTreinador;
            xpP += s.XpPokemon;
            gold += s.Gold;
            abates += s.Abates;
            SomarMapa(bolas, s.Bolas);
            SomarMapa(pocoes, s.Pocoes);
            SomarMapa(revives, s.Revives);
            foreach (var (k, d) in s.Drops)
            {
                var atual = drops.GetValueOrDefault(k) ?? new DropSessaoAgregado(string.IsNullOrEmpty(d.Nome) ? null : d.Nome, 0);
                drops[k] = atual with { Qtd = atual.Qtd + d.Qtd };
            }
        }

        return new ContadoresAgregados(sessoes.Count, ms, xpT, xpP, gold, abates, bolas, pocoes, revives, drops, vendas);
    }

    private static void SomarMapa(Dictionary<string, int> destino, Dictionary<string, int> origem)
    {
        foreach (var (k, v) in origem)
            destino[k] = destino.GetValueOrDefault(k) + v;
    }

    public static double? Mediana(IReadOnlyList<double> valores)
    {
        var v = valores.Where(double.IsFinite).Order().ToList();
        if (v.Count == 0)
            return null;
        var meio = v.Count / 2;
        return v.Count % 2 == 1 ? v[meio] : (v[meio - 1] + v[meio]) / 2;
    }
}
