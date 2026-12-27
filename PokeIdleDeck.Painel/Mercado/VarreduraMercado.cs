using System.Globalization;
using System.Text.Json.Nodes;
using PokeIdleDeck.Painel.Dominio;
using PokeIdleDeck.Painel.Protocolo;
using PokeIdleDeck.Painel.Registro;

namespace PokeIdleDeck.Painel.Mercado;

public enum FaseVarredura
{
    Parada,
    Vendas,
    Anuncios,
}

public enum OrigemResposta
{
    DaVarredura,
    Avulsa,
}

public sealed record ProgressoVarredura(FaseVarredura Fase, int Pagina, int PaginasLidas, int Anuncios, int Vendas, int Especies, bool Pausada, string? MotivoFim);

public sealed record ResultadoVarredura(IReadOnlySet<string> Vistos, double TetoLido, bool Completa);

public sealed record DepsVarredura(Func<Comando, bool> Enviar, Func<long> Agora, Func<PreferenciasMercado> Prefs, Func<bool> Pausada, ILogPainel Log);

public sealed class VarreduraMercado(DepsVarredura d)
{
    public const long IntervaloMinMs = 1_500;
    public const long TempoLimiteMs = 8_000;
    public const long EsperaAvulsaMs = 3_000;
    public const int TemposLimiteParaEncerrar = 2;
    public const long EsperaRecusaMs = 3_000;
    public const int AvulsasParaEncerrar = 5;
    public const int SeqInicial = 900_000_000;
    public const int PaginasVendasPorEspecie = 3;
    private const string OrdemVarredura = "baratos";

    private static readonly string[] CamposVazios =
    [
        "busca", "categoria", "nivelMin", "nivelMax", "potenciaMin", "potenciaMax", "qualidadeMin", "qualidadeMax",
        "notaMin", "notaMax", "bstMin", "bstMax", "ivHpMin", "ivHpMax", "ivAtkMin", "ivAtkMax", "ivDefMin", "ivDefMax",
        "ivSpAtkMin", "ivSpAtkMax", "ivSpDefMin", "ivSpDefMax", "ivSpdMin", "ivSpdMax",
    ];

    private static readonly string[] CamposFalsos = ["soShiny", "soP5", "soMega", "soLendario", "soTmElemental", "soTmAoe", "semOutland"];

    private FaseVarredura _fase = FaseVarredura.Parada;
    private int _pagina;
    private int _paginasLidas;
    private int _totalAnuncios;
    private int _totalVendas;
    private string? _motivoFim;
    private bool _pausada;
    private bool _aguardando;
    private long? _enviadoEm;
    private long _proximoEnvioEm;
    private int _temposLimite;
    private int _avulsasSeguidas;
    private long _semConexaoAte;
    private int _seq = SeqInicial - 1;
    private int _paginaVendas;
    private long _seqEsperado = -1;
    private HashSet<string> _vistos = [];
    private double _tetoLido;
    private List<ContagemEspecie> _especies = [];
    private Dictionary<int, ContagemEspecie> _especiesPorId = [];
    private List<string> _filaEspecies = [];
    private ResultadoVarredura? _resultadoPendente;

    public ProgressoVarredura Progresso =>
        new(_fase, _pagina, _paginasLidas, _totalAnuncios, _totalVendas, _filaEspecies.Count, _pausada, _motivoFim);

    public bool Iniciar()
    {
        if (_fase != FaseVarredura.Parada)
            return false;
        _fase = FaseVarredura.Anuncios;
        _pagina = 0;
        _paginasLidas = 0;
        _totalAnuncios = 0;
        _totalVendas = 0;
        _motivoFim = null;
        _aguardando = false;
        _temposLimite = 0;
        _avulsasSeguidas = 0;
        _semConexaoAte = 0;
        _proximoEnvioEm = 0;
        _enviadoEm = null;
        _vistos = [];
        _tetoLido = 0;
        _especies = [];
        _especiesPorId = [];
        _filaEspecies = [];
        _paginaVendas = 0;
        _resultadoPendente = null;
        d.Log.Info("Varredura do Mercado iniciada", Contexto(("paginasMax", d.Prefs().PaginasMax)));
        Tique();
        return true;
    }

    public void Parar()
    {
        if (_fase == FaseVarredura.Parada)
            return;
        _resultadoPendente = null;
        Encerrar("parada");
    }

