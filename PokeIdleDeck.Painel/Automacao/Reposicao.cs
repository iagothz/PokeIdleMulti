using PokeIdleDeck.Painel.Dominio;
using PokeIdleDeck.Painel.Protocolo;
using PokeIdleDeck.Painel.Registro;

namespace PokeIdleDeck.Painel.Automacao;

public sealed record Compra(KindCompra Kind, long Id, long Qty, double Custo);

public sealed class Reposicao
{
    public const long EsperaEntreComprasMs = 30_000;
    public const long MaximoPorCompra = 10_000;

    private readonly IContextoAutomacao _ctx;
    private readonly Func<IReadOnlyList<RegraReposicao>> _regras;
    private readonly Func<double> _reservaGold;
    private readonly Func<KindCompra, long, double?> _preco;
    private readonly Dictionary<string, long> _ultimaCompra = new();
    private readonly HashSet<string> _avisados = new();

    public Reposicao(IContextoAutomacao ctx, Func<IReadOnlyList<RegraReposicao>> regras, Func<double> reservaGold, Func<KindCompra, long, double?> preco)
    {
        _ctx = ctx;
        _regras = regras;
        _reservaGold = reservaGold;
        _preco = preco;
    }

    public static string NomeKind(KindCompra k) => k == KindCompra.Ball ? "ball" : "item";

    public static long EstoqueDe(Jogador j, KindCompra kind, long id) =>
        (kind == KindCompra.Ball ? j.Bolas : j.Itens).TryGetValue(id.ToString(System.Globalization.CultureInfo.InvariantCulture), out var q) ? q : 0;

    public Compra? Tique()
    {
        var j = _ctx.Jogador();
        if (j?.Gold is not double gold)
            return null;
        var agora = _ctx.Agora();
        foreach (var r in _regras())
        {
            var chave = $"{NomeKind(r.Kind)}:{r.Id}";
            var estoque = EstoqueDe(j, r.Kind, r.Id);
            if (estoque >= r.Minimo)
            {
                _avisados.Remove(chave);
                continue;
            }
            if (_ultimaCompra.TryGetValue(chave, out var ultima) && agora - ultima < EsperaEntreComprasMs)
                continue;
            var preco = _preco(r.Kind, r.Id);
            if (preco is not double p || p <= 0)
            {
                AvisarUmaVez(chave, "Item sem preço conhecido na loja; reposição ignorada", r);
                continue;
            }
            var disponivel = gold - _reservaGold();
            var qty = (long)Math.Min(Math.Min(r.Alvo - estoque, Math.Floor(disponivel / p)), MaximoPorCompra);
            if (qty < 1)
            {
                AvisarUmaVez(chave, "Gold insuficiente para repor", r);
                continue;
            }
            if (!_ctx.Enviar(Comando.ShopBuy(NomeKind(r.Kind), r.Id, (int)Math.Min(qty, int.MaxValue)), "reposicao"))
                return null;
            _ultimaCompra[chave] = agora;
            _avisados.Remove(chave);
            var compra = new Compra(r.Kind, r.Id, qty, qty * p);
            _ctx.Log.Info("Reposição comprada", Ctx.De(("kind", NomeKind(r.Kind)), ("id", r.Id), ("qty", qty), ("custo", compra.Custo), ("estoque", estoque)));
            return compra;
        }
        return null;
    }

    private void AvisarUmaVez(string chave, string msg, RegraReposicao r)
    {
        if (!_avisados.Add(chave))
            return;
        _ctx.Log.Warn(msg, Ctx.De(("kind", NomeKind(r.Kind)), ("id", r.Id)));
    }
}
