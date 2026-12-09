using System.Text;
using PokeIdleDeck.Painel.Analise;
using PokeIdleDeck.Painel.Automacao;
using PokeIdleDeck.Painel.Conta;

namespace PokeIdleDeck.Painel.Apresentacao;

public sealed record FiltrosHunts(Criterio Criterio, bool SoLiberadas, bool ComBonus, string Fonte, bool Avancado)
{
    public const string Estimativa = "estimativa";
    public const string Simulacao = "simulacao";
    public const string Medido = "medido";
    public const string Projecao = "projecao";

    public static readonly IReadOnlyList<string> Fontes = [Estimativa, Simulacao, Medido, Projecao];

    public static FiltrosHunts Padrao { get; } = new(Criterio.Lucro, false, false, Estimativa, false);
}

public sealed record LinhaHuntVista(
    string Slug,
    string Nome,
    string Nivel,
    bool Atual,
    string Segunda,
    string Valor,
    double Nota,
    double FracaoBarra,
    string? Delta,
    bool DeltaPositivo,
    string Confianca,
    string? Time,
    string Dica,
    Classificacao Tipo,
    bool Perigo);

public sealed record CardRecomendacaoVista(string? Vazio, string Titulo, string Valores, string Confianca, Confianca Nivel, string Motivos, bool Vale);

