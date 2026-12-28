using PokeIdleDeck.Painel.Dominio;

namespace PokeIdleDeck.Painel.Analise;

public sealed record EstagioEvolutivo(int Estagio, int Elos);

public sealed record CapturaPorBola(long BolaId, string Nome, double Preco, double Chance, double BolasPorCaptura, double CustoPorCaptura);

public sealed record CapturaDaEspecie(int PokeId, string Nome, double Peso, IReadOnlyList<CapturaPorBola> PorBola, long? MelhorBolaId);

public static class Economia
{
    public const int FragmentosPorOvo = 10;
    private const double MultCorpoCaido = 1.4;
    private const double CatchRateGarantido = 255;
    private const double PrecoSemNpc = 6.5e9;
    private const double ChanceOvoBase = 1.0 / 150_000;
    private const double PassoOvo = 0.04;
    private const int ProfundidadeMaxima = 8;

    private static readonly IReadOnlyDictionary<int, int[]> EscadaTeto = new Dictionary<int, int[]>
    {
        [1] = [100],
        [2] = [40, 100],
        [3] = [20, 40, 100],
        [4] = [20, 40, 70, 100],
    };

    private static readonly IReadOnlyDictionary<int, double> FatorDoDegrau = new Dictionary<int, double>
    {
        [20] = 2.8669,
        [40] = 3.5745,
        [100] = 4.4681,
    };

    private static readonly double[] ChancePedraPorEstagio = [0.002, 0.0035, 0.005];

    private static readonly IReadOnlyDictionary<string, string> PedraPorTipo = new Dictionary<string, string>
    {
        ["NORMAL"] = "Sun Stone",
        ["FIRE"] = "Fire Stone",
        ["WATER"] = "Water Stone",
        ["GRASS"] = "Leaf Stone",
        ["ELECTRIC"] = "Thunder Stone",
        ["ICE"] = "Ice Stone",
        ["FIGHTING"] = "Punch Stone",
        ["POISON"] = "Venom Stone",
        ["GROUND"] = "Earth Stone",
        ["FLYING"] = "Feather Stone",
        ["PSYCHIC"] = "Enigma Stone",
        ["BUG"] = "Cocoon Stone",
        ["ROCK"] = "Rock Stone",
        ["GHOST"] = "Darkness Stone",
        ["DRAGON"] = "Ancient Stone",
        ["DARK"] = "Darkness Stone",
        ["STEEL"] = "Metal Stone",
        ["FAIRY"] = "Heart Stone",
    };

    private static readonly double[] DegrausOvo =
    [
        5000, 5400, 5900, 6400, 6950, 8000, 8600, 10000, 11250, 12750, 14350, 16000, 20000, 21200, 25000,
        26150, 27500, 28950, 30450, 35150, 40000, 42800, 46150, 49650, 53350, 64950, 75000, 84650, 95950,
        108000, 120550, 160300,
    ];

    private static Dictionary<int, int> Alturas(IEnumerable<int> ids, IReadOnlyList<(int De, int Para)> elos)
    {
        var alturas = ids.ToDictionary(id => id, _ => 0);
        for (var passagem = 0; passagem < ProfundidadeMaxima; passagem++)
        {
            var mudou = false;
            foreach (var (de, para) in elos)
            {
                if (alturas[de] + 1 <= alturas[para])
                    continue;
                alturas[para] = alturas[de] + 1;
                mudou = true;
            }

            if (!mudou)
                break;
        }

        return alturas;
    }

    public static IReadOnlyDictionary<int, EstagioEvolutivo> EstagiosEvolutivos(CatalogoEspecies catalogo)
    {
        var ids = catalogo.Todas().Select(e => e.PokeId).ToList();
        var elos = ids.SelectMany(id => catalogo.Destinos(id).Select(d => (De: id, Para: d))).ToList();
        var atras = Alturas(ids, elos);
        var frente = Alturas(ids, elos.Select(e => (e.Para, e.De)).ToList());
        return ids.ToDictionary(id => id, id => new EstagioEvolutivo(atras[id], atras[id] + frente[id] + 1));
    }

    public static int TetoDeCaptura(int pokeId, IReadOnlyDictionary<int, EstagioEvolutivo> estagios)
    {
        if (!estagios.TryGetValue(pokeId, out var info))
            return 100;
        var escada = EscadaTeto[Math.Min(Math.Max(info.Elos, 1), 4)];
        return escada[Math.Min(info.Estagio, escada.Length - 1)];
    }

    public static double FatorDeCaptura(int teto, bool peloDegrau, double preco, double raridadeDiv)
    {
        if (peloDegrau)
            return FatorDoDegrau.TryGetValue(teto, out var f) ? f : FatorDoDegrau[100];
        var raridade = Math.Log10(Math.Max(100, double.IsNaN(preco) ? 0 : preco)) - 1;
        return 1 + Math.Pow(raridade, 3) / raridadeDiv;
    }

