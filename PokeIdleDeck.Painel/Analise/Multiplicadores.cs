using PokeIdleDeck.Painel.Apresentacao;
using PokeIdleDeck.Painel.Dominio;

namespace PokeIdleDeck.Painel.Analise;

public sealed record EntradaMultiplicadores(
    long Agora,
    IReadOnlyList<TipoBoost> TiposBoost,
    LojaBonus? Loja = null,
    double? GuildBonusPct = null,
    double? GuildBoostAte = null,
    double? FarmEventoPct = null,
    EventoXp? Evento = null,
    BonusXp? BonusXp = null,
    double? AtrasadosAlvo = null,
    double? NivelTreinador = null)
{
    public static EntradaMultiplicadores De(BonusJogador b, long agora) =>
        new(agora, b.TiposBoost, b.Loja, b.GuildBonusPct, b.GuildBoostAte, b.FarmEventoPct, b.Evento, b.BonusXp, b.AtrasadosAlvo, b.NivelTreinador);
}

public sealed record BonusAtivo(string Rotulo, double? Mult, double? Pct, double? Ate);

public sealed record AtrasadosNaFaixa(double Alvo, double Mult);

public sealed record FaixaBonus(double Horas, double XpTreinador, double XpPokemon, AtrasadosNaFaixa? Atrasados = null)
{
    public static readonly FaixaBonus Neutra = new(double.PositiveInfinity, 1, 1);

    public double De(QuemGanhaXp quem) => quem == QuemGanhaXp.XpTreinador ? XpTreinador : XpPokemon;
}

public sealed record Multiplicadores(double XpTreinador, double XpPokemon, double BonusLootPct, IReadOnlyList<BonusAtivo> Ativos, AtrasadosNaFaixa? Atrasados = null)
{
    public const double VipMultXp = 1.5;
    public const double BoostGuildMult = 1.1;
    private const double MsHora = 3_600_000;

    public static readonly Multiplicadores Neutros = new(1, 1, 0, []);

    private static readonly Dictionary<string, string> RotulosBoost = new()
    {
        ["xp"] = "boost XP treinador",
        ["pokexp"] = "boost XP pokémon",
        ["loot"] = "boost loot",
    };

    private static readonly Dictionary<string, string> RotulosBonusXp = new()
    {
        ["vip"] = "VIP",
        ["boostXp"] = "XP Boost",
        ["boostPokexp"] = "XP Boost Pokemon",
        ["guildBoost"] = "Boost da Guild",
        ["twitch"] = "Bônus Twitch",
        ["kick"] = "Bônus na Kick",
        ["atrasados"] = "Boost dos Atrasados",
        ["sacrificio"] = "Boost do Sacrifício",
        ["sacrificioShiny"] = "Boost do Sacrifício Shiny",
        ["guild"] = "Guild no ranking",
        ["evento"] = "Evento",
        ["raid"] = "Raid Gigantamax",
        ["outros"] = "Outro bônus",
    };

    private sealed record ParteXp(double XpTreinador, double XpPokemon, List<BonusAtivo> Ativos, AtrasadosNaFaixa? Atrasados);

    public static string TextoBonus(BonusAtivo b) =>
        b.Mult is double m ? $"{b.Rotulo} ×{Formatar.Fracao(m)}" : $"{b.Rotulo} +{Formatar.Fracao(b.Pct ?? 0)}%";

    private static double FatorValido(double v) => double.IsFinite(v) && v > 0 ? v : 1;

    private static bool Positivo(double? v) => v is double d && d > 0;

    private static IEnumerable<BonusAtivo> AtivosDaParte(ParteBonusXp p)
    {
        var rotulo = RotulosBonusXp.GetValueOrDefault(p.Id, p.Id);
        double? ate = Positivo(p.Ate) ? p.Ate : null;
        var tr = FatorValido(p.Tr);
        var pk = FatorValido(p.Pk);
        if (tr == pk)
            return tr == 1 ? [] : [new BonusAtivo(rotulo, tr, null, ate)];
        if (tr == 1 || pk == 1)
            return [new BonusAtivo(rotulo, tr == 1 ? pk : tr, null, ate)];
        return [new BonusAtivo($"{rotulo} treinador", tr, null, ate), new BonusAtivo($"{rotulo} pokémon", pk, null, ate)];
    }