public sealed record VistaHunts(
    string? Vazio,
    CardRecomendacaoVista? CardRecomendacao,
    string CabecalhoValor,
    string RotuloLiberadas,
    string ResumoAvancado,
    IReadOnlyList<string> TextosAvancado,
    string? AvisoNivel,
    IReadOnlyList<LinhaHuntVista> Linhas,
    string? Rodape)
{
    public bool PodeViajar { get; init; }

    public string? TextoViagem { get; init; }

    public string? DestinoRecomendado { get; init; }

    public static Criterio CriterioDaRotacao(PreferenciasAutomacao p) => p.CriterioRecomendacao;

    public const string TextoVazio = "O ranking aparece depois do login no jogo.";
    public const string TextoSemRecomendacao = "Ainda sem dados para recomendar. Entre numa hunt e cace alguns minutos.";
    public const string TextoAvisoNivel = "O nível do treinador ainda não foi identificado; mostrando todas as hunts.";
    public const string TextoRodape = "* gold bruto: sem dados de consumo para descontar ainda.";
    private const int MaxLinhas = 60;

    public static readonly IReadOnlyDictionary<string, string> RotuloFonte = new Dictionary<string, string>
    {
        [FiltrosHunts.Estimativa] = "Estimativa combinada (recomendado)",
        [FiltrosHunts.Simulacao] = "Simulação de agora",
        [FiltrosHunts.Medido] = "Medido (histórico)",
        [FiltrosHunts.Projecao] = "Projeção do histórico",
    };

    public static readonly IReadOnlyDictionary<Confianca, string> RotuloConfianca = new Dictionary<Confianca, string>
    {
        [Analise.Confianca.Alta] = "confiança alta",
        [Analise.Confianca.Media] = "confiança média",
        [Analise.Confianca.Baixa] = "confiança baixa",
    };

    public static string TextoGanho(double? ganho)
    {
        if (ganho is not double g)
            return "";
        if (g >= 9)
            return $"×{Formatar.Numero(Js.Round(1 + g))}";
        var pct = Js.Round(g * 100);
        return $"{(pct > 0 ? "+" : "")}{Formatar.Numero(pct)}%";
    }

    private static BaseRanking BaseDe(string fonte) => fonte switch
    {
        FiltrosHunts.Medido => BaseRanking.Medido,
        FiltrosHunts.Projecao => BaseRanking.Projecao,
        _ => BaseRanking.Simulacao,
    };

    private static double ValorEm(LinhaRanking l, string fonte, FiltrosHunts f) =>
        fonte == FiltrosHunts.Estimativa
            ? Recomendacoes.ValorEstimado(l, f.Criterio, f.ComBonus)
            : Ranking.ValorDaLinha(l, f.Criterio, f.ComBonus, BaseDe(fonte));

    private static ValoresRanking ValoresDe(LinhaRanking l, FiltrosHunts f) =>
        f.Fonte == FiltrosHunts.Estimativa
            ? Recomendacoes.Estimar(l, f.ComBonus, f.Criterio).Valores
            : Ranking.ValoresDaLinha(l, f.ComBonus, BaseDe(f.Fonte));

    private static bool TemFonte(LinhaRanking l, string fonte) => fonte switch
    {
        FiltrosHunts.Medido => l.Medido is not null,
        FiltrosHunts.Projecao => l.Projecao is not null,
        _ => true,
    };

    private static string FontesDe(LinhaRanking l, FiltrosHunts f)
    {
        var partes = new List<string> { $"simulado {Formatar.Curto(ValorEm(l, FiltrosHunts.Simulacao, f))}" };
        if (l.Medido is { } m)
            partes.Add($"medido {Formatar.Curto(ValorEm(l, FiltrosHunts.Medido, f))} em {Formatar.Duracao(m.MsAtivo)}");
        if (l.Projecao is { } p)
            partes.Add($"projeção {Formatar.Curto(ValorEm(l, FiltrosHunts.Projecao, f))}{(p.Reconstruidas > 0 ? " (reconstruída)" : "")}");
        return string.Join(" · ", partes);
    }

    public static CardRecomendacaoVista Card(RecomendacaoHunt? r, Criterio criterio)
    {
        if (r is null)
            return new CardRecomendacaoVista(TextoSemRecomendacao, "", "", "", Analise.Confianca.Baixa, "", false);
        var empate = !r.Vale && !r.JaEsta && r.Atual is not null && r.EstimativaAtual is not null;
        var v = empate ? r.EstimativaAtual!.Valores : r.Estimativa.Valores;
        var principal = criterio == Criterio.Xp ? v.XpH : v.LucroH ?? v.GoldH;
        var titulo = r.JaEsta
            ? $"Você já está na melhor hunt: {r.Melhor.Nome}"
            : r.Vale
                ? $"Vá para {r.Melhor.Nome}"
                : $"Você está numa das melhores hunts: empate com {r.Melhor.Nome} ({TextoGanho(r.Ganho)})";
        var valores = new StringBuilder($"~{Formatar.Curto(principal)} {(criterio == Criterio.Xp ? "XP/h" : "lucro/h")}");
        if (r.Vale && r.Atual is not null)
            valores.Append($" · {TextoGanho(r.Ganho)} sobre {r.Atual.Nome}");
        if (criterio == Criterio.Xp && v.LucroH is double lucro)
            valores.Append($" · lucro {Formatar.ComSinal(lucro)}/h");
        return new CardRecomendacaoVista(
            null,
            (r.Vale ? "→ " : "✓ ") + titulo,
            valores.ToString(),
            RotuloConfianca[r.Estimativa.Confianca],
            r.Estimativa.Confianca,
            $"nv {Formatar.Numero(r.Melhor.Nivel)} · {string.Join(" · ", r.Motivos)}",
            r.Vale);
    }

    public static bool PodeViajarCom(ModeloConta? m) =>
        m?.PreferenciasAutomacao is { Ligada: true, Viagem: true } && m.Automacao?.NaTorre != true;

    public static VistaHunts Montar(ModeloConta? m, FiltrosHunts f)
    {
        var ranking = m?.Ranking;
        var cabecalho = f.Criterio == Criterio.Xp ? "XP/h" : "Lucro/h";
        var nivel = m?.NivelTreinador;
        var rotuloLiberadas = "só as liberadas" + (nivel is double n ? $" (treinador nv {Formatar.Numero(n)})" : "");
        var resumoAvancado = $"Avançado · {RotuloFonte.GetValueOrDefault(f.Fonte, RotuloFonte[FiltrosHunts.Estimativa]).Replace(" (recomendado)", "")} · {(f.ComBonus ? "com bônus de agora" : "sem bônus")}";
        if (ranking is null)
            return new VistaHunts(TextoVazio, null, cabecalho, rotuloLiberadas, resumoAvancado, [], null, [], null);
        var limite = f.SoLiberadas ? nivel : null;
        double ValorDe(LinhaRanking l) => ValorEm(l, f.Fonte, f);
        var linhas = ranking.Linhas
            .Where(l => TemFonte(l, f.Fonte) && (limite is not double lim || l.Nivel <= lim))
            .OrderByDescending(ValorDe)
            .ThenBy(l => l.Nivel)
            .Take(MaxLinhas)
            .ToList();
        var huntAtual = m!.HuntAtual;
        var atual = ranking.Linhas.FirstOrDefault(l => l.Slug == huntAtual);
        double? valorAtual = atual is null ? null : ValorDe(atual);
        var recomendacao = nivel is null || !m.TemAtivo
            ? null
            : Recomendacoes.Recomendar(ranking.Linhas, huntAtual, f.Criterio, nivel, (m.PreferenciasAutomacao ?? PreferenciasAutomacao.Padrao).MargemRecomendacao, f.ComBonus);
        var valores = linhas.Select(ValorDe).ToList();
        var maior = Math.Max(1, valores.DefaultIfEmpty(0).Max());
        var vistas = linhas.Select((l, i) => LinhaDe(l, valores[i], valores, maior, valorAtual, huntAtual, f)).ToList();
        var rodape = f.Criterio == Criterio.Lucro && linhas.Any(l => ValoresDe(l, f).LucroH is null) ? TextoRodape : null;
        return new VistaHunts(
            null,
            Card(recomendacao, f.Criterio),
            cabecalho,
            rotuloLiberadas,
            resumoAvancado,
            TextosAvancadoDe(m, ranking, f),
            f.SoLiberadas && nivel is null ? TextoAvisoNivel : null,
            vistas,
            rodape)
        {
            PodeViajar = PodeViajarCom(m),
            DestinoRecomendado = recomendacao is { Vale: true } r ? r.Melhor.Slug : null,
            TextoViagem = m.Automacao?.Viagem is { } viagem ? $"Indo para {viagem.Alvo} · tentativa {Formatar.Numero(viagem.Tentativas)}" : null,
        };
    }

    private static LinhaHuntVista LinhaDe(LinhaRanking l, double v, IReadOnlyList<double> todos, double maior, double? valorAtual, string? huntAtual, FiltrosHunts f)
    {
        var nota = v < 0 ? 0 : Tons.NotaPercentil(v, todos);
        var est = Recomendacoes.Estimar(l, f.ComBonus, f.Criterio);
        double? delta = valorAtual is double va && va > 0 && l.Slug != huntAtual ? v / va - 1 : null;
        var vals = ValoresDe(l, f);
        var segunda = new StringBuilder(l.MelhorPokemon?.Nome ?? l.MelhorPokemon?.Nick ?? "");
        if (l.Simulacao is { } sim)
            segunda.Append($" · {Formatar.Fracao(sim.AcoesPorAbate)} {(sim.AcoesPorAbate <= 1.5 ? "golpe" : "golpes")}");
        segunda.Append(est.MsMedido > 0 ? $" · {Formatar.Duracao(est.MsMedido)} medidos" : " · sem histórico");
        if (l.Medido?.DiaSazonalDiferente is { Count: > 0 } dias)
            segunda.Append($" · em dia {string.Join(" ", dias)}");
        var fontes = FontesDe(l, f);
        return new LinhaHuntVista(
            l.Slug,
            l.Nome,
            $"nv {Formatar.Numero(l.Nivel)}",
            l.Slug == huntAtual,
            segunda.ToString(),
            Formatar.Curto(v) + (f.Criterio == Criterio.Lucro && vals.LucroH is null ? "*" : ""),
            nota,
            v / maior,
            delta is double d ? TextoGanho(d) : null,
            delta > 0,
            RotuloConfianca[est.Confianca].Replace("confiança ", ""),
            f.Criterio == Criterio.Xp && vals.XpTimeH > v ? $"time {Formatar.Curto(vals.XpTimeH)}" : null,
            $"{Formatar.Numero(v)} · {fontes}",
            l.Tipo.Classificacao,
            l.Tipo.Perigo);
    }

    private static IReadOnlyList<string> TextosAvancadoDe(ModeloConta m, ResultadoRanking ranking, FiltrosHunts f)
    {
        var textos = new List<string>
        {
            "A estimativa combinada junta a simulação de agora com a projeção do seu histórico, pesando pelo tempo medido em cada hunt. Passe o mouse no valor para ver cada fonte.",
        };
        if (f.ComBonus)
        {
            var ativos = ranking.Multiplicadores.Ativos;
            textos.Add("Com os bônus de agora"
                + (ativos.Count > 0 ? $": {string.Join(" · ", ativos.Select(Multiplicadores.TextoBonus))}" : " (nenhum ativo)")
                + ", e o dia sazonal nas hunts simuladas.");
        }
        else
            textos.Add("Valores crus: sem VIP, boosts, guild e eventos, e sem o efeito do dia sazonal nas hunts simuladas. Nas linhas reais, o XP medido é dividido pelos bônus que você tinha em cada sessão.");
        if (f.Criterio == Criterio.Xp && m.Farm is { PctXpShare: > 0 } farm)
            textos.Add($"XP Share ativo (+{Formatar.Numero(Js.Round(farm.PctXpShare * 100))}%): \"time\" é o XP do ativo somado ao que vai para os postos das casas e para o Exp. Share.");
        textos.Add(ranking.Calibracao is { } c
            ? $"Simulação ajustada pelo seu ritmo real ({Formatar.Numero(Js.Round(c.Fator * 100))}% do simulado)."
            : "Cace 5 min para calibrar a simulação com o seu ritmo real.");
        return textos;
    }

    public string Texto()
    {
        var sb = new StringBuilder();
        void Linha(string? t)
        {
            if (!string.IsNullOrEmpty(t))
                sb.AppendLine(t);
        }
        Linha(Vazio);
        Linha(Vazio is null ? $"Ordenado por {CabecalhoValor}" : null);
        if (CardRecomendacao is { } c)
        {
            Linha(c.Vazio);
            Linha(c.Titulo);
            Linha(c.Valores.Length > 0 ? $"{c.Valores} · {c.Confianca}" : null);
            Linha(c.Motivos);
        }
        Linha(AvisoNivel);
        foreach (var l in Linhas)
            Linha($"{l.Nome} {l.Nivel} {l.Valor} {l.Confianca}");
        Linha(Rodape);
        return sb.ToString();
    }
}