    public static double ChanceDeCaptura(double catchRate, double fator, ParametrosCaptura c)
    {
        if (catchRate >= CatchRateGarantido)
            return 1;
        return Math.Max(c.Piso, Math.Min(c.Teto, c.Base * (catchRate / fator) * MultCorpoCaido));
    }

    private static int DexDe(int id) => id < 1000 ? id : id % 1000;

    private static double PontosTotais(Hunt hunt) => Js.OuUm(hunt.Especies.Sum(e => Math.Max(0, e.Pontos)));

    public static IReadOnlyList<CapturaDaEspecie> AnalisarCaptura(
        Hunt hunt,
        CatalogoEspecies catalogo,
        IReadOnlyList<Bola> bolas,
        ParametrosCaptura c,
        IReadOnlyList<Hunt> todasHunts)
    {
        var estagios = EstagiosEvolutivos(catalogo);
        var emHunt = todasHunts.SelectMany(h => h.Especies.Select(e => DexDe(e.PokeId))).ToHashSet();
        var total = PontosTotais(hunt);
        var comTaxa = bolas.Where(b => (b.CatchRate ?? 0) > 0).ToList();
        var r = new List<CapturaDaEspecie>();
        foreach (var (pokeId, pontos) in hunt.Especies)
        {
            if (catalogo.Obter(pokeId) is not { } esp)
                continue;
            var fator = FatorDeCaptura(
                TetoDeCaptura(pokeId, estagios),
                emHunt.Contains(DexDe(pokeId)),
                esp.PriceNpc > 0 ? esp.PriceNpc : PrecoSemNpc,
                c.RaridadeDiv);
            var porBola = comTaxa.Select(b =>
            {
                var chance = ChanceDeCaptura(b.CatchRate ?? 0, fator, c);
                var preco = b.PriceGold ?? 0;
                return new CapturaPorBola(b.Id, b.Name ?? b.Nome ?? $"Bola {b.Id}", preco, chance, 1 / chance, preco / chance);
            }).ToList();
            var melhor = porBola.OrderBy(b => b.CustoPorCaptura).FirstOrDefault();
            r.Add(new CapturaDaEspecie(pokeId, esp.Nome, Math.Max(0, pontos) / total, porBola, melhor?.BolaId));
        }

        return r;
    }

    private static double ChancePedraDoEstagio(int pokeId, IReadOnlyDictionary<int, EstagioEvolutivo> estagios) =>
        !estagios.TryGetValue(pokeId, out var info) || info.Elos <= 1
            ? ChancePedraPorEstagio[^1]
            : ChancePedraPorEstagio[Math.Min(info.Estagio, ChancePedraPorEstagio.Length - 1)];

    public static double FatorLoot(double bonusLootPct) => 1 + Math.Max(0, bonusLootPct) / 100;

    public static IReadOnlyDictionary<string, double> PedrasPorAbate(Hunt hunt, CatalogoEspecies catalogo, double bonusLootPct = 0) =>
        PedrasPorAbate(hunt, catalogo, EstagiosEvolutivos(catalogo), bonusLootPct);

    public static IReadOnlyDictionary<string, double> PedrasPorAbate(Hunt hunt, CatalogoEspecies catalogo, IReadOnlyDictionary<int, EstagioEvolutivo> estagios, double bonusLootPct)
    {
        var total = PontosTotais(hunt);
        var r = new Dictionary<string, double>();
        foreach (var (pokeId, pontos) in hunt.Especies)
        {
            if (catalogo.Obter(pokeId) is not { } esp)
                continue;
            var chance = (catalogo.ChancePedra(pokeId) ?? ChancePedraDoEstagio(pokeId, estagios)) * FatorLoot(bonusLootPct);
            var pedras = esp.Tipos.Select(t => PedraPorTipo.GetValueOrDefault(t)).OfType<string>().Distinct();
            foreach (var pedra in pedras)
                r[pedra] = r.GetValueOrDefault(pedra) + Math.Max(0, pontos) / total * chance;
        }

        return r;
    }

    public static double ChanceFragmentoOvoShiny(Hunt hunt) => ChanceFragmentoOvoShiny(hunt.Nivel, hunt.Area);

    public static double ChanceFragmentoOvoShiny(double nivel, string? area = null)
    {
        if (area == "outland" || !(nivel >= DegrausOvo[0]))
            return 0;
        var degrau = DegrausOvo.Count(n => n <= nivel);
        return ChanceOvoBase + (degrau - 1) * ChanceOvoBase * PassoOvo;
    }
}