    private static ParteXp XpDoServidor(BonusXp b, EntradaMultiplicadores e)
    {
        static double Produto(IEnumerable<ParteBonusXp> lista, bool treinador) => lista.Aggregate(1.0, (m, x) => m * FatorValido(treinador ? x.Tr : x.Pk));
        double Resto(bool treinador)
        {
            var r = FatorValido(treinador ? b.Tr : b.Pk) / Produto(b.Partes, treinador);
            return Math.Abs(r - 1) < 1e-4 ? 1 : r;
        }

        var partes = b.Partes.Where(p => !Positivo(p.Ate) || p.Ate > e.Agora).ToList();
        var outros = new ParteBonusXp("outros", Resto(true), Resto(false), null);
        if (outros.Tr != 1 || outros.Pk != 1)
            partes.Add(outros);
        var parteAtrasados = partes.FirstOrDefault(p => p.Id == "atrasados");
        var multAtr = parteAtrasados is null ? 1 : FatorValido(parteAtrasados.Tr);
        return new ParteXp(
            Produto(partes, true),
            Produto(partes, false),
            partes.SelectMany(AtivosDaParte).ToList(),
            multAtr > 1 && Positivo(e.AtrasadosAlvo) ? new AtrasadosNaFaixa(e.AtrasadosAlvo!.Value, multAtr) : null);
    }

    private static ParteXp XpLocal(EntradaMultiplicadores e, Func<string, double> boost)
    {
        var ativos = new List<BonusAtivo>();
        bool Vigente(double? ate) => Js.OuZero(ate) > e.Agora;
        var vip = Vigente(e.Loja?.VipAte) ? VipMultXp : 1;
        if (vip != 1)
            ativos.Add(new BonusAtivo("VIP", vip, null, e.Loja?.VipAte));
        foreach (var chave in new[] { "xp", "pokexp" })
        {
            var mult = boost(chave);
            if (mult != 1)
                ativos.Add(new BonusAtivo(RotulosBoost[chave], mult, null, e.Loja?.Boosts.GetValueOrDefault(chave)));
        }

        var guildPct = Math.Max(0, Js.OuZero(e.GuildBonusPct));
        if (guildPct > 0)
            ativos.Add(new BonusAtivo("guild", null, guildPct, null));
        var boostGuild = Vigente(e.GuildBoostAte) ? BoostGuildMult : 1;
        if (boostGuild != 1)
            ativos.Add(new BonusAtivo("boost da guild", boostGuild, null, e.GuildBoostAte));
        var eventoVigente = Vigente(e.Evento?.Ate);
        double PctEvento(double? v) => eventoVigente ? Math.Max(0, Js.OuZero(v)) : 0;
        var evTreinador = PctEvento(e.Evento?.XpTreinadorPct);
        var evPokemon = PctEvento(e.Evento?.XpPokemonPct);
        var ateEvento = e.Evento?.Ate;
        if (evTreinador > 0 && evTreinador == evPokemon)
        {
            ativos.Add(new BonusAtivo("evento de XP", null, evTreinador, ateEvento));
        }
        else
        {
            if (evTreinador > 0)
                ativos.Add(new BonusAtivo("evento de XP treinador", null, evTreinador, ateEvento));
            if (evPokemon > 0)
                ativos.Add(new BonusAtivo("evento de XP pokémon", null, evPokemon, ateEvento));
        }

        var multAtr = e.NivelTreinador is double nivel ? Analise.Atrasados.MultAtrasados(e.AtrasadosAlvo, nivel) : 1;
        if (multAtr != 1)
            ativos.Add(new BonusAtivo(RotulosBonusXp["atrasados"], multAtr, null, null));
        var comum = vip * (1 + guildPct / 100) * boostGuild * multAtr;
        return new ParteXp(
            boost("xp") * comum * (1 + evTreinador / 100),
            boost("pokexp") * comum * (1 + evPokemon / 100),
            ativos,
            multAtr > 1 ? new AtrasadosNaFaixa(Js.OuZero(e.AtrasadosAlvo), multAtr) : null);
    }

