using System.Globalization;
using PokeIdleDeck.Painel.Analise;
using PokeIdleDeck.Painel.Automacao;
using PokeIdleDeck.Painel.Conta;
using PokeIdleDeck.Painel.Dominio;

namespace PokeIdleDeck.Painel.Apresentacao;

public enum VisaoDrops
{
    Item,
    Hunt,
}

public sealed record OpcaoVista(string Valor, string Texto);

public sealed record LinhaOndeVista(string Nome, string Chance, string ACada, string PorHora, bool Travada, bool Grupo);

public sealed record LinhaDropHuntVista(string Nome, string Chance, string Qtd, string PorHora, bool Esgotado = false);

public sealed record VistaDrops(
    string? Vazio,
    IReadOnlyList<OpcaoVista> Tiers,
    string TierEscolhido,
    string? DicaTier,
    IReadOnlyList<OpcaoVista> Itens,
    string? Item,
    string? BotaoFarm,
    bool FarmHabilitado,
    string? AvisoFarm,
    string? AvisoDesligada,
    IReadOnlyList<LinhaOndeVista> Onde,
    IReadOnlyList<OpcaoVista> Hunts,
    string? Hunt,
    string? ResumoHunt,
    IReadOnlyList<LinhaDropHuntVista> DropsHunt,
    string? NotaLimite = null,
    bool LimiteEsgotado = false)
{
    public const string TextoSemLogin = "O mapa de drops aparece depois do login no jogo.";
    public const string TextoFarmar = "Farmar este item";
    public const string Parar = "Parar de farmar";
    public const string TextoEsperandoLimite = "Esperando o jogo informar o limite de hoje; o por hora ainda não conta com ele.";
    public const string DicaLigar = "Ligue as automações na aba Automação";
    public const string Maximo = "maximo";
    private static readonly CultureInfo Pt = CultureInfo.GetCultureInfo("pt-BR");

    public IEnumerable<string> Textos()
    {
        if (Vazio is not null)
        {
            yield return Vazio;
            yield break;
        }
        foreach (var t in new[] { DicaTier, AvisoFarm, AvisoDesligada, NotaLimite, ResumoHunt })
            if (t is not null)
                yield return t;
        foreach (var o in Onde)
            yield return $"{o.Nome} {o.Chance} {o.ACada} {o.PorHora}";
        foreach (var d in DropsHunt)
            yield return $"{d.Nome} {d.Chance} {d.Qtd} {d.PorHora}";
    }

    private static string RotuloFonte(FonteDrop f) => f switch
    {
        FonteDrop.Especie => "loot",
        FonteDrop.Outland => "Outland",
        _ => "ovo shiny",
    };

    private static string RotuloPremio(string p) => p switch
    {
        "tm" => "dia de TM",
        "mega" => "dia de Mega",
        "tickets" => "dia de tickets",
        _ => p,
    };

    private static string Mult(TierOutland t) => RotuloMult(t.Mult);

    public static string RotuloMult(double mult) => "×" + mult.ToString("0.###", Pt);

    public static PreferenciasAutomacao Farmar(PreferenciasAutomacao p, string item, string nome) =>
        VistaAutomacao.Alternar(p with { Farm = new PreferenciasFarm(true, item, nome) }, "farm", true);

    public static PreferenciasAutomacao PararFarm(PreferenciasAutomacao p) => VistaAutomacao.Alternar(p, "farm", false);

    public static int? TierDe(string valor) =>
        valor == Maximo ? null : int.TryParse(valor, NumberStyles.Integer, CultureInfo.InvariantCulture, out var t) ? t : null;

    public static VistaDrops Montar(ModeloDrops m, PreferenciasAutomacao prefs, TierOutland? maximo, VisaoDrops visao, string? itemEscolhido, string? huntEscolhida, string? huntAtual = null, DestinoFarm? destino = null, bool outlandAberta = false)
    {
        if (m.Linhas.Count == 0)
            return new VistaDrops(TextoSemLogin, [], Maximo, null, [], null, null, false, null, null, [], [], null, null, []);
        var tiers = m.Tiers.Select(t => new OpcaoVista(
            t.Tier.ToString(CultureInfo.InvariantCulture),
            $"{t.Rotulo} · nv {Formatar.Numero(t.Nivel)} · {Mult(t)}{(m.NivelTreinador is double n && t.Nivel > n ? " · travado" : "")}"))
            .Prepend(new OpcaoVista(Maximo, $"Meu maior liberado{(maximo is not null ? $" ({maximo.Rotulo}, {Mult(maximo)})" : "")}"))
            .ToList();
        var escolhido = prefs.OutlandTier is int tier ? tier.ToString(CultureInfo.InvariantCulture) : Maximo;
        var dicaTier = m.Tier is { } te
            ? $"Exclusivos da Outland calculados no {te.Rotulo} ({Mult(te)}). O por hora usa os abates/h do ranking para a sua conta; o tier não muda esses abates/h."
            : null;
        var dicaLoot = m.BonusLootPct > 0 ? $"As pedras já contam o seu bônus de loot de {VistaEconomia.BonusLoot(m.BonusLootPct)}." : null;
        var dica = dicaTier is null ? dicaLoot : dicaLoot is null ? dicaTier : $"{dicaTier} {dicaLoot}";
        var itens = m.Itens.Select(i => new OpcaoVista(i.Chave, i.Nome)).ToList();
        var hunts = m.Linhas.Select(l => new OpcaoVista(l.Slug, $"{l.Nome} · nv {Formatar.Numero(l.Nivel)}")).ToList();
        if (visao == VisaoDrops.Item)
        {
            var item = itens.Any(i => i.Valor == itemEscolhido) ? itemEscolhido : itens.FirstOrDefault()?.Valor;
            var nomeItem = itens.FirstOrDefault(i => i.Valor == item)?.Texto ?? item ?? "";
            var farm = prefs.Farm;
            var farmandoEste = farm.Ligado && farm.Item == item;
            var nomeDestino = destino is null ? null : m.Linhas.FirstOrDefault(l => l.Slug == destino.Slug)?.Nome ?? destino.Slug;
            var aviso = farm.Ligado && farm.Item is not null
                ? $"Farmando {farm.Nome ?? farm.Item}{(nomeDestino is not null ? $" · destino: {nomeDestino}" : "")}. A rotação de hunts fica pausada e o destino é reavaliado a cada {Formatar.Numero(prefs.Rotacao.ReavaliarMin)} min."
                : null;
            return new VistaDrops(
                null, tiers, escolhido, dica, itens, item,
                farmandoEste ? Parar : TextoFarmar,
                farmandoEste || prefs.Ligada,
                aviso,
                prefs.Ligada ? null : "Para farmar um item, ligue as automações na aba Automação.",
                item is null ? [] : LinhasOnde(MapaDrops.MapaPorItem(item, m.Linhas, m.Bosses), outlandAberta),
                hunts, null, null, [], NotaDoLimite(m, item), LimiteDoItem(m, item) is { Esgotado: true });
        }
        var slug = hunts.Any(h => h.Valor == huntEscolhida) ? huntEscolhida
            : hunts.Any(h => h.Valor == huntAtual) ? huntAtual
            : hunts.FirstOrDefault()?.Valor;
        var hunt = m.Linhas.FirstOrDefault(l => l.Slug == slug);
        var resumo = hunt is null ? null
            : (hunt.AbatesH is double a ? $"{Formatar.Curto(a)} abates/h para a sua conta" : "Sem abates/h estimados para esta hunt")
              + (hunt.Liberada ? "" : " · travada para o seu nível")
              + (hunt.Drops.Any(d => d.Limite is { ParcelaDoDia: < 1 }) ? $". O por hora já conta o limite diário do servidor, que zera em {Formatar.Duracao(m.ZeraEmMs)}." : "")
              + (hunt.Drops.Where(d => d.Limite is { Esgotado: true }).Select(d => d.Nome).ToList() is { Count: > 0 } acabaram ? $" Acabou por hoje: {string.Join(", ", acabaram)}." : "");
        var drops = (hunt?.Drops ?? []).Select(d => new LinhaDropHuntVista(
            $"{d.Nome} · {RotuloFonte(d.Fonte)}{(d.Limite is { Esgotado: true } ? " · acabou por hoje" : "")}",
            Formatar.Chance(d.Chance),
            Formatar.Quantidade(d.QtdPorAbate),
            d.PorHora is double ph ? Formatar.Quantidade(ph) : Formatar.Vazio,
            d.Limite is { Esgotado: true })).ToList();
        return new VistaDrops(null, tiers, escolhido, dica, itens, null, null, false, null, null, [], hunts, slug, resumo, drops);
    }

    private static LimiteDrop? LimiteDoItem(ModeloDrops m, string? item) =>
        m.Linhas.SelectMany(l => l.Drops).FirstOrDefault(d => d.Chave == item && d.Limite is not null)?.Limite;

    private static string? NotaDoLimite(ModeloDrops m, string? item)
    {
        if (m.Limites is null)
            return m.Linhas.SelectMany(l => l.Drops).Any(d => d.Chave == item && d.ItemId is long id && LimitesDoDia.TemLimite(id)) ? TextoEsperandoLimite : null;
        if (LimiteDoItem(m, item) is not { } l)
            return null;
        var zera = Formatar.Duracao(m.ZeraEmMs);
        if (l.Esgotado)
            return $"O limite do servidor acabou por hoje ({Formatar.Numero(l.Teto)}): só volta a cair em {zera}. O por hora é a média do dia, já com essa pausa.";
        var caiu = $"Limite do servidor: caíram {Formatar.Numero(l.Hoje)} de {Formatar.Numero(l.Teto)} hoje.";
        return l.ParcelaDoDia < 1
            ? $"{caiu} Nesse ritmo acaba antes de zerar, em {zera}. O por hora já desconta isso: conta só {Math.Max(1, Math.Round(l.ParcelaDoDia * 100))}% do dia."
            : $"{caiu} Nesse ritmo não acaba antes de zerar, em {zera}.";
    }

    private static LinhaOndeVista Linha(OndeCai o) => o switch
    {
        OndeCaiBoss b => new LinhaOndeVista(
            $"{b.Nome} · boss{(b.Premio is not null ? $" · {RotuloPremio(b.Premio)}" : "")}{(b.Entrada is { } e ? $" · entrada: {Formatar.Numero(e.Qtd)}× {e.Nome}" : "")}",
            b.Chance is double c ? Formatar.Chance(c) : "sempre",
            b.Chance is double c2 && c2 != 0 ? $"{Formatar.Curto(1 / c2)} entradas" : "1 entrada",
            $"{Formatar.Numero(b.Qtd)} por drop",
            false,
            false),
        OndeCaiHunt h => new LinhaOndeVista(
            $"{h.Nome} nv {Formatar.Numero(h.Nivel)} · {RotuloFonte(h.Fonte)}{(h.Liberada ? "" : " · travada")}",
            Formatar.Chance(h.Chance),
            h.AbatesAteUm is double a ? $"{Formatar.Curto(a)} abates" : Formatar.Vazio,
            h.PorHora is double p ? $"{Formatar.Quantidade(p)}/h" : Formatar.Vazio,
            !h.Liberada,
            false),
        _ => throw new ArgumentOutOfRangeException(nameof(o)),
    };

    public static IReadOnlyList<LinhaOndeVista> LinhasOnde(IReadOnlyList<OndeCai> onde, bool outlandAberta = false)
    {
        var hunts = onde.OfType<OndeCaiHunt>().ToList();
        var outland = MapaDrops.OrdenarOnde(hunts.Where(h => h.Outland));
        var normais = MapaDrops.OrdenarOnde(hunts.Where(h => !h.Outland));
        var linhas = normais.Select(Linha).ToList();
        if (outland.Count > 1)
        {
            var melhor = outland[0];
            linhas.Add(new LinhaOndeVista(
                $"{(outlandAberta ? "▾" : "▸")} Outland ({Formatar.Numero(outland.Count)} hunts) · melhor: {melhor.Nome}{(melhor.PorHora is double p ? $" com {Formatar.Quantidade(p)}/h" : "")} · {Formatar.Chance(melhor.Chance)} por abate",
                "", "", "", false, true));
        }
        if (outland.Count <= 1 || outlandAberta)
            linhas.AddRange(outland.Select(Linha));
        linhas.AddRange(onde.OfType<OndeCaiBoss>().Select(Linha));
        return linhas;
    }
}
