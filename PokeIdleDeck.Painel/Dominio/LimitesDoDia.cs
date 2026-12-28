using System.Text.Json.Nodes;

namespace PokeIdleDeck.Painel.Dominio;

public sealed record LimiteDrop(long ItemId, long Hoje, long Teto, double ParcelaDoDia = 1)
{
    public bool Esgotado => Hoje >= Teto;
}

public sealed record LimitesDoDia(IReadOnlyList<LimiteDrop> Itens, long ZeraEm)
{
    public const string TipoMensagem = "tetosDoDia";
    private static readonly HashSet<long> ItensLimitados =
        [Drops.FragmentoOvoShinyId, Drops.FragmentoChaveId, Drops.FragmentoBicicletaId, Drops.FragmentoShinyStoneId, Drops.BossTokenId];
    private const long HoraMs = 3_600_000;
    private const long DiaMs = 24 * HoraMs;
    private const long MinutoMs = 60_000;
    private const long ToleranciaMesmoDiaMs = 10 * MinutoMs;

    public static bool TemLimite(long itemId) => ItensLimitados.Contains(itemId);

    public LimiteDrop? Do(long itemId) => Itens.FirstOrDefault(i => i.ItemId == itemId);

    public static LimitesDoDia? Ler(JsonNode? mensagem, long agora, LimitesDoDia? anterior)
    {
        if (Inteiro(mensagem, "faltaMs") is not (> 0 and <= DiaMs and var falta))
            return null;
        var zeraEm = agora + falta;
        var mesmoDia = anterior is not null && Math.Abs(anterior.ZeraEm - zeraEm) <= ToleranciaMesmoDiaMs ? anterior : null;
        var itens = Json.Lista(Json.Campo(mensagem, "tetos"))
            .Select(t => LerItem(t, DiaMs - falta, mesmoDia))
            .OfType<LimiteDrop>()
            .ToList();
        return itens.Count > 0 ? new LimitesDoDia(itens, zeraEm) : null;
    }

    private static LimiteDrop? LerItem(JsonNode? no, long passouMs, LimitesDoDia? mesmoDia)
    {
        if (Inteiro(no, "itemId") is not (> 0 and var id) || Inteiro(no, "hoje") is not (>= 0 and var hoje) || Inteiro(no, "teto") is not (> 0 and var teto))
            return null;
        if (hoje < teto)
            return new LimiteDrop(id, hoje, teto, hoje == 0 || passouMs < HoraMs ? 1 : Math.Min(1, (double)teto / hoje * passouMs / DiaMs));
        var parcela = (double)Math.Max(passouMs, MinutoMs) / DiaMs;
        return new LimiteDrop(id, hoje, teto, mesmoDia?.Do(id) is { Esgotado: true } visto ? Math.Min(parcela, visto.ParcelaDoDia) : parcela);
    }

    private static long? Inteiro(JsonNode? no, string chave) =>
        Json.NumeroFinito(Json.Campo(no, chave)) is double d && Json.Inteiro(d) && Math.Abs(d) <= 1e15 ? (long)d : null;
}
