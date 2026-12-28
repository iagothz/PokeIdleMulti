using System.Globalization;
using PokeIdleDeck.Painel.Analise;
using PokeIdleDeck.Painel.Dominio;
using EconomiaAnalise = PokeIdleDeck.Painel.Analise.Economia;

namespace PokeIdleDeck.Painel.Conta;

public sealed record SessaoEconomia(int Capturas, int Fugas, int BolasUsadas, long MsAtivo);

public sealed record EntradaEconomia(
    Hunt Hunt,
    IReadOnlyList<Hunt> TodasHunts,
    CatalogoEspecies Especies,
    IReadOnlyList<Bola> Bolas,
    IReadOnlyDictionary<string, long> InventarioBolas,
    ParametrosCaptura Captura,
    double? ChanceShiny,
    double AbatesH,
    RitmoProgresso FonteRitmo,
    SessaoEconomia? Sessao,
    long FragmentosOvo,
    LimitesDoDia? Limites = null,
    long Agora = 0,
    double BonusLootPct = 0);

public sealed record ChanceDaBola(long BolaId, string Nome, double Preco, ChanceCalibrada Chance);

public sealed record ShinyEconomia(double ArremessosPorShiny, double? MsAteShiny);

public sealed record PedraPorHora(string Nome, double PorHora);

public sealed record OvoShiny(double ChancePorAbate, long Fragmentos, long Faltam, double? MsAte, LimiteDrop? Limite = null);

public sealed record EconomiaHunt(
    string HuntNome,
    double AbatesH,
    RitmoProgresso FonteRitmo,
    IReadOnlyList<CapturaDaEspecie> Capturas,
    IReadOnlySet<long> BolasNoInventario,
    double? TaxaRealCaptura,
    ShinyEconomia? Shiny,
    IReadOnlyList<PedraPorHora> PedrasH,
    AnaliseAutocatch? Autocatch,
    IReadOnlyList<ChanceDaBola> ChancesNaHunt,
    FatorCaptura? FatorCaptura,
    OvoShiny? OvoShiny,
    IReadOnlyList<LimiteDrop>? Limites = null,
    long ZeraEmMs = 0,
    double BonusLootPct = 0);

public static class ServicoEconomia
{
    private const double MsHora = 3_600_000;

    private static IReadOnlySet<long> BolasComEstoque(IReadOnlyDictionary<string, long> inventario) =>
        inventario
            .Where(kv => kv.Value > 0)
            .Select(kv => long.TryParse(kv.Key, NumberStyles.Integer, CultureInfo.InvariantCulture, out var id) ? id : (long?)null)
            .OfType<long>()
            .ToHashSet();

    private static ShinyEconomia? Shiny(double? chanceShiny, double bolasPorHora)
    {
        if (chanceShiny is not double chance || !(chance > 0))
            return null;
        var arremessos = 1 / chance;
        return new ShinyEconomia(arremessos, bolasPorHora > 0 ? arremessos / bolasPorHora * MsHora : null);
    }

    private static OvoShiny? Ovo(Hunt hunt, double abatesH, long fragmentos, LimiteDrop? limite, long zeraEmMs)
    {
        var chance = EconomiaAnalise.ChanceFragmentoOvoShiny(hunt);
        if (!(chance > 0))
            return null;
        var faltam = EconomiaAnalise.FragmentosPorOvo - fragmentos % EconomiaAnalise.FragmentosPorOvo;
        var ovosPorHora = abatesH * chance;
        return new OvoShiny(chance, fragmentos, faltam, ovosPorHora > 0 ? ComLimite(faltam / ovosPorHora * MsHora, limite, zeraEmMs) : null, limite);
    }

    private static double ComLimite(double ms, LimiteDrop? limite, long zeraEmMs)
    {
        if (limite is null)
            return ms;
        var naParcela = ms / limite.ParcelaDoDia;
        return limite.Esgotado ? Math.Max(naParcela, zeraEmMs + ms) : naParcela;
    }

    public static EconomiaHunt MontarEconomia(EntradaEconomia e)
    {
        var tentativas = e.Sessao is { } s ? s.Capturas + s.Fugas : 0;
        var bolasPorHora = e.Sessao is { MsAtivo: > 0 } ativa ? ativa.BolasUsadas / (ativa.MsAtivo / MsHora) : 0;
        var zeraEmMs = e.Limites is { } l ? Math.Max(0, l.ZeraEm - e.Agora) : 0;
        return new EconomiaHunt(
            string.IsNullOrEmpty(e.Hunt.Nome) ? e.Hunt.Slug : e.Hunt.Nome,
            e.AbatesH,
            e.FonteRitmo,
            EconomiaAnalise.AnalisarCaptura(e.Hunt, e.Especies, e.Bolas, e.Captura, e.TodasHunts),
            BolasComEstoque(e.InventarioBolas),
            tentativas > 0 && e.Sessao is { } comTentativas ? (double)comTentativas.Capturas / tentativas : null,
            Shiny(e.ChanceShiny, bolasPorHora),
            EconomiaAnalise.PedrasPorAbate(e.Hunt, e.Especies, e.BonusLootPct)
                .Select(kv => new PedraPorHora(kv.Key, kv.Value * e.AbatesH))
                .OrderByDescending(p => p.PorHora)
                .ToList(),
            null,
            [],
            null,
            Ovo(e.Hunt, e.AbatesH, e.FragmentosOvo, e.Limites?.Do(Drops.FragmentoOvoShinyId), zeraEmMs),
            e.Limites?.Itens,
            zeraEmMs,
            e.BonusLootPct);
    }

    public static double? ChanceMediaDaBola(IReadOnlyList<CapturaDaEspecie> capturas, long? bolaId)
    {
        double total = 0;
        double peso = 0;
        foreach (var c in capturas)
        {
            var alvo = bolaId ?? c.MelhorBolaId;
            if (c.PorBola.FirstOrDefault(x => x.BolaId == alvo) is not { } b)
                continue;
            total += c.Peso * b.Chance;
            peso += c.Peso;
        }

        return peso > 0 ? total / peso : null;
    }
}
