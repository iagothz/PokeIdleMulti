using System.Globalization;
using PokeIdleDeck.Painel.Analise;
using PokeIdleDeck.Painel.Conta;
using PokeIdleDeck.Painel.Dominio;

namespace PokeIdleDeck.Painel.Apresentacao;

public sealed record LinhaMetaVista(string Rotulo, string Nivel, double NivelMinimo);

public sealed record ResultadoMeta(string Faltam, string Tempo);

public sealed record LinhaProjecaoVista(string Nivel, string Golpes, string XpH, string GoldH, string ChegaEm);

public sealed record SecaoCurvaVista(string Titulo, string Ajuste, string Agora, double FracaoTeto, IReadOnlyList<LinhaProjecaoVista> Linhas, string? Limite, string? Aviso);

public sealed record LinhaDuplaVista(string Titulo, string Detalhe, string Valor, string Sub);

public sealed record LinhaRefinoVista(string Stat, string Pontos, string Proximo);

public sealed record VistaProgresso(
    string? Vazio,
    string? TextoRitmo,
    string? Bonus,
    IReadOnlyList<LinhaMetaVista> Metas,
    SecaoCurvaVista? Curva,
    string? Evolucao,
    IReadOnlyList<LinhaDuplaVista> XpShare,
    IReadOnlyList<LinhaDuplaVista> Travados,
    string? TituloRefino,
    IReadOnlyList<LinhaRefinoVista> Refino)
{
    public const string TextoSemLogin = "O progresso aparece depois do login no jogo.";
    public const string NotaXpShare = "Considera o XP Share como XP extra, calculado sobre o XP/h do ativo na hunt atual.";
    public const string SemTravados = "Nenhum: todos os seus pokémons podem lutar (nível ≤ treinador + 5).";
    public const string NotaRefino = "Cada ponto de refino soma +1 ao stat base; o custo cresce com o cubo.";
    public const string AvisoAmostra = "Amostra pequena ou dispersa: a projeção ainda pode mudar bastante.";
    private const int NiveisAmostraConfiavel = 10;
    private const double R2Confiavel = 0.5;
    private const int NivelMaximoMeta = 1_000_000;

    public IEnumerable<string> Textos()
    {
        if (Vazio is not null)
            yield return Vazio;
        if (TextoRitmo is not null)
            yield return TextoRitmo;
        if (Bonus is not null)
            yield return Bonus;
        foreach (var m in Metas)
            yield return $"{m.Rotulo} nv {m.Nivel}";
        if (Curva is { } c)
        {
            yield return c.Titulo;
            yield return c.Ajuste;
            yield return c.Agora;
            foreach (var l in c.Linhas)
                yield return $"{l.Nivel} {l.Golpes} {l.XpH} {l.GoldH} {l.ChegaEm}";
            if (c.Limite is not null)
                yield return c.Limite;
            if (c.Aviso is not null)
                yield return c.Aviso;
        }
        if (Evolucao is not null)
            yield return Evolucao;
        foreach (var l in XpShare.Concat(Travados))
        {
            yield return l.Titulo;
            yield return l.Detalhe;
            yield return l.Valor;
            yield return l.Sub;
        }
        if (TituloRefino is not null)
            yield return TituloRefino;
        foreach (var r in Refino)
        {
            yield return r.Stat;
            yield return r.Pontos;
            yield return r.Proximo;
        }
    }

    public static string NomeDe(PokemonJogador p) => p.Nome ?? p.Nick ?? $"#{p.Id.Texto}";

    public static string Tempo(double? ms) => ms switch
    {
        null => "sem ritmo",
        0 => "já chegou",
        double v => $"~{Formatar.Duracao(v)}",
    };

    public static string TextoDoBonus(BonusAtivo b, long agora)
    {
        var vence = b.Ate is double ate && ate > agora ? $" (vence em {Formatar.Duracao(ate - agora)})" : "";
        return Multiplicadores.TextoBonus(b) + vence;
    }

    private static string TextoRitmoDe(RitmoProgresso r) => r switch
    {
        RitmoProgresso.Sessao => "no ritmo da sessão atual",
        RitmoProgresso.Simulado => "no ritmo simulado na hunt atual",
        _ => "sem ritmo (entre numa hunt)",
    };

    public static VistaProgresso Montar(ModeloConta m, long agora)
    {
        if (m.Progresso is not { } p)
            return new VistaProgresso(TextoSemLogin, null, null, [], null, null, [], [], null, []);
        var ativo = p.Ativo;
        var ritmo = p.CurvaNivel is { } cn
            ? $"Tempo pela curva de {cn.HuntNome}: o XP/h muda a cada nível do ativo, que sobe até treinador + 5."
            : $"Tempo {TextoRitmoDe(p.Ritmo)}.";
        var metas = new List<LinhaMetaVista> { new("Treinador", Formatar.Numero(p.NivelTreinador), p.NivelTreinador ?? 0) };
        if (ativo is not null)
            metas.Add(new LinhaMetaVista("Ativo", Formatar.Numero(ativo.Pokemon.Level), ativo.Pokemon.Level ?? 0));
        var evolucao = ativo?.Evolucao is { } e
            ? $"{NomeDe(ativo.Pokemon)} evolui no nv {Formatar.Numero(e.NivelEvolucao)}: faltam {Formatar.Numero(e.FaltamXp)} XP, cerca de {Formatar.Numero(e.Abates)} abates ({Tempo(e.MsAte)})."
            : null;
        return new VistaProgresso(
            null,
            ritmo,
            MontarBonus(p, agora),
            metas,
            p.CurvaNivel is null ? null : MontarCurva(p.CurvaNivel),
            evolucao,
            p.XpShare.Select(LinhaXpShare).ToList(),
            p.Travados.Select(t => new LinhaDuplaVista(
                NomeDe(t.Pokemon),
                $"nv {Formatar.Numero(t.Pokemon.Level)} · libera com o treinador no nv {Formatar.Numero(t.NivelTreinadorNecessario)}",
                $"{Formatar.Numero(t.FaltamXp)} XP",
                Tempo(t.MsAte))).ToList(),
            ativo is { Refino.Count: > 0 } ? $"Refino de {NomeDe(ativo.Pokemon)}" : null,
            (ativo?.Refino ?? []).Select(r => new LinhaRefinoVista(r.Stat, Formatar.Numero(r.Pontos), Formatar.Numero(r.Proximo))).ToList());
    }

    private static string? MontarBonus(ModeloProgresso p, long agora) =>
        p.BonusAtivos.Count == 0 ? null : TextoBonusAtivos(p.BonusAtivos, agora);

    public static string TextoBonusAtivos(IReadOnlyList<BonusAtivo> bonus, long agora)
    {
        var vencem = bonus.Any(b => b.Ate is double ate && ate > agora);
        return $"Bônus ativos: {string.Join(" · ", bonus.Select(b => TextoDoBonus(b, agora)))}."
            + (vencem ? " Os tempos já contam o fim de cada bônus." : "");
    }

    public static string PercentualTeto(double fracao) =>
        double.IsFinite(fracao) ? Js.Round(fracao * 100).ToString(CultureInfo.InvariantCulture) + "%" : Formatar.Vazio;

    private static LinhaDuplaVista LinhaXpShare(ReceptorNoProgresso r)
    {
        var nivel = r.Pokemon?.Level is double lv ? $"nv {Formatar.Numero(lv)} · " : "";
        var fonte = r.Receptor.Fonte == "casa" && r.Receptor.Raridade is Raridade rar ? $"casa {CasasBikes.Rotulo[rar]}" : "Exp. Share";
        return new LinhaDuplaVista(
            r.Pokemon is null ? $"Pokémon {r.Receptor.PokemonId}" : NomeDe(r.Pokemon),
            $"{nivel}{fonte} · {Formatar.Numero(Js.Round(r.Receptor.Pct * 100))}%",
            $"{Formatar.Curto(r.XpH)} XP/h",
            r.Previsao?.NivelAlvo is double alvo ? $"nv {Formatar.Numero(alvo)} em {Tempo(r.Previsao.MsAte)}" : "—");
    }

    private static SecaoCurvaVista MontarCurva(CurvaDaHunt c)
    {
        var a = c.Curva.Amostra;
        var pr = c.Projecao;
        var fraca = a.Niveis < NiveisAmostraConfiavel || c.Curva.Golpes.R2 < R2Confiavel;
        string? limite = pr.LimiteNivel is double lim
            ? $"Limite atual: nv {Formatar.Numero(lim)} (treinador + 5){(pr.Linhas.Count > 0 ? "." : "; o pokémon já está no limite.")}"
            : null;
        return new SecaoCurvaVista(
            $"Progressão por nível em {c.HuntNome}",
            $"Ajuste em {Formatar.Numero(a.Niveis)} níveis (nv {Formatar.Numero(a.NivelMin)}–{Formatar.Numero(a.NivelMax)}, {Formatar.Numero(a.Abates)} abates){(c.TipoSazonal is { } tipo ? $" no dia {tipo}" : "")}.",
            $"Agora: {Formatar.Fracao(pr.Atual.GolpesPorAbate)} golpes/abate, {Formatar.Numero(pr.Atual.AbatesH)} abates/h, {Formatar.Numero(pr.Atual.XpH)} XP/h. Você está em {PercentualTeto(pr.FracaoTeto)} do teto da hunt ({Formatar.Numero(pr.Teto.XpH)} XP/h e {Formatar.Numero(pr.Teto.GoldH)} gold/h com 1 golpe por abate).",
            pr.FracaoTeto,
            pr.Linhas.Select(l => new LinhaProjecaoVista($"nv {Formatar.Numero(l.Level)}", Formatar.Fracao(l.GolpesPorAbate), Formatar.Numero(l.XpH), Formatar.Numero(l.GoldH), Tempo(l.MsAte))).ToList(),
            limite,
            fraca ? AvisoAmostra : null);
    }

    public static int? AlvoParaGuardar(string texto)
    {
        if (texto.Length == 0)
            return null;
        var n = Json.Coagir(System.Text.Json.Nodes.JsonValue.Create(texto));
        return Json.Inteiro(n) && n > 0 && n <= NivelMaximoMeta ? (int)n : null;
    }

    public static int? AlvoValido(string texto, double nivelAtual) =>
        AlvoParaGuardar(texto) is int n && n > nivelAtual ? n : null;

    public static ResultadoMeta? Meta(ModeloProgresso p, string rotulo, string texto)
    {
        var doAtivo = rotulo == "Ativo";
        var nivel = doAtivo ? p.Ativo?.Pokemon.Level : p.NivelTreinador;
        if (doAtivo && p.Ativo is null)
            return null;
        if (AlvoValido(texto, nivel ?? 0) is not int alvo)
            return null;
        var c = p.CurvaNivel;
        Eta eta;
        if (c is not null && p.NivelTreinador is double nt && p.Ativo?.Pokemon.Level is double np)
            eta = CurvaNivel.EtaPelaCurva(c.Curva, new EstadoEta(
                doAtivo ? QuemSobe.Pokemon : QuemSobe.Treinador,
                alvo,
                new NivelXp(nt, p.XpTreinador),
                new NivelXp(np, p.Ativo.Pokemon.Xp),
                c.Bonus.XpBasePorAbate,
                c.Bonus.Faixas));
        else
        {
            var xp = doAtivo ? p.Ativo?.Pokemon.Xp : p.XpTreinador;
            eta = Progressao.EtaComBonus(xp ?? Progressao.XpTotalDoNivel(nivel ?? 1), alvo, doAtivo ? p.RitmoPokemon : p.RitmoTreinador);
            c = null;
        }
        return new ResultadoMeta($"faltam {Formatar.Numero(eta.Faltam)} XP", Tempo(eta.MsAte) + (c is not null ? " pela curva" : ""));
    }
}
