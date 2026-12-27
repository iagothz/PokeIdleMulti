using PokeIdleDeck.Painel.Dominio.Sessao;

namespace PokeIdleDeck.Painel.Analise;

public sealed record MudancaSazonal(string De, string Para, long Desde);

public enum EfeitoSazonal
{
    Ganhou,
    Perdeu,
}

public static class DiaSazonal
{
    public const long DiaMs = 86_400_000;

    private static string? TipoDoDiaAnterior(IReadOnlyList<Sessao> sessoes, long inicioDia)
    {
        Sessao? ultima = null;
        foreach (var s in sessoes)
        {
            if (string.IsNullOrEmpty(s.Sazonal?.Tipo) || s.Inicio >= inicioDia || s.Inicio < inicioDia - DiaMs)
                continue;
            if (ultima is null || s.Inicio > ultima.Inicio)
                ultima = s;
        }
        return ultima?.Sazonal?.Tipo;
    }

    public static MudancaSazonal? Mudanca(IReadOnlyList<Sessao> sessoes, string? tipoAtual, long? fimDia)
    {
        if (string.IsNullOrEmpty(tipoAtual) || fimDia is not long fim)
            return null;
        var desde = fim - DiaMs;
        var anterior = TipoDoDiaAnterior(sessoes, desde);
        return !string.IsNullOrEmpty(anterior) && anterior != tipoAtual ? new MudancaSazonal(anterior, tipoAtual, desde) : null;
    }

    public static EfeitoSazonal? EfeitoNoAtivo(IReadOnlyList<string> tipos, MudancaSazonal mudanca)
    {
        var antes = tipos.Contains(mudanca.De);
        var agora = tipos.Contains(mudanca.Para);
        if (antes == agora)
            return null;
        return agora ? EfeitoSazonal.Ganhou : EfeitoSazonal.Perdeu;
    }
}