    public static Multiplicadores Calcular(EntradaMultiplicadores e)
    {
        bool Vigente(double? ate) => Js.OuZero(ate) > e.Agora;
        double Boost(string chave)
        {
            if (!Vigente(e.Loja?.Boosts.GetValueOrDefault(chave)))
                return 1;
            var mult = e.TiposBoost.FirstOrDefault(b => b.Chave == chave)?.Mult ?? 1;
            return double.IsFinite(mult) && mult > 0 ? mult : 1;
        }

        var xp = e.BonusXp is not null ? XpDoServidor(e.BonusXp, e) : XpLocal(e, Boost);
        var ativos = new List<BonusAtivo>(xp.Ativos);
        var loot = Boost("loot");
        if (loot != 1)
            ativos.Add(new BonusAtivo("boost loot", loot, null, e.Loja?.Boosts.GetValueOrDefault("loot")));
        var guildPct = Math.Max(0, Js.OuZero(e.GuildBonusPct));
        var farmPct = Math.Max(0, Js.OuZero(e.FarmEventoPct));
        if (farmPct > 0)
            ativos.Add(new BonusAtivo("evento de farm", null, farmPct, null));
        return new Multiplicadores(xp.XpTreinador, xp.XpPokemon, (loot - 1) * 100 + guildPct + farmPct, ativos, xp.Atrasados);
    }

    public static FaixaBonus FaixaNoNivel(FaixaBonus f, double nivelTreinador)
    {
        if (f.Atrasados is not { Mult: > 0 } a)
            return f;
        var fator = Analise.Atrasados.MultAtrasados(a.Alvo, nivelTreinador) / a.Mult;
        return fator == 1 ? f : f with { XpTreinador = f.XpTreinador * fator, XpPokemon = f.XpPokemon * fator };
    }

    private static IReadOnlyList<double> VencimentosFuturos(EntradaMultiplicadores e)
    {
        var candidatos = new List<double?> { e.Loja?.VipAte, e.GuildBoostAte, e.Evento?.Ate };
        candidatos.AddRange((e.Loja?.Boosts.Values ?? Enumerable.Empty<double>()).Select(v => (double?)v));
        candidatos.AddRange((e.BonusXp?.Partes ?? []).Select(p => p.Ate));
        return candidatos.OfType<double>().Where(t => double.IsFinite(t) && t > e.Agora).Distinct().Order().ToList();
    }

    public static IReadOnlyList<FaixaBonus> FaixasDeBonus(EntradaMultiplicadores e)
    {
        var inicios = new List<double> { e.Agora };
        inicios.AddRange(VencimentosFuturos(e));
        return inicios.Select((inicio, i) =>
        {
            var m = Calcular(e with { Agora = (long)inicio });
            var horas = i + 1 < inicios.Count ? (inicios[i + 1] - inicio) / MsHora : double.PositiveInfinity;
            return new FaixaBonus(horas, m.XpTreinador, m.XpPokemon, m.Atrasados);
        }).ToList();
    }

    public static (FaixaBonus Faixa, double Restante) FaixaEm(IReadOnlyList<FaixaBonus> faixas, double horas)
    {
        double inicio = 0;
        foreach (var faixa in faixas)
        {
            var fim = inicio + faixa.Horas;
            if (horas < fim)
                return (faixa, fim - horas);
            inicio = fim;
        }

        return (faixas.Count > 0 ? faixas[^1] : FaixaBonus.Neutra, double.PositiveInfinity);
    }
}
