using System.Globalization;
using PokeIdleDeck.Painel.Dominio;
using PokeIdleDeck.Painel.Registro;

namespace PokeIdleDeck.Painel.Automacao;

public sealed class Cura
{
    public const long IntervaloMs = 60_000;
    public const long SemPocaoMs = 60_000;
    public const string CategoriaPocao = "heal";
    public const string CategoriaRevive = "revive";
    public const string AvisoSemPocao = "Voltei para Recomendar: sem poção e sem conseguir comprar.";

    private readonly IContextoAutomacao _ctx;
    private readonly Func<PreferenciasAutomacao> _preferencias;
    private readonly Func<long, InfoItem?> _item;
    private readonly Action<string> _recuar;
    private long? _ultimoEnvio;
    private long? _semPocaoDesde;
    private readonly Func<bool> _liberada;

    public Cura(IContextoAutomacao ctx, Func<PreferenciasAutomacao> preferencias, Func<long, InfoItem?> item, Action<string> recuar, Func<bool>? liberada = null)
    {
        _liberada = liberada ?? (() => true);
        _ctx = ctx;
        _preferencias = preferencias;
        _item = item;
        _recuar = recuar;
    }

    public static IReadOnlyList<long> Ids(Jogador j, string categoria, Func<long, InfoItem?> item) => j.Itens
        .Where(e => e.Value > 0 && long.TryParse(e.Key, NumberStyles.None, CultureInfo.InvariantCulture, out _))
        .Select(e => (Id: long.Parse(e.Key, CultureInfo.InvariantCulture), Info: item(long.Parse(e.Key, CultureInfo.InvariantCulture))))
        .Where(e => e.Info?.Categoria == categoria)
        .OrderBy(e => e.Info!.Preco is null ? 1 : 0)
        .ThenBy(e => e.Info!.Preco ?? 0)
        .ThenBy(e => e.Id)
        .Select(e => e.Id)
        .ToList();

    public static AutomacaoJogo Desejada(AutomacaoJogo atual, Jogador j, PreferenciasCura c, Func<long, InfoItem?> item) => atual with
    {
        AutoPotion = true,
        PotionIds = MesmaOrdem(atual.PotionIds, Ids(j, CategoriaPocao, item)),
        HpLimiar = c.HpLimiarPct / 100.0,
        AutoVoltarHunt = true,
        AutoRevive = c.Revive || atual.AutoRevive,
        ReviveIds = c.Revive ? MesmaOrdem(atual.ReviveIds, Ids(j, CategoriaRevive, item)) : atual.ReviveIds,
    };

    private static IReadOnlyList<long> MesmaOrdem(IReadOnlyList<long> atual, IReadOnlyList<long> desejada) =>
        atual.Count == desejada.Count && atual.ToHashSet().SetEquals(desejada) ? atual : desejada;

    public void Tique()
    {
        var p = _preferencias();
        if (p.Modo != ModoAutomacao.Automatico || !p.Cura.Ligada || !_liberada() || _ctx.Jogador() is not { } j)
        {
            _semPocaoDesde = null;
            return;
        }
        if (VerificarPocao(j, p))
            return;
        var desejada = Desejada(j.Automacao, j, p.Cura, _item);
        var agora = _ctx.Agora();
        if (Igual(j.Automacao, desejada) || (_ultimoEnvio is long u && agora - u < IntervaloMs))
            return;
        if (_ctx.Enviar(AutoBallDex.PacoteAutoSet(desejada), OrigensAutomacao.Cura))
        {
            _ultimoEnvio = agora;
            _ctx.Log.Info("Cura configurada no jogo", Ctx.De(("hpLimiar", desejada.HpLimiar), ("pocoes", desejada.PotionIds.Count), ("revive", desejada.AutoRevive)));
        }
    }

    private bool VerificarPocao(Jogador j, PreferenciasAutomacao p)
    {
        if (Ids(j, CategoriaPocao, _item).Count > 0)
        {
            _semPocaoDesde = null;
            return false;
        }
        if (j.Itens.Any(e => e.Value > 0) && !j.Itens.Any(e => e.Value > 0 && long.TryParse(e.Key, NumberStyles.None, CultureInfo.InvariantCulture, out var id) && _item(id)?.Categoria is not null))
        {
            _semPocaoDesde = null;
            return true;
        }
        var agora = _ctx.Agora();
        _semPocaoDesde ??= agora;
        var repoePocao = p.Reposicao.Ligada && p.Reposicao.Regras.Any(r => r.Kind == KindCompra.Item && _item(r.Id)?.Categoria == CategoriaPocao);
        if (repoePocao && agora - _semPocaoDesde.Value < SemPocaoMs)
            return false;
        _semPocaoDesde = null;
        _ctx.Log.Warn("Sem poção e sem conseguir comprar", Ctx.De(("reposicao", repoePocao)));
        _recuar(AvisoSemPocao);
        return true;
    }

    private static bool Igual(AutomacaoJogo a, AutomacaoJogo b) =>
        a.AutoPotion == b.AutoPotion
        && a.PotionIds.SequenceEqual(b.PotionIds)
        && Math.Abs((a.HpLimiar ?? -1) - (b.HpLimiar ?? -1)) < 0.001
        && a.AutoVoltarHunt == b.AutoVoltarHunt
        && a.AutoRevive == b.AutoRevive
        && a.ReviveIds.SequenceEqual(b.ReviveIds);
}
