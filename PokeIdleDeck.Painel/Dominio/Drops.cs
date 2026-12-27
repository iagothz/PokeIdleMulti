using System.Text.Json;
using System.Text.Json.Nodes;

namespace PokeIdleDeck.Painel.Dominio;

public sealed record TierOutland(int Tier, int Numero, string Rotulo, double Nivel, double Mult);

public sealed record DropFixo(long ItemId, string Nome, double Chance);

public sealed record DropBoss(long ItemId, string Nome, double? Chance, double Qtd);

public sealed record EntradaBoss(long ItemId, double Qtd, string Nome);

public sealed record BossCatalogo(
    string Key,
    string Nome,
    double? Nivel,
    int? Posicao,
    EntradaBoss? Entrada,
    IReadOnlyList<DropBoss> Drops,
    IReadOnlyDictionary<string, IReadOnlyList<DropBoss>> DropsPorPremio);

public sealed record ParametrosDrops(IReadOnlyList<DropFixo> Outland, IReadOnlyList<TierOutland> Tiers, IReadOnlyList<BossCatalogo> Bosses)
{
    public static ParametrosDrops Padrao { get; } = Drops.LerParametros(new JsonObject());
}

public static class Drops
{
    public const int IdBaseOutland = 100;
    public const double ChanceFragmentoPadrao = 0.000004;
    public const double ChanceBossTokenPadrao = 0.0001;
    public const long BossTokenId = 70000;
    public const long FragmentoChaveId = 70011;
    public const long FragmentoShinyStoneId = 70012;
    public const long FragmentoBicicletaId = 70013;
    public const long OssoSacrificioId = 70018;
    public const long FragmentoOvoShinyId = 70017;
    public const double ChanceOvoShinyBase = 1d / 150_000;
    public const double PassoRelativoOvoShiny = 0.04;

    public static IReadOnlyList<(double Nivel, double Mult)> EscadaOutland { get; } = new (double, double)[]
    {
        (150, 1), (500, 1.1), (750, 1.15), (1_000, 1.25), (1_250, 1.3), (1_500, 1.5), (1_800, 1.65), (2_000, 1.85),
        (2_250, 2), (2_500, 2.15), (3_000, 2.3), (3_250, 2.45), (3_500, 2.6), (4_000, 2.75), (5_000, 3), (6_000, 3.25),
        (7_000, 3.5), (8_000, 3.75), (10_000, 4), (11_000, 4.25), (12_000, 4.5), (14_000, 5), (15_000, 5.25), (17_000, 6),
        (19_000, 6.5), (21_000, 7), (24_000, 7.5), (28_000, 8), (32_000, 8.5), (36_000, 9), (38_000, 9.5), (40_000, 10),
        (41_000, 10.5), (43_000, 11), (45_000, 12), (48_000, 13), (52_000, 14), (58_000, 16), (60_000, 17), (65_000, 20),
    };

    public static IReadOnlyList<double> DegrausOvoShiny { get; } = new double[]
    {
        5000, 5400, 5900, 6400, 6950, 8000, 8600, 10000, 11250, 12750, 14350, 16000, 20000, 21200, 25000,
        26150, 27500, 28950, 30450, 35150, 40000, 42800, 46150, 49650, 53350, 64950, 75000, 84650, 95950,
        108000, 120550, 160300,
    };

    public static IReadOnlyList<TierOutland> TiersOutlandPadrao { get; } =
        EscadaOutland.Select((d, i) => new TierOutland(IdBaseOutland + i + 1, i + 1, $"Outland {i + 1}", d.Nivel, d.Mult)).ToList();

