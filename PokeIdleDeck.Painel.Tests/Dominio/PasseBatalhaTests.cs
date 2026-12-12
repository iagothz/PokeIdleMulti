using System.Text.Json.Nodes;
using PokeIdleDeck.Painel.Dominio;

namespace PokeIdleDeck.Painel.Tests.Dominio;

public class PasseBatalhaTests
{
    private static long Ms(string iso) => DateTimeOffset.Parse(iso, System.Globalization.CultureInfo.InvariantCulture).ToUnixTimeMilliseconds();

    private static readonly long Meio = Ms("2026-12-11T12:00:00-03:00");
    private static readonly long Hoje = PasseBatalha.Dia(Meio);

    private static EstadoPasse Estado(string? json, long agora) => PasseBatalha.Calcular(json is null ? null : JsonNode.Parse(json), agora);

    [Fact]
    public void O_dia_vira_a_meia_noite_de_brasilia()
    {
        Assert.Equal(Hoje, PasseBatalha.Dia(Ms("2026-12-11T23:59:59-03:00")));
        Assert.Equal(Hoje + 1, PasseBatalha.Dia(Ms("2026-12-12T00:00:00-03:00")));
    }

    [Fact]
    public void Sem_passe_comeca_no_dia_1_pendente()
    {
        var e = Estado(null, Meio);
        Assert.Equal((1, false, false, true), (e.Degrau, e.JaPegouHoje, e.Quebrou, e.Pendente));
    }

    [Fact]
    public void Coletado_hoje_nao_fica_pendente()
    {
        var e = Estado($$"""{"ultimo":{{Hoje}},"degrau":7}""", Meio);
        Assert.Equal((7, true, false), (e.Degrau, e.JaPegouHoje, e.Pendente));
    }

    [Fact]
    public void Coletado_ontem_avanca_e_depois_do_30_volta_ao_1()
    {
        Assert.Equal(8, Estado($$"""{"ultimo":{{Hoje - 1}},"degrau":7}""", Meio).Degrau);
        Assert.Equal(1, Estado($$"""{"ultimo":{{Hoje - 1}},"degrau":30}""", Meio).Degrau);
    }

    [Fact]
    public void Dia_perdido_volta_ao_1()
    {
        var e = Estado($$"""{"ultimo":{{Hoje - 2}},"degrau":7}""", Meio);
        Assert.Equal((1, true, true), (e.Degrau, e.Quebrou, e.Pendente));
    }

    [Fact]
    public void Vip_ativo_com_o_gratis_pego_e_o_vip_nao_fica_pendente()
    {
        var pendente = Estado($$"""{"ultimo":{{Hoje}},"degrau":7,"ultimoVip":{{Hoje - 1}},"vipAte":{{Meio + 1}}}""", Meio);
        Assert.True(pendente.VipPendente);
        Assert.True(pendente.Pendente);
        Assert.False(Estado($$"""{"ultimo":{{Hoje}},"degrau":7,"ultimoVip":{{Hoje}},"vipAte":{{Meio + 1}}}""", Meio).Pendente);
        Assert.False(Estado($$"""{"ultimo":{{Hoje}},"degrau":7,"vipAte":{{Meio - 1}}}""", Meio).Pendente);
    }
}
