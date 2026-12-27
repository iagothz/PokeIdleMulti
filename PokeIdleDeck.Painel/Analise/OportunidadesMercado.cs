using PokeIdleDeck.Painel.Dominio;

namespace PokeIdleDeck.Painel.Analise;

public sealed record Oportunidade(AnuncioMercado Anuncio, EstimativaPreco Preco, double Margem, double MargemPct);

public static class OportunidadesMercado
{
    public const double ComissaoOuro = 0.15;
    public const double DiariaPokemon = 100_000;
    public const int NivelMinAnuncio = 50;
    public const double NotaMinAnuncio = 3.5;

    public static double MargemLiquida(double precoJusto, double preco, int diasAnuncio) =>
        (1 - ComissaoOuro) * precoJusto - preco - DiariaPokemon * diasAnuncio;

    public static bool PodeReanunciar(FichaMercado f)
    {
        if (f.Shiny || f.P5 || f.Lendario || f.Mitico)
            return true;
        return f.Nivel >= NivelMinAnuncio && f.Nota is double nota && nota >= NotaMinAnuncio;
    }

    public static IReadOnlyList<Oportunidade> Listar(IReadOnlyList<AnuncioMercado> ativos, IReadOnlyList<VendaMercado> vendas, PreferenciasMercado p, long agora)
    {
        var opcoes = new OpcoesPreco(p.AmostrasMinimas, p.DiasVendas, agora);
        var vendasPorGrupo = Agrupar(vendas);
        var ativosPorGrupo = Agrupar(ativos);
        var lista = new List<Oportunidade>();
        foreach (var anuncio in ativos)
        {
            if (!Elegivel(anuncio, agora))
                continue;
            var chave = ChaveGrupo(anuncio);
            var preco = PrecoJusto.Calcular(
                anuncio,
                vendasPorGrupo.GetValueOrDefault(chave) ?? [],
                ativosPorGrupo.GetValueOrDefault(chave) ?? [],
                opcoes);
            if (preco is null)
                continue;
            var margem = MargemLiquida(preco.Valor, anuncio.Preco, p.DiasAnuncio);
            var margemPct = margem / anuncio.Preco * 100;
            if (margemPct < p.MargemMinimaPct)
                continue;
            lista.Add(new Oportunidade(anuncio, preco, margem, margemPct));
        }
        return lista.OrderByDescending(o => o.Margem).ToList();
    }

    private static bool Elegivel(AnuncioMercado a, long agora)
    {
        if (a.Moeda != Moeda.Ouro || a.Qtd != 1 || a.Meu)
            return false;
        if (a.RetidoAte is double retido && retido > agora)
            return false;
        return PodeReanunciar(a);
    }

    private static (int, string, bool, bool) ChaveGrupo(FichaMercado f) => (f.EspecieId, f.Forma, f.Shiny, f.P5);

    private static Dictionary<(int, string, bool, bool), List<T>> Agrupar<T>(IEnumerable<T> lista)
        where T : FichaMercado
    {
        var grupos = new Dictionary<(int, string, bool, bool), List<T>>();
        foreach (var x in lista)
        {
            var chave = ChaveGrupo(x);
            if (grupos.TryGetValue(chave, out var grupo))
                grupo.Add(x);
            else
                grupos[chave] = [x];
        }
        return grupos;
    }
}
