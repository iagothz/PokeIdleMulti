using System.Globalization;
using PokeIdleDeck.Painel.Analise;
using PokeIdleDeck.Painel.Automacao;
using PokeIdleDeck.Painel.Conta;
using PokeIdleDeck.Painel.Dominio;

namespace PokeIdleDeck.Painel.Apresentacao;

public sealed record OpcaoCriterio(Criterio Criterio, string Texto);

public sealed record LinhaComando(string Hora, string Acao, string Origem, string Situacao, bool Recusado);

public sealed record VistaAutomacao(
    string? TextoViagem,
    bool PodeCancelarViagem,
    string? UltimaViagem,
    string TextoRecomendacao,
    IReadOnlyList<LinhaComando> Comandos,
    string TextoPasse,
    string TextoPrey,
    bool? AutoVenda,
    string? TextoTeto)
{
    public const string TextoRegra = "O Deck não joga por você: só envia ao jogo o que você clica (Viajar, Comprar e a chave da Auto Venda).";
    public const string TituloViagem = "Viagem";
    public const string TextoAjudaViagem = "Na aba Hunts, \"Ir agora\" ou o duplo clique numa hunt envia um pedido de troca. Se o jogo não trocar, clique de novo.";
    public const string TituloRecomendacao = "Recomendação de hunt";
    public const string TituloAutoVenda = "Auto Venda do jogo";
    public const string TextoChaveAutoVenda = "Vender na captura o que iria para o Depot";
    public const string TextoAjudaAutoVenda = "É a chave do próprio jogo: o Deck só liga e desliga quando você clica.";
    public const string TextoConfirmarAutoVenda = "O jogo passa a vender ao NPC, na hora da captura, todo pokémon que iria para o Depot. A venda não tem volta.\n\nFicam de fora: shiny, lendário, mítico, mega, acima do nível 100, P5, com Z-Move ou TM de área, refinado, inicial, com Exp. Share ou skin, em casa, e a equipe. O que a Auto Coleção separa e o que já está no Depot continuam com você.";
    public const string VerboConfirmarAutoVenda = "Ligar a Auto Venda";
    public const string TituloDiario = "Passe e Prey";
    public const string TextoAjudaDiario = "Só para acompanhar. Para coletar ou roletar sozinho, use Resgate do Passe e Prey automática, na janela Automações do jogo (VIP).";
    public const string TextoSemPasse = "O estado do Passe aparece depois do login no jogo.";
    public const string TextoSemPrey = "As cartelas do Prey aparecem depois do login no jogo.";
    public const string TituloNoJogo = "Agora é no próprio jogo";
    public const string TextoNoJogo = "Pokébola, poção, revive, repor itens, Torre Eterna, fila de PvP, troca para a melhor hunt, Passe e Prey ficam na janela Automações do jogo. O Deck não faz mais nenhuma delas.";

    public static IReadOnlyList<OpcaoCriterio> Criterios { get; } =
    [
        new(Criterio.Lucro, "Lucro/h"),
        new(Criterio.Xp, "XP/h"),
    ];

    public IEnumerable<string> Textos()
    {
        yield return TextoRegra;
        if (TextoViagem is not null)
            yield return TextoViagem;
        if (UltimaViagem is not null)
            yield return UltimaViagem;
        yield return TextoRecomendacao;
        yield return TextoPasse;
        yield return TextoPrey;
        if (AutoVenda is bool venda)
            yield return $"{TituloAutoVenda}: {(venda ? "ligada" : "desligada")}";
        if (TextoTeto is not null)
            yield return TextoTeto;
        yield return TextoNoJogo;
        foreach (var c in Comandos)
            yield return $"{c.Hora} {c.Acao} {c.Origem} {c.Situacao}";
    }

    public static string TextoIndo(StatusViagem v) => $"Pedido enviado: indo para {v.Alvo}";

    public static string TextoFim(FimViagem f) => f switch
    {
        FimViagem.Chegou => "chegou",
        FimViagem.TempoEsgotado => "o jogo não trocou em 60 s",
        FimViagem.Cancelada => "cancelada",
        FimViagem.NaoEnviada => "o pedido não saiu do Deck",
        _ => "cancelada (troca manual)",
    };

    private static string TextoSituacao(SituacaoComando s) => s switch
    {
        SituacaoComando.Enviado => "enviado",
        SituacaoComando.Confirmado => "confirmado",
        SituacaoComando.Recusado => "recusado",
        _ => "segurado",
    };

    public static VistaAutomacao Montar(ModeloConta m)
    {
        var p = m.PreferenciasAutomacao ?? PreferenciasAutomacao.Padrao;
        var a = m.Automacao;
        return new VistaAutomacao(
            a?.Viagem is { } v ? TextoIndo(v) : null,
            a?.Viagem is not null,
            a is { Viagem: null, UltimaViagem: { } u } ? $"Última viagem: {u.Alvo} · {TextoFim(u.Fim)}" : null,
            $"A melhor hunt da faixa é a de maior {(p.Criterio == Criterio.Xp ? "XP/h" : "lucro/h")}. Ela só é sugerida quando rende mais de {p.MargemPct.ToString("0.##", CultureInfo.GetCultureInfo("pt-BR"))}% acima da hunt atual.",
            (a?.Comandos ?? []).Select(c => new LinhaComando(
                DateTimeOffset.FromUnixTimeMilliseconds(c.Em).ToLocalTime().ToString("HH:mm:ss", CultureInfo.InvariantCulture),
                $"{c.T} · {c.Resumo}",
                c.Origem,
                c.Situacao == SituacaoComando.Segurado
                    ? $"segurado: {c.Motivo}"
                    : TextoSituacao(c.Situacao) + (c.Motivo is { } mot ? $" ({mot})" : ""),
                c.Situacao is SituacaoComando.Recusado or SituacaoComando.Segurado)).ToList(),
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
            _ => "falta coletar hoje",
        };
        return $"Passe: dia {e.Degrau} de {PasseBatalha.Dias}{(e.Quebrou ? " · a sequência zerou" : "")} · {situacao}";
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
            partes.Add("falta escolher o pokémon");
        return string.Join(" · ", partes);
    }

    public static double Margem(string texto, double padrao) =>
        double.TryParse(texto.Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var n) && n is >= 0 and <= double.MaxValue
            ? Math.Min(n, PreferenciasAutomacao.MargemPctMaxima)
            : padrao;
}
