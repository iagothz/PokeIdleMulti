using System.Globalization;
using System.Text.Json.Nodes;
using PokeIdleDeck.Painel.Protocolo;
using PokeIdleDeck.Painel.Registro;

namespace PokeIdleDeck.Painel.Automacao;

public enum SituacaoComando
{
    Enviado,
    Confirmado,
    Recusado,
    Simulado,
}

public sealed record RegistroComando(int Id, long Em, string T, string Resumo, string Origem, SituacaoComando Situacao, string? Motivo);

public delegate SituacaoComando Postar(int id, Comando comando);

public sealed class Emissor
{
    public const int MaximoRegistros = 20;

    private readonly Postar _postar;
    private readonly Func<bool> _ligado;
    private readonly Func<long> _agora;
    private readonly ILogPainel _log;
    private readonly List<RegistroComando> _registros = new();
    private int _proximoId;

    public Emissor(Postar postar, Func<bool> ligado, Func<long> agora, ILogPainel log, int primeiroId = 1)
    {
        _proximoId = primeiroId;
        _postar = postar;
        _ligado = ligado;
        _agora = agora;
        _log = log;
    }

    public int ProximoId => _proximoId;

    public SituacaoComando? UltimaSituacao { get; private set; }

    public bool Enviar(Comando? comando, string origem)
    {
        if (comando is null)
        {
            _log.Error("Comando fora do esquema não enviado", Ctx.De(("origem", origem)));
            return false;
        }
        if (!_ligado() && !Comandos.DeLeitura.Contains(comando.T))
            return false;
        var id = _proximoId++;
        var resumo = Resumir(comando);
        var situacao = _postar(id, comando);
        UltimaSituacao = situacao;
        _registros.Insert(0, new RegistroComando(id, _agora(), comando.T, resumo, origem, situacao, null));
        if (_registros.Count > MaximoRegistros)
            _registros.RemoveRange(MaximoRegistros, _registros.Count - MaximoRegistros);
        _log.Info(situacao == SituacaoComando.Simulado ? "Comando simulado" : "Comando enviado",
            Ctx.De(("id", id), ("t", comando.T), ("resumo", resumo), ("origem", origem)));
        return true;
    }

    public void AoResultado(int id, bool enviado, string? motivo)
    {
        var i = _registros.FindIndex(r => r.Id == id);
        if (i >= 0)
            _registros[i] = _registros[i] with
            {
                Situacao = enviado ? SituacaoComando.Confirmado : SituacaoComando.Recusado,
                Motivo = motivo ?? _registros[i].Motivo,
            };
        if (!enviado)
            _log.Warn("Comando recusado pela captura", Ctx.De(("id", id), ("enviado", false), ("motivo", motivo)));
    }

    public IReadOnlyList<RegistroComando> Historico() => _registros.ToList();

    public static string Resumir(Comando c)
    {
        var o = c.Corpo();
        string S(string k) => o[k] is JsonValue v ? Convert.ToString(v.ToString(), CultureInfo.InvariantCulture) : "";
        bool B(string k) => o[k] is JsonValue v && v.TryGetValue<bool>(out var b) && b;
        return c.T switch
        {
            "hunt.select" => S("slug"),
            "shop.buy" => $"{S("qty")}× {S("kind")} {S("id")}",
            "ball.throw" => $"bola {S("ballId")} no caído {S("slot")}",
            "team.active" => S("pokemonId"),
            "auto.set" => B("autoBallAteCapturar") ? "bola até capturar" : "automações",
            "outland.tier" => "Outland " + (int.Parse(S("tier"), CultureInfo.InvariantCulture) - 100).ToString(CultureInfo.InvariantCulture),
            "topcatch.pedir" => "lista do Top Catch",
            "ranking.pedir" => "ranking do Top Catch",
            "market.listar" => $"mercado p.{(o["pagina"] is JsonValue p ? p.GetValue<int>() + 1 : 1)}",
            "market.historicoGlobal" => o["busca"] is JsonValue b2 ? $"preços de {b2}" : $"preços p.{(o["pagina"] is JsonValue p2 ? p2.GetValue<int>() + 1 : 1)}",
            _ => c.T,
        };
    }
}
