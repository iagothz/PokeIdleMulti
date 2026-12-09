using System.Globalization;
using PokeIdleDeck.Painel.Automacao;
using PokeIdleDeck.Painel.Conta;

namespace PokeIdleDeck.Painel.Apresentacao;

public sealed record OpcaoBola(long? Id, string Texto);

public sealed record OpcaoCriterio(CriterioRotacao Criterio, string Texto);

public sealed record LinhaReposicaoVista(KindCompra Kind, long Id, string Nome, string Preco, string Estoque, bool Ligada, string Minimo, string Alvo);

public sealed record LinhaComando(string Hora, string Acao, string Origem, string Situacao, bool Recusado);

public sealed record VistaAutomacao(
    string AvisoSimulacao,
    bool Ligada,
    string? TextoViagem,
    bool PodeCancelarViagem,
    string? UltimaViagem,
    string TextoCaptura,
    IReadOnlyList<OpcaoBola> OpcoesBolaCaidos,
    string? AvisoFarm,
    string TextoRotacao,
    IReadOnlyList<LinhaReposicaoVista> LinhasReposicao,
    string? SemItens,
    IReadOnlyList<LinhaComando> Comandos)
{
    public const string TextoSimulacao = "Modo simulação: a automação decide e registra, mas nada é enviado ao jogo até a próxima versão do Deck.";
    public const string TextoChave = "Com a chave desligada o Deck não decide nada. Ligada, ele só decide as ações abaixo, no máximo uma por segundo de cada tipo.";
    public const string TextoCaidos = "Arremessa nos pokémons caídos pelo aviso de derrota que o jogo manda, sem precisar da janela \"Proximidade para capturar\": funciona no modo economia, sem renderizar o jogo. \"Sem parar\" arremessa em qualquer espécie, um a cada 1,1 s, revezando entre os caídos, e não liga o \"Lançar sem Parar\". Se a bola escolhida acabar, usa a mais barata que você tiver.";
    public const string TextoBolaMaisBarata = "A mais barata que você tiver";
    public const int ReavaliarMaximoMin = 1440;
    public const double MargemMaximaPct = 50;

    public static IReadOnlyList<OpcaoCriterio> Criterios { get; } = new[]
    {
        new OpcaoCriterio(CriterioRotacao.Lucro, "Lucro/h"),
        new OpcaoCriterio(CriterioRotacao.Xp, "XP/h"),
        new OpcaoCriterio(CriterioRotacao.Nivel, "Maior nível"),
    };

    public IEnumerable<string> Textos()
    {
        yield return AvisoSimulacao;
        yield return TextoChave;
        if (TextoViagem is not null)
            yield return TextoViagem;
        if (UltimaViagem is not null)
            yield return UltimaViagem;
        yield return TextoCaptura;
        yield return TextoCaidos;
        if (AvisoFarm is not null)
            yield return AvisoFarm;
        yield return TextoRotacao;
        if (SemItens is not null)
            yield return SemItens;
        foreach (var c in Comandos)
            yield return $"{c.Hora} {c.Acao} {c.Origem} {c.Situacao}";
    }

    public static string TextoFim(FimViagem f) => f switch
    {
        FimViagem.Chegou => "chegou",
        FimViagem.TempoEsgotado => "desistiu após 60 s",
        FimViagem.Cancelada => "cancelada",
        FimViagem.Simulada => "simulada",
        _ => "cancelada (troca manual)",
    };

    private static string TextoSituacao(SituacaoComando s) => s switch
    {
        SituacaoComando.Enviado => "enviado",
        SituacaoComando.Confirmado => "confirmado",
        SituacaoComando.Recusado => "recusado",
        _ => "simulado",
    };

    public static VistaAutomacao Montar(ModeloConta m, long agora)
    {
        var p = m.PreferenciasAutomacao ?? PreferenciasAutomacao.Padrao;
        var a = m.Automacao;
        var itens = m.ItensCompraveis ?? [];
        var v = a?.Viagem;
        var ultima = v is null && a?.UltimaViagem is { } u
            ? $"Última viagem: {u.Alvo} · {TextoFim(u.Fim)} ({Formatar.Numero(u.Tentativas)} tentativas)"
            : null;
        var opcoes = new List<OpcaoBola> { new(null, TextoBolaMaisBarata) };
        opcoes.AddRange(itens.Where(i => i.Kind == KindCompra.Ball).Select(i => new OpcaoBola(i.Id, $"{i.Nome} ({Formatar.Numero(i.Estoque)})")));
        var r = p.Rotacao;
        var rotacao = $"Troca quando o nível libera uma hunt nova e a cada {(r.ReavaliarMin > 0 ? Formatar.Numero(r.ReavaliarMin) : "—")} min (0 desliga a reavaliação). Hunts a até {r.MargemPct.ToString("0.##", CultureInfo.GetCultureInfo("pt-BR"))}% da melhor contam como empate e vence a de {(r.Criterio == CriterioRotacao.Lucro ? "maior XP/h" : "maior lucro/h")}.";
        return new VistaAutomacao(
            TextoSimulacao,
            p.Ligada,
            v is null ? null : $"Indo para {v.Alvo} · tentativa {Formatar.Numero(v.Tentativas)}",
            v is not null,
            ultima,
            a?.Vip == true
                ? "VIP: liga o \"lançar até capturar\" do jogo quando aparece uma espécie sem captura."
                : "Sem VIP: arremessa nos pokémons caídos, só nas espécies sem captura.",
            opcoes,
            p.Farm is { Ligado: true, Item: { } item } f ? $"Farmando {f.Nome ?? item} (aba Drops): a rotação fica pausada enquanto isso." : null,
            rotacao,
            itens.Select(i => Linha(i, p.Reposicao.Regras.FirstOrDefault(x => x.Kind == i.Kind && x.Id == i.Id))).ToList(),
            itens.Count == 0 ? "A lista da loja aparece depois do login no jogo." : null,
            (a?.Comandos ?? []).Select(c => new LinhaComando(
                DateTimeOffset.FromUnixTimeMilliseconds(c.Em).ToLocalTime().ToString("HH:mm:ss", CultureInfo.InvariantCulture),
                $"{c.T} · {c.Resumo}",
                c.Origem,
                TextoSituacao(c.Situacao) + (c.Motivo is { } mot ? $" ({mot})" : ""),
                c.Situacao == SituacaoComando.Recusado)).ToList());
    }

    private static LinhaReposicaoVista Linha(ItemCompravel i, RegraReposicao? regra) => new(
        i.Kind,
        i.Id,
        i.Nome,
        $"{Formatar.Numero(i.Preco)} gold",
        Formatar.Numero(i.Estoque),
        regra is not null,
        regra is null ? "—" : regra.Minimo.ToString(CultureInfo.InvariantCulture),
        regra is null ? "—" : regra.Alvo.ToString(CultureInfo.InvariantCulture));

    public static PreferenciasAutomacao Alternar(PreferenciasAutomacao p, string chave, bool valor) => chave switch
    {
        "ligada" => p with { Ligada = valor },
        "viagem" => p with { Viagem = valor },
        "autoBallDex" => p with { AutoBallDex = valor },
        "bolaSemParar" => p with { BolaSemParar = valor },
        "melhorAtivo" => p with { MelhorAtivo = valor },
        "reposicao" => p with { Reposicao = p.Reposicao with { Ligada = valor } },
        "rotacao" => p with { Rotacao = p.Rotacao with { Ligada = valor } },
        "farm" => p with { Farm = p.Farm with { Ligado = valor }, TopCatch = valor ? p.TopCatch with { Ligado = false } : p.TopCatch },
        "topCatch" => VistaTopCatch.LigarCaca(p, valor),
        _ => throw new ArgumentOutOfRangeException(nameof(chave), chave, "Chave de automação desconhecida"),
    };

    public static PreferenciasAutomacao AlternarRegra(PreferenciasAutomacao p, KindCompra kind, long id, bool ligada)
    {
        var resto = p.Reposicao.Regras.Where(x => !(x.Kind == kind && x.Id == id));
        var regras = ligada ? resto.Append(PreferenciasAutomacao.RegraPadrao(kind, id)) : resto;
        return p with { Reposicao = p.Reposicao with { Regras = regras.ToList() } };
    }

    public static PreferenciasAutomacao DefinirRegra(PreferenciasAutomacao p, KindCompra kind, long id, long? minimo, long? alvo)
    {
        if (p.Reposicao.Regras.FirstOrDefault(x => x.Kind == kind && x.Id == id) is not { } atual)
            return p;
        var maximo = PreferenciasAutomacao.MaximoQuantidadeRegra;
        var nova = atual with
        {
            Minimo = Math.Min(minimo ?? atual.Minimo, maximo - 1),
            Alvo = Math.Min(alvo ?? atual.Alvo, maximo),
        };
        if (nova.Alvo <= nova.Minimo)
            return p;
        var regras = p.Reposicao.Regras.Select(x => x == atual ? nova : x).ToList();
        return p with { Reposicao = p.Reposicao with { Regras = regras } };
    }

    public static string AssinaturaRegras(IReadOnlyList<LinhaReposicaoVista> linhas, bool ligada) =>
        string.Join("|", linhas.Select(l => $"{l.Kind}:{l.Id}:{l.Ligada}:{l.Minimo}:{l.Alvo}:{ligada}"));

    public static PreferenciasAutomacao DefinirTier(PreferenciasAutomacao p, string texto) =>
        p with
        {
            OutlandTier = Numero(texto) is double n
                ? (int)Math.Clamp(Math.Floor(n), PreferenciasAutomacao.TierOutlandMin, PreferenciasAutomacao.TierOutlandMax)
                : null,
        };

    public static int Inteiro(string texto, int padrao) =>
        Numero(texto) is double n && n >= 0 ? (int)Math.Min(Math.Floor(n), int.MaxValue) : padrao;

    public static double Decimal(string texto, double padrao) =>
        Numero(texto) is double n && n >= 0 ? n : padrao;

    private static double? Numero(string texto) =>
        double.TryParse(texto.Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var n) && double.IsFinite(n) ? n : null;
}