    public OrigemResposta AoResposta(RespostaMercado r)
    {
        if (!EhEsperada(r))
        {
            if (_fase != FaseVarredura.Parada)
                ContarAvulsa(r);
            return OrigemResposta.Avulsa;
        }
        _aguardando = false;
        _temposLimite = 0;
        _avulsasSeguidas = 0;
        _paginasLidas++;
        if (r is RespostaVitrine v)
            LerAnuncios(v.Anuncios, v.Linhas, v.TotalPaginas);
        else if (r is RespostaHistoricoGlobal h)
            LerVendas(h.Vendas, h.TemMais);
        return OrigemResposta.DaVarredura;
    }

    public void RegistrarVendasNovas(int quantidade) => _totalVendas += quantidade;

    public void AoRecusa(string t, MotivoRecusa? motivo)
    {
        if (_fase == FaseVarredura.Parada || !t.StartsWith("market.", StringComparison.Ordinal))
            return;
        _aguardando = false;
        if (motivo is MotivoRecusa.SemConexao or MotivoRecusa.Limite)
        {
            var agora = d.Agora();
            if (motivo == MotivoRecusa.SemConexao)
            {
                _semConexaoAte = agora + EsperaRecusaMs;
                _pausada = true;
            }
            _proximoEnvioEm = Math.Max(_proximoEnvioEm, agora + EsperaRecusaMs);
            d.Log.Info("Pedido do Mercado adiado", Contexto(("motivo", motivo.ToString()), ("fase", _fase.ToString()), ("pagina", _pagina)));
            return;
        }
        ContarTempoLimite();
    }

    public ResultadoVarredura? Tique()
    {
        var resultado = _resultadoPendente;
        _resultadoPendente = null;
        if (_fase == FaseVarredura.Parada)
            return resultado;
        var agora = d.Agora();
        _pausada = d.Pausada() || agora < _semConexaoAte;
        if (_pausada)
        {
            _aguardando = false;
            return resultado;
        }
        if (_aguardando)
        {
            if (Desde(agora) < TempoLimiteMs)
                return resultado;
            _aguardando = false;
            if (ContarTempoLimite())
                return resultado;
        }
        if (agora < _proximoEnvioEm || Desde(agora) < IntervaloMinMs)
            return resultado;
        EnviarAtual(agora);
        return resultado;
    }

    private long Desde(long agora) => _enviadoEm is long enviado ? agora - enviado : long.MaxValue;

    private bool EhEsperada(RespostaMercado r)
    {
        if (!_aguardando)
            return false;
        return _fase switch
        {
            FaseVarredura.Anuncios => r is RespostaVitrine v
                && v.Pagina == _pagina
                && (v.Ordem is null || v.Ordem == OrdemVarredura)
                && !(v.Linhas > 0 && v.Anuncios.Count == 0),
            FaseVarredura.Vendas => r is RespostaHistoricoGlobal h && h.Seq == _seqEsperado,
            _ => false,
        };
    }

    private void EnviarAtual(long agora)
    {
        var comando = _fase == FaseVarredura.Anuncios ? PedidoAnuncios() : PedidoVendas();
        _enviadoEm = agora;
        if (comando is null || !d.Enviar(comando))
        {
            d.Log.Warn("Pedido do Mercado recusado", Contexto(("fase", _fase.ToString()), ("pagina", _pagina)));
            ContarTempoLimite();
            return;
        }
        _aguardando = true;
    }

    private Comando? PedidoAnuncios()
    {
        var p = d.Prefs();
        var o = new JsonObject
        {
            ["tipo"] = "pokemon",
            ["moeda"] = "gold",
            ["ordem"] = OrdemVarredura,
            ["criterios"] = new JsonArray(),
            ["elementos"] = new JsonArray(),
            ["tiposUnidos"] = true,
            ["especieId"] = 0,
            ["precoMin"] = TextoPreco(p.PrecoMin),
            ["precoMax"] = TextoPreco(p.PrecoMax),
            ["pagina"] = _pagina,
        };
        foreach (var campo in CamposVazios)
            o[campo] = "";
        foreach (var campo in CamposFalsos)
            o[campo] = false;
        return Comando.MarketListar(o);
    }

    private Comando? PedidoVendas()
    {
        _seqEsperado = ++_seq;
        var busca = _pagina < _filaEspecies.Count ? _filaEspecies[_pagina] : "";
        return Comando.MarketHistoricoGlobal(_paginaVendas, _seq, busca);
    }

    private static string TextoPreco(long? n) => n is long v ? v.ToString(CultureInfo.InvariantCulture) : "";

