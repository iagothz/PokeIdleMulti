using System.Text.Json;
using PokeIdleDeck.Painel.Dominio;
using PokeIdleDeck.Painel.Registro;

namespace PokeIdleDeck.Painel.Mercado;

public enum SituacaoCompra
{
    Pendente,
    Comprada,
    NaoComprada,
}

public sealed record CompraRegistrada(
    string Id,
    string Nome,
    int EspecieId,
    int Nivel,
    double Preco,
    long Em,
    SituacaoCompra Situacao,
    bool Automatica,
    string? Motivo = null,
    long? SorteioAte = null);

public sealed class LivroCompras
{
    public const string ChaveMeta = "compras.mercado";
    public const long JanelaGastoMs = 86_400_000;
    public const long RetencaoMs = 31 * JanelaGastoMs;

    private readonly Action<string> _gravar;
    private readonly ILogPainel _log;
    private List<CompraRegistrada> _compras = [];

    public LivroCompras(Func<string?> ler, Action<string> gravar, ILogPainel log)
    {
        _gravar = gravar;
        _log = log;
        try
        {
            if (ler() is { Length: > 0 } texto)
                _compras = (JsonSerializer.Deserialize<List<CompraRegistrada>>(texto, JsonMercado.Opcoes) ?? throw new JsonException("livro vazio"))
                    .OrderByDescending(c => c.Em)
                    .ToList();
        }
        catch (Exception erro)
        {
            Ilegivel = true;
            _log.Error("Falha ao ler o registro de compras do Mercado; compras bloqueadas", null, erro);
        }
    }

    public bool Ilegivel { get; }

    public IReadOnlyList<CompraRegistrada> Compras => _compras;

    public CompraRegistrada? Pendente => _compras.FirstOrDefault(c => c.Situacao == SituacaoCompra.Pendente);

    public CompraRegistrada? Obter(string id) => _compras.FirstOrDefault(c => c.Id == id);

    public double Gasto(long agora) => _compras
        .Where(c => c.Situacao != SituacaoCompra.NaoComprada && c.Em > agora - JanelaGastoMs)
        .Sum(c => c.Preco);

    public bool Adicionar(CompraRegistrada compra) => Trocar(
    [
        compra,
        .. _compras.Where(c => c.Id != compra.Id && (c.Situacao == SituacaoCompra.Pendente || c.Em > compra.Em - RetencaoMs)),
    ]);

    public void Atualizar(CompraRegistrada compra)
    {
        var novas = _compras.Select(c => c.Id == compra.Id ? compra : c).ToList();
        if (!Trocar(novas))
            _compras = novas;
    }

    public void Remover(string id)
    {
        var novas = _compras.Where(c => c.Id != id).ToList();
        if (!Trocar(novas))
            _compras = novas;
    }

    private bool Trocar(List<CompraRegistrada> novas)
    {
        if (Ilegivel)
            return false;
        try
        {
            _gravar(JsonSerializer.Serialize(novas, JsonMercado.Opcoes));
        }
        catch (Exception erro)
        {
            _log.Error("Falha ao gravar o registro de compras do Mercado", null, erro);
            return false;
        }
        _compras = novas;
        return true;
    }
}
