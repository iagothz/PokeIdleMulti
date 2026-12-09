using System.Text.Json.Nodes;
using PokeIdleDeck.Painel.Automacao;
using PokeIdleDeck.Painel.Dominio;
using PokeIdleDeck.Painel.Protocolo;
using PokeIdleDeck.Painel.Registro;

namespace PokeIdleDeck.Painel.Tests.Automacao;

internal static class FakesAutomacao
{
    public static AutomacaoJogo Auto(string json = "{}") => Esquemas.LerAutomacao(JsonNode.Parse(json));

    public static Jogador JogadorDe(
        double? level = 100,
        double? gold = 1_000_000,
        string? activeId = "1",
        string? huntSlug = "a",
        bool noCentro = false,
        bool naTorre = false,
        IReadOnlyDictionary<string, long>? itens = null,
        IReadOnlyDictionary<string, long>? bolas = null,
        IReadOnlySet<int>? capturadas = null,
        AutomacaoJogo? automacao = null,
        bool vip = true,
        int? outlandTier = null,
        string? nick = "eu") =>
        new(nick, level, gold, null, null, null, activeId, huntSlug, noCentro, naTorre,
            Array.Empty<PokemonJogador>(),
            itens ?? new Dictionary<string, long>(),
            bolas ?? new Dictionary<string, long> { ["1"] = 50 },
            capturadas ?? new HashSet<int> { 10 },
            automacao ?? Auto(),
            vip,
            Array.Empty<CasaJogo>(),
            null,
            outlandTier);
}

internal sealed class ContextoFalso : IContextoAutomacao
{
    public ContextoFalso(Jogador? jogador = null, bool semJogador = false)
    {
        JogadorAtual = semJogador ? null : jogador ?? FakesAutomacao.JogadorDe();
    }

    public long AgoraMs { get; set; }

    public Jogador? JogadorAtual { get; set; }

    public bool Aceitar { get; set; } = true;

    public bool Simulando { get; set; }

    public bool UltimoEnvioSimulado => Simulando;

    public LogMemoria Memoria { get; } = new();

    public List<(Comando Comando, string Origem)> Enviados { get; } = new();

    public ILogPainel Log => Memoria;

    public long Agora() => AgoraMs;

    public Jogador? Jogador() => JogadorAtual;

    public bool Enviar(Comando? comando, string origem)
    {
        if (!Aceitar || comando is null)
            return false;
        Enviados.Add((comando, origem));
        return true;
    }

    public IReadOnlyList<string> Json() => Enviados.Select(e => e.Comando.ParaJson()).ToList();
}
