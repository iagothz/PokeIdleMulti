using System.Text.Json.Nodes;

namespace PokeIdleDeck.Painel.Dominio;

public sealed record EstadoPasse(long Dia, int Degrau, bool JaPegouHoje, bool Quebrou, bool VipPendente)
{
    public bool Pendente => !JaPegouHoje || VipPendente;
}

public static class PasseBatalha
{
    public const int Dias = 30;
    public const int NivelMinimo = 10;
    private const long DiaMs = 86_400_000;
    private const long FusoMs = 3 * 3_600_000;

    public static long Dia(long agoraMs) => (long)Math.Floor((agoraMs - FusoMs) / (double)DiaMs);

    public static EstadoPasse Calcular(JsonNode? bruto, long agoraMs)
    {
        var o = bruto as JsonObject;
        var hoje = Dia(agoraMs);
        var ultimo = Esquemas.Opcional(o, "ultimo", Json.Inteiro);
        var degrau = Esquemas.Opcional(o, "degrau", d => Json.Inteiro(d) && d >= 1 && d <= Dias) is double g ? (int)g : 0;
        if (ultimo is null || degrau < 1)
            return new EstadoPasse(hoje, 1, false, false, false);
        if (ultimo == hoje)
        {
            var vipAte = Esquemas.Opcional(o, "vipAte") ?? 0;
            var vipPendente = vipAte > agoraMs && Esquemas.Opcional(o, "ultimoVip", Json.Inteiro) != hoje;
            return new EstadoPasse(hoje, degrau, true, false, vipPendente);
        }
        return ultimo == hoje - 1
            ? new EstadoPasse(hoje, degrau >= Dias ? 1 : degrau + 1, false, false, false)
            : new EstadoPasse(hoje, 1, false, true, false);
    }
}
