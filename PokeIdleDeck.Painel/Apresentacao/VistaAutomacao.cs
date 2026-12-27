using System.Globalization;
using PokeIdleDeck.Painel.Automacao;
using PokeIdleDeck.Painel.Conta;
using PokeIdleDeck.Painel.Dominio;

namespace PokeIdleDeck.Painel.Apresentacao;

public sealed record OpcaoCriterio(CriterioRotacao Criterio, string Texto);

public sealed record LinhaComando(string Hora, string Acao, string Origem, string Situacao, bool Recusado);

public sealed record VistaAutomacao(
    string TextoModoAtual,
    bool Ligada,
    string? TextoViagem,
    bool PodeCancelarViagem,
    string? UltimaViagem,
    string? AvisoFarm,
    string TextoRotacao,
    IReadOnlyList<LinhaComando> Comandos,
    ModoAutomacao Modo = ModoAutomacao.Manual,
    string? TextoPausa = null,
    string? Aviso = null,
    string TextoPasse = "",
    string TextoPrey = "",
    bool? AutoVenda = null,
    string? TextoTeto = null)
{
    public const string TituloAutoVenda = "Auto Venda do jogo";
    public const string TextoChaveAutoVenda = "Vender na captura o que iria para o Depot";
    public const string TextoAjudaAutoVenda = "É a chave do próprio jogo: o Deck só liga e desliga, em qualquer modo.";
    public const string TextoConfirmarAutoVenda = "O jogo passa a vender ao NPC, na hora da captura, todo pokémon que iria para o Depot. A venda não tem volta.\n\nFicam de fora: shiny, lendário, mítico, mega, acima do nível 100, P5, com Z-Move ou TM de área, refinado, inicial, com Exp. Share ou skin, em casa, e a equipe. O que a Auto Coleção separa e o que já está no Depot continuam com você.";
    public const string VerboConfirmarAutoVenda = "Ligar a Auto Venda";

    public const string TextoChave = "Os seus cliques (Viajar na aba Hunts) saem em qualquer modo; só param sem conexão ou na Torre.";
    public const string TextoConfirmarAutomatico = "No Automático o Deck envia ao jogo, de verdade, as ações marcadas nesta aba. Para parar tudo na hora, use F8 ou o botão ⏸ Pausar tudo.";
    public const string TituloConfirmarAutomatico = "Modo Automático";
    public const string VerboConfirmarAutomatico = "Ligar o Automático";
    public const string TextoRetomar = "Retomar";
    public const string TituloDiario = "Passe e Prey";
    public const string TextoChavePasse = "Coletar o Passe todo dia";
    public const string TextoChavePrey = "Prey do dia";
    public const string TextoAjudaPasse = "Coleta o prêmio do dia (e o VIP, se você tiver) para a sequência não zerar. Ao coletar, o jogo abre a janela do prêmio. Nunca compra o Passe VIP.";
    public const string TextoAjudaPrey = "Faz só a roleta grátis e escolhe um pokémon da hunt atual; se nenhum aparecer nela, um das 10 melhores hunts do ranking. Nunca gasta Coins nem diamantes.";
    public const string TextoSemPasse = "O estado do Passe aparece depois do login no jogo.";
    public const string TextoSemPrey = "As cartelas do Prey aparecem depois do login no jogo.";
    public const string TituloNoJogo = "Agora é no próprio jogo";
    public const string TextoNoJogo = "Pokébola, poção, revive, repor itens, Torre Eterna e fila de PvP ficam na janela Automações do jogo. O Deck não faz mais nenhuma delas.";

    public static IReadOnlyList<(ModoAutomacao Modo, string Texto)> Modos { get; } =
    [
        (ModoAutomacao.Manual, "Manual"),
        (ModoAutomacao.Recomendar, "Recomendar"),
        (ModoAutomacao.Automatico, "Automático"),
    ];

    public static string TextoModo(ModoAutomacao modo) => modo switch
    {
        ModoAutomacao.Recomendar => "Recomendar: a automação decide e registra, mas nada é enviado ao jogo.",
        ModoAutomacao.Automatico => "Automático: as ações marcadas abaixo são enviadas ao jogo, no máximo uma por segundo de cada tipo.",
        _ => "Manual: o Deck não decide nada.",
    };

    public static string? TextoDaPausa(long? pausaAte, long agora) =>
        pausaAte is long ate && ate > agora ? $"Pausado · volta em {(long)Math.Ceiling((ate - agora) / 60_000.0)} min" : null;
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
        yield return TextoModoAtual;
        if (TextoPausa is not null)
            yield return TextoPausa;
        if (Aviso is not null)
            yield return Aviso;
        yield return TextoChave;
        if (TextoViagem is not null)
            yield return TextoViagem;
        if (UltimaViagem is not null)
            yield return UltimaViagem;
        if (AvisoFarm is not null)
            yield return AvisoFarm;
        yield return TextoRotacao;
        yield return TextoNoJogo;
        yield return TextoPasse;
        yield return TextoPrey;
        if (AutoVenda is bool venda)
            yield return $"{TituloAutoVenda}: {(venda ? "ligada" : "desligada")}";
        if (TextoTeto is not null)
            yield return TextoTeto;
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
        SituacaoComando.Segurado => "segurado",
        _ => "simulado",
    };

    public static VistaAutomacao Montar(ModeloConta m, long agora)
    {
        var p = m.PreferenciasAutomacao ?? PreferenciasAutomacao.Padrao;
        var a = m.Automacao;
        var v = a?.Viagem;
        var ultima = v is null && a?.UltimaViagem is { } u
            ? $"Última viagem: {u.Alvo} · {TextoFim(u.Fim)} ({Formatar.Numero(u.Tentativas)} tentativas)"
            : null;
        var r = p.Rotacao;
        var rotacao = $"Troca quando o nível libera uma hunt nova e a cada {(r.ReavaliarMin > 0 ? Formatar.Numero(r.ReavaliarMin) : "—")} min (0 desliga a reavaliação). Hunts a até {r.MargemPct.ToString("0.##", CultureInfo.GetCultureInfo("pt-BR"))}% da melhor contam como empate e vence a de {(r.Criterio == CriterioRotacao.Lucro ? "maior XP/h" : "maior lucro/h")}.";
        return new VistaAutomacao(
            TextoModo(p.Modo),
            p.Ligada,
            v is null ? null : $"Indo para {v.Alvo} · tentativa {Formatar.Numero(v.Tentativas)}",
            v is not null,
            ultima,
            p.Farm is { Ligado: true, Item: { } item } f ? $"Farmando {f.Nome ?? item} (aba Drops): a rotação fica pausada enquanto isso." : null,
            rotacao,
            (a?.Comandos ?? []).Select(c => new LinhaComando(
                DateTimeOffset.FromUnixTimeMilliseconds(c.Em).ToLocalTime().ToString("HH:mm:ss", CultureInfo.InvariantCulture),
                $"{c.T} · {c.Resumo}",
                c.Origem,
                c.Situacao == SituacaoComando.Segurado
                    ? $"segurado: {c.Motivo}"
                    : TextoSituacao(c.Situacao) + (c.Motivo is { } mot ? $" ({mot})" : ""),
                c.Situacao is SituacaoComando.Recusado or SituacaoComando.Segurado)).ToList(),
            p.Modo,
            TextoDaPausa(a?.PausaAte, agora),
            a?.Aviso,
            TextoDoPasse(a?.Passe, a?.NivelTreinador),
            TextoDoPrey(a?.Prey),
            a?.AutoVenda,
            VistaTeto.Resumo(m.Teto));
    }

    private static string TextoDoPasse(EstadoPasse? e, double? nivel)
    {
        if (e is null)
            return TextoSemPasse;
        if (nivel < PasseBatalha.NivelMinimo)
            return $"O Passe abre no nível {PasseBatalha.NivelMinimo}.";
        var situacao = e switch
        {
            { VipPendente: true } => "falta o prêmio VIP",
            { JaPegouHoje: true } => "já coletado hoje",
            _ => "pronto para coletar",
        };
        return $"Dia {e.Degrau} de {PasseBatalha.Dias}{(e.Quebrou ? " · a sequência zerou" : "")} · {situacao}";
    }

    private static string TextoDoPrey(StatusPrey? s) =>
        s is null ? TextoSemPrey : string.Join("\n", Enumerable.Range(0, s.Dia.Liberadas).Select(i => $"Cartela {i + 1}: {TextoDaCartela(s, i)}"));

    private static string TextoDaCartela(StatusPrey s, int i)
    {
        if (s.Dia.Cartelas[i] is not { } c)
            return "roleta grátis disponível";
        var partes = new List<string>();
        if (s.Nomes[i] is { } nome)
            partes.Add(nome);
        if (c.Valor is int valor)
            partes.Add(c.Bonus switch
            {
                "spawn" => $"+{valor} pokémon {(valor == 1 ? "extra" : "extras")}",
                "defesa" => $"−{valor}% de dano recebido",
                _ => $"+{valor}% de {c.Bonus}",
            });
        if (c.Estrelas is int estrelas)
            partes.Add($"{estrelas}★");
        if (c.Pk is null)
            partes.Add(s.Motivos[i] ?? "falta escolher o pokémon");
        return string.Join(" · ", partes);
    }

    public static PreferenciasAutomacao Alternar(PreferenciasAutomacao p, string chave, bool valor) => chave switch
    {
        "ligada" => DefinirModo(p, valor ? ModoAutomacao.Recomendar : ModoAutomacao.Manual),
        "viagem" => p with { Viagem = valor },
        "melhorAtivo" => p with { MelhorAtivo = valor },
        "rotacao" => p with { Rotacao = p.Rotacao with { Ligada = valor } },
        "passe" => p with { Passe = valor },
        "prey" => p with { Prey = valor },
        "farm" => p with { Farm = p.Farm with { Ligado = valor }, TopCatch = valor ? p.TopCatch with { Ligado = false } : p.TopCatch },
        "topCatch" => VistaTopCatch.LigarCaca(p, valor),
        _ => throw new ArgumentOutOfRangeException(nameof(chave), chave, "Chave de automação desconhecida"),
    };

    public static PreferenciasAutomacao DefinirModo(PreferenciasAutomacao p, ModoAutomacao modo) => p with { Modo = modo };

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
