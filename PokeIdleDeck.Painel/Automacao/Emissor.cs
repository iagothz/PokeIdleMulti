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
    Segurado,
}

public sealed record RegistroComando(int Id, long Em, string T, string Resumo, string Origem, SituacaoComando Situacao, string? Motivo);

public delegate SituacaoComando Postar(int id, Comando comando);

public sealed class Emissor
{
    public const int MaximoRegistros = 20;

    private readonly Postar _postar;
    private readonly Guardiao _guardiao;
    private readonly Func<long> _agora;
    private readonly ILogPainel _log;
    private readonly List<RegistroComando> _registros = new();
    private int _proximoId;

    public Emissor(Postar postar, Guardiao guardiao, Func<long> agora, ILogPainel log, int primeiroId = 1)
    {
        _proximoId = primeiroId;
        _postar = postar;
        _guardiao = guardiao;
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
        var resumo = Resumir(comando);
        var decisao = _guardiao.Avaliar(comando, origem);
        if (!decisao.Liberado)
        {
            Segurar(comando.T, resumo, origem, decisao.Motivo);
            return false;
        }
        var id = _proximoId++;
        var situacao = _postar(id, comando);
        Registrar(id, comando.T, resumo, origem, situacao, null);
        _log.Info(situacao == SituacaoComando.Enviado ? "Comando enviado" : "Comando não enviado",
            Ctx.De(("id", id), ("t", comando.T), ("resumo", resumo), ("origem", origem)));
        return situacao == SituacaoComando.Enviado;
    }

    public void AoResultado(int id, bool enviado, MotivoRecusa? recusa)
    {
        var motivo = recusa?.ToString().ToLowerInvariant();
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

    private void Registrar(int id, string t, string resumo, string origem, SituacaoComando situacao, string? motivo)
    {
        UltimaSituacao = situacao;
        _registros.Insert(0, new RegistroComando(id, _agora(), t, resumo, origem, situacao, motivo));
        if (_registros.Count > MaximoRegistros)
            _registros.RemoveRange(MaximoRegistros, _registros.Count - MaximoRegistros);
    }

    private void Segurar(string t, string resumo, string origem, string? motivo)
    {
        if (_registros.Count > 0 && _registros[0] is { Situacao: SituacaoComando.Segurado } topo
            && topo.T == t && topo.Resumo == resumo && topo.Origem == origem && topo.Motivo == motivo)
        {
            _registros[0] = topo with { Em = _agora() };
            UltimaSituacao = SituacaoComando.Segurado;
            return;
        }
        Registrar(_proximoId++, t, resumo, origem, SituacaoComando.Segurado, motivo);
        _log.Info("Comando segurado", Ctx.De(("t", t), ("resumo", resumo), ("origem", origem), ("motivo", motivo)));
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
            "topcatch.pedir" => "lista do Top Catch",
            "ranking.pedir" => "ranking do Top Catch",
            "wiki.economia" => "limite de drops do dia",
            "market.listar" => $"mercado p.{(o["pagina"] is JsonValue p ? p.GetValue<int>() + 1 : 1)}",
            "market.historicoGlobal" => o["busca"] is JsonValue b2 ? $"preços de {b2}" : $"preços p.{(o["pagina"] is JsonValue p2 ? p2.GetValue<int>() + 1 : 1)}",
            "market.anuncio" => $"conferir o anúncio {S("id")}",
            "market.historicoCompras" => "conferir as compras",
            "market.comprar" => $"anúncio {S("id")} por {S("preco")} Coins",
            "shop.autoVendaDepot" => B("ativo") ? "ligar a Auto Venda" : "desligar a Auto Venda",
            _ => c.T,
        };
    }
}