    private void ContarAvulsa(RespostaMercado r)
    {
        _aguardando = false;
        _proximoEnvioEm = Math.Max(_proximoEnvioEm, d.Agora() + EsperaAvulsaMs);
        _avulsasSeguidas++;
        var aba = r is RespostaVitrine ? "vitrine" : "historicoGlobal";
        d.Log.Debug("Resposta do Mercado fora da varredura", Contexto(("aba", aba), ("pagina", r.Pagina), ("seguidas", _avulsasSeguidas)));
        if (_avulsasSeguidas >= AvulsasParaEncerrar)
            Encerrar("respostas fora do esperado");
    }

    private bool ContarTempoLimite()
    {
        _temposLimite++;
        d.Log.Warn("Mercado sem resposta", Contexto(("fase", _fase.ToString()), ("pagina", _pagina)));
        if (_temposLimite < TemposLimiteParaEncerrar)
            return false;
        Encerrar("tempo limite");
        return true;
    }

    private void LerAnuncios(IReadOnlyList<AnuncioMercado> anuncios, int linhas, int? totalPaginas)
    {
        var p = d.Prefs();
        _totalAnuncios += anuncios.Count;
        var passouDoTeto = false;
        foreach (var a in anuncios)
        {
            _vistos.Add(a.Id);
            _tetoLido = Math.Max(_tetoLido, a.Preco);
            if (p.PrecoMax is long max && a.Preco > max)
                passouDoTeto = true;
            ContarEspecie(a);
        }
        var ultima = linhas == 0 || (totalPaginas is int total && _pagina + 1 >= total);
        if (ultima || passouDoTeto || _paginasLidas >= p.PaginasMax)
        {
            FecharAnuncios(ultima && !passouDoTeto);
            return;
        }
        _pagina++;
    }

    private void ContarEspecie(AnuncioMercado a)
    {
        if (!_especiesPorId.TryGetValue(a.EspecieId, out var atual))
        {
            var nova = new ContagemEspecie(a.Nome, a.Preco);
            _especiesPorId[a.EspecieId] = nova;
            _especies.Add(nova);
            return;
        }
        atual.Anuncios++;
        atual.MenorPreco = Math.Min(atual.MenorPreco, a.Preco);
    }

    private void FecharAnuncios(bool completa)
    {
        _resultadoPendente = new ResultadoVarredura(_vistos, _tetoLido, completa);
        _filaEspecies = _especies
            .Where(e => e.Nome != "")
            .OrderByDescending(e => e.Anuncios)
            .ThenBy(e => e.MenorPreco)
            .Select(e => e.Nome)
            .Distinct(StringComparer.Ordinal)
            .Take(d.Prefs().PaginasMax)
            .ToList();
        d.Log.Info("Anúncios do Mercado lidos", Contexto(
            ("paginas", _paginasLidas), ("anuncios", _totalAnuncios), ("completa", completa), ("especies", _filaEspecies.Count)));
        if (_filaEspecies.Count == 0)
        {
            Encerrar("concluída");
            return;
        }
        _fase = FaseVarredura.Vendas;
        _pagina = 0;
    }

    private void LerVendas(IReadOnlyList<VendaMercado> vendas, bool temMais)
    {
        var nome = _pagina < _filaEspecies.Count ? _filaEspecies[_pagina] : null;
        var daEspecie = vendas.Count(v => v.Nome == nome);
        var proximaPagina = _paginaVendas + 1;
        if (temMais && daEspecie * 2 < vendas.Count && proximaPagina < PaginasVendasPorEspecie)
        {
            _paginaVendas = proximaPagina;
            return;
        }
        _paginaVendas = 0;
        _pagina++;
        if (_pagina >= _filaEspecies.Count)
            Encerrar("concluída");
    }

    private void Encerrar(string motivo)
    {
        _fase = FaseVarredura.Parada;
        _aguardando = false;
        _motivoFim = motivo;
        d.Log.Info("Varredura do Mercado encerrada", Contexto(
            ("motivo", motivo), ("paginas", _paginasLidas), ("anuncios", _totalAnuncios), ("vendas", _totalVendas)));
    }

    private static Dictionary<string, object?> Contexto(params (string Chave, object? Valor)[] campos) =>
        campos.ToDictionary(c => c.Chave, c => c.Valor);

    private sealed class ContagemEspecie(string nome, double menorPreco)
    {
        public string Nome { get; } = nome;

        public int Anuncios { get; set; } = 1;

        public double MenorPreco { get; set; } = menorPreco;
    }
}
