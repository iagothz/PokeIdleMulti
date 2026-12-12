using System.Text.Json;
using System.Text.Json.Nodes;
using PokeIdleDeck.Painel.Dominio;
using PokeIdleDeck.Painel.Protocolo;
using PokeIdleDeck.Painel.Registro;

namespace PokeIdleDeck.Painel.Automacao;

public sealed class CapturaCaidos
{
    public const long IntervaloCliqueMs = 1_100;
    public const int MaximoCliquesPorCaido = 15;
    public const long TempoNoChaoMs = 30_000;

    private readonly IContextoAutomacao _ctx;
    private readonly Func<string, int?> _especiePorNome;
    private readonly Func<long?> _bola;
    private readonly Dictionary<long, Caido> _caidos = new();
    private long _ultimoArremesso = long.MinValue / 2;
    private long? _ultimoSlot;
    private bool _avisouSemBola;

    public CapturaCaidos(IContextoAutomacao ctx, Func<string, int?> especiePorNome, Func<long?> bola)
    {
        _ctx = ctx;
        _especiePorNome = especiePorNome;
        _bola = bola;
    }

    public static long? EscolherBola(Jogador j, long? preferida, Func<long, double?> precoBola)
    {
        var comEstoque = j.Bolas
            .Where(b => b.Value > 0 && long.TryParse(b.Key, out var id) && id > 0)
            .Select(b => long.Parse(b.Key))
            .ToList();
        if (preferida is long p && comEstoque.Contains(p))
            return p;
        return comEstoque
            .Where(id => precoBola(id) is > 0)
            .OrderBy(id => precoBola(id))
            .ThenBy(id => id)
            .Select(id => (long?)id)
            .FirstOrDefault();
    }

    public void AoEventos(IEnumerable<JsonNode?> eventos)
    {
        foreach (var ev in eventos)
            if (ev is JsonObject o)
                AoEvento(o);
    }

    private static long? Slot(JsonNode? no) =>
        Json.Tipo(no) == JsonValueKind.Number && Json.Numero(no) is double d && Json.Inteiro(d) && d >= 0 ? (long)d : null;

    private void AoEvento(JsonObject e)
    {
        var k = Json.Texto(e["k"]);
        var slot = Slot(e["slot"]);
        if (k == "hunt")
        {
            _caidos.Clear();
            _ultimoSlot = null;
        }
        else if (k == "morte" && Json.Texto(e["quem"]) == "selvagem" && !Verdadeiro(e["safari"]) && slot is long s)
        {
            var nome = Json.Texto(e["nome"])?.Trim() ?? "";
            _caidos[s] = new Caido(s, nome, _ctx.Agora() + TempoNoChaoMs);
        }
        else if (k == "bola" && slot is long sb)
        {
            _ultimoSlot = sb;
            if (Json.Booleano(e["sucesso"]) == true)
                _caidos.Remove(sb);
        }
        else if (k == "fugiu" && _ultimoSlot is long us)
        {
            var nome = Json.Texto(e["nome"]);
            if (_caidos.TryGetValue(us, out var alvo) && (nome is null || nome == alvo.Nome))
                _caidos.Remove(us);
            _ultimoSlot = null;
        }
    }

    private static bool Verdadeiro(JsonNode? no) => Json.Tipo(no) switch
    {
        JsonValueKind.True => true,
        JsonValueKind.Number => Json.Numero(no) != 0,
        JsonValueKind.String => Json.Texto(no)!.Length > 0,
        JsonValueKind.Object or JsonValueKind.Array => true,
        _ => false,
    };

    public string? Tique(bool todas = false)
    {
        var j = _ctx.Jogador();
        if (j is null)
            return null;
        var agora = _ctx.Agora();
        foreach (var slot in _caidos.Where(c => c.Value.Ate <= agora).Select(c => c.Key).ToList())
            _caidos.Remove(slot);
        var escolhido = Escolher(j, todas);
        if (escolhido is null || agora - _ultimoArremesso < IntervaloCliqueMs)
            return null;
        if (_bola() is not long ballId)
        {
            if (!_avisouSemBola)
                _ctx.Log.Warn("Sem bola para arremessar nos caídos");
            _avisouSemBola = true;
            return null;
        }
        _avisouSemBola = false;
        if (!_ctx.Enviar(Comando.BallThrow(ballId, escolhido.Slot), "caidos"))
            return null;
        escolhido.Feitos++;
        _ultimoArremesso = agora;
        _ctx.Log.Info(todas ? "Bola arremessada em caído" : "Bola arremessada em caído fora da pokédex",
            Ctx.De(("slot", escolhido.Slot), ("ballId", ballId), ("tentativa", escolhido.Feitos)));
        return escolhido.Nome.Length > 0 ? escolhido.Nome : null;
    }

    private Caido? Escolher(Jogador j, bool todas)
    {
        Caido? escolhido = null;
        foreach (var c in _caidos.Values)
        {
            if (!todas)
            {
                var especie = c.Nome.Length > 0 ? _especiePorNome(c.Nome) : null;
                if (especie is not int e || j.EspeciesCapturadas.Contains(e))
                    continue;
                if (c.Feitos >= MaximoCliquesPorCaido)
                    continue;
            }
            if (escolhido is null || c.Feitos < escolhido.Feitos || (c.Feitos == escolhido.Feitos && c.Ate >= escolhido.Ate))
                escolhido = c;
        }
        return escolhido;
    }

    private sealed class Caido(long slot, string nome, long ate)
    {
        public long Slot { get; } = slot;

        public string Nome { get; } = nome;

        public long Ate { get; } = ate;

        public int Feitos { get; set; }
    }
}
