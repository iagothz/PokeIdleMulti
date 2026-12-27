using PokeIdleDeck.Painel.Protocolo;
using PokeIdleDeck.Painel.Registro;

namespace PokeIdleDeck.Painel.Automacao;

public sealed record DestinoFarm(string Slug, int? Tier);

public sealed record OpcoesFarmItem(
    Func<string?> Item,
    Func<string, DestinoFarm?> Destino,
    Func<long> IntervaloMs,
    Action<string> Viajar,
    Func<bool> Ocupada);

public sealed class FarmItem
{
    public const long EsperaReenvioTierMs = 5_000;

    private readonly IContextoAutomacao _ctx;
    private readonly OpcoesFarmItem _o;
    private string? _itemVisto;
    private long? _avaliadoEm;
    private long? _tierEnviadoEm;
    private bool _avisado;

    public FarmItem(IContextoAutomacao ctx, OpcoesFarmItem o)
    {
        _ctx = ctx;
        _o = o;
    }

    public DestinoFarm? Destino { get; private set; }

    public void Reiniciar()
    {
        _itemVisto = null;
        _avaliadoEm = null;
        Destino = null;
        _tierEnviadoEm = null;
        _avisado = false;
    }

    public void Tique()
    {
        var j = _ctx.Jogador();
        var item = _o.Item();
        if (j is null || item is null)
        {
            Reiniciar();
            return;
        }
        var agora = _ctx.Agora();
        if (item != _itemVisto)
        {
            Reiniciar();
            _itemVisto = item;
        }
        if (_o.Ocupada())
            return;
        var intervalo = _o.IntervaloMs();
        var vencido = _avaliadoEm is not long a || (intervalo > 0 && agora - a >= intervalo);
        if (vencido)
            Avaliar(item, j.HuntSlug, agora);
        AjustarTier(j.OutlandTier, agora);
    }

    private void Avaliar(string item, string? huntAtual, long agora)
    {
        _avaliadoEm = agora;
        Destino = _o.Destino(item);
        if (Destino is null)
        {
            if (!_avisado)
                _ctx.Log.Warn("Nenhuma hunt liberada dropa o item", Ctx.De(("item", item)));
            _avisado = true;
            return;
        }
        _avisado = false;
        if (Destino.Slug == huntAtual)
            return;
        _ctx.Log.Info("Farm: indo para a melhor hunt do item",
            Ctx.De(("item", item), ("origem", huntAtual), ("destino", Destino.Slug), ("tier", Destino.Tier)));
        _o.Viajar(Destino.Slug);
    }

    private void AjustarTier(int? tierAtual, long agora)
    {
        if (Destino?.Tier is not int tier || tierAtual == tier)
            return;
        if (_tierEnviadoEm is long t && agora - t < EsperaReenvioTierMs)
            return;
        if (_ctx.Enviar(Comando.OutlandTier(tier), "farm"))
            _tierEnviadoEm = agora;
    }
}