    public static ParametrosDrops LerParametros(JsonNode? welcome)
    {
        var token = Chance(Json.Campo(welcome, "chanceBossToken"), Json.Tem(welcome, "chanceBossToken"));
        var tiers = new List<TierOutland>();
        if (Json.Campo(welcome, "outlandTiers") is JsonArray listaTiers)
            foreach (var t in listaTiers)
                if (LerTier(t) is { } tier)
                    tiers.Add(tier);
        var bosses = new List<BossCatalogo>();
        if (Json.Campo(welcome, "bossesCatalogo") is JsonArray listaBosses)
            foreach (var b in listaBosses)
                if (LerBoss(b) is { } boss)
                    bosses.Add(boss);
        var outland = new List<DropFixo>
        {
            new(BossTokenId, "Boss Token", token ?? ChanceBossTokenPadrao),
            Fragmento(Json.Campo(Json.Campo(welcome, "casas"), "fragmento"), FragmentoChaveId, "Key Fragment", "itemId"),
            Fragmento(Json.Campo(welcome, "shinyStone"), FragmentoShinyStoneId, "Shiny Stone Fragment", "fragmentoId"),
            Fragmento(Json.Campo(Json.Campo(welcome, "bicicletas"), "fragmento"), FragmentoBicicletaId, "Bicycle Fragment", "itemId"),
            new(OssoSacrificioId, "Sacrifice Bone", ChanceFragmentoPadrao),
        };
        return new ParametrosDrops(
            outland,
            tiers.Count > 0 ? tiers.OrderBy(t => t.Nivel).ToList() : TiersOutlandPadrao.ToList(),
            bosses);
    }

    private static double? Coagido(JsonNode? objeto, string chave)
    {
        var d = Json.CoagirCampo(objeto, chave);
        return double.IsFinite(d) ? d : null;
    }

    private static double? Chance(JsonNode? no, bool presente)
    {
        var d = Json.Coagir(no, presente);
        return double.IsFinite(d) && d >= 0 && d <= 1 ? d : null;
    }

    private static long? Id(JsonNode? objeto, string chave) =>
        Coagido(objeto, chave) is double d && Json.Inteiro(d) && d > 0 ? (long)d : null;

    private static DropFixo Fragmento(JsonNode? bruto, long idPadrao, string nome, string campoId)
    {
        var objeto = bruto is JsonObject ? bruto : null;
        var chance = objeto is null ? null : Chance(Json.Campo(objeto, "chanceDrop"), Json.Tem(objeto, "chanceDrop"));
        var id = objeto is null ? null : Id(objeto, campoId);
        return new DropFixo(id ?? idPadrao, nome, chance ?? ChanceFragmentoPadrao);
    }

    private static TierOutland? LerTier(JsonNode? t)
    {
        if (t is not JsonObject o || Id(o, "tier") is not long tier)
            return null;
        if (Coagido(o, "nivel") is not double nivel || nivel < 0)
            return null;
        if (Coagido(o, "mult") is not double mult || mult <= 0)
            return null;
        var numero = Id(o, "numero") ?? tier - IdBaseOutland;
        var rotulo = Json.Texto(o["rotulo"]) ?? $"Outland {numero}";
        return new TierOutland((int)tier, (int)numero, rotulo, nivel, mult);
    }

    private static IReadOnlyList<DropBoss> LerDropsBoss(JsonNode? lista)
    {
        var drops = new List<DropBoss>();
        foreach (var d in Json.Lista(lista))
        {
            if (d is not JsonObject o || Id(o, "itemId") is not long itemId)
                continue;
            var nome = Json.Texto(o["nome"]) ?? "";
            double? chance = Json.Tipo(o["chance"]) == JsonValueKind.Null ? null : Chance(o["chance"], o.ContainsKey("chance"));
            var qtd = Coagido(o, "qtd") is double q && q > 0 ? q : 1;
            drops.Add(new DropBoss(itemId, nome, chance, qtd));
        }
        return drops;
    }

    private static BossCatalogo? LerBoss(JsonNode? b)
    {
        if (b is not JsonObject o || Json.Texto(o["key"]) is not { Length: > 0 } key)
            return null;
        var nome = Json.Texto(o["nome"]) ?? Json.Texto(o["name"]) ?? key;
        var nivel = Coagido(o, "level");
        int? posicao = Coagido(o, "posicao") is double p && Json.Inteiro(p) && p >= 0 ? (int)p : null;
        EntradaBoss? entrada = null;
        if (o["entrada"] is JsonObject e && Id(e, "itemId") is long eid && Coagido(e, "qtd") is double eq && eq > 0)
            entrada = new EntradaBoss(eid, eq, Json.Texto(e["nome"]) ?? "");
        var porPremio = new Dictionary<string, IReadOnlyList<DropBoss>>();
        if (o["dropsDetalhePorPremio"] is JsonObject premios)
            foreach (var (k, v) in premios)
                porPremio[k] = LerDropsBoss(v);
        return new BossCatalogo(key, nome, nivel, posicao, entrada, LerDropsBoss(o["dropsDetalhe"]), porPremio);
    }
}
