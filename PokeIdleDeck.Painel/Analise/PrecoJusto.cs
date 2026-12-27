using PokeIdleDeck.Painel.Dominio;

namespace PokeIdleDeck.Painel.Analise;

public enum FontePreco
{
    VendasEstrito,
    VendasGrupo,
    Anuncios,
}

public enum CriterioComparavel
{
    Nivel,
    Nota,
    Refino,
    Iv,
}

public sealed record EstimativaPreco(double Valor, FontePreco Fonte, int Amostras, IReadOnlyList<CriterioComparavel> SemCriterios)
{
    public double? Teto { get; init; }
}

public sealed record OpcoesPreco(int AmostrasMinimas, int DiasVendas, long Agora);

public static class PrecoJusto
{
    public static readonly IReadOnlyList<int> FaixasNivel = [50, 100, 200, 300, 500];
    public const double ToleranciaIv = 15;
    public const double ToleranciaNota = 0.5;
    public const double ToleranciaNotaGrupo = 1;
    private const long DiaMs = 86_400_000;

    private static readonly CriterioComparavel[] Criterios = [CriterioComparavel.Nivel, CriterioComparavel.Nota, CriterioComparavel.Refino, CriterioComparavel.Iv];

    public static int FaixaDeNivel(double nivel)
    {
        var faixa = 0;
        for (var i = 0; i < FaixasNivel.Count; i++)
            if (nivel >= FaixasNivel[i])
                faixa = i + 1;
        return faixa;
    }

    public static double Mediana(IReadOnlyList<double> valores)
    {
        var ordenados = valores.Order().ToList();
        if (ordenados.Count == 0)
            return 0;
        var meio = ordenados.Count / 2;
        return ordenados.Count % 2 == 1 ? ordenados[meio] : (ordenados[meio - 1] + ordenados[meio]) / 2;
    }

    public static EstimativaPreco? Calcular(AnuncioMercado alvo, IReadOnlyList<VendaMercado> vendas, IReadOnlyList<AnuncioMercado> ativos, OpcoesPreco o)
    {
        var desde = o.Agora - o.DiasVendas * DiaMs;
        var doGrupo = SemRevendas(vendas.Where(v => v.Em >= desde && MesmoGrupo(alvo, v)));
        var outrosAtivos = ativos.Where(a => a.Id != alvo.Id && MesmoGrupo(alvo, a)).ToList();
        var minimo = Math.Max(1, o.AmostrasMinimas);
        var estimativa = Degrau(alvo, doGrupo, v => v.Preco, true, FontePreco.VendasEstrito, minimo)
            ?? Degrau(alvo, doGrupo, v => v.Preco, false, FontePreco.VendasGrupo, minimo)
            ?? Degrau(alvo, outrosAtivos, a => a.Preco, true, FontePreco.Anuncios, minimo);
        return estimativa is null ? null : Limitar(estimativa, MenorAnuncio(alvo, outrosAtivos));
    }

    private static EstimativaPreco Limitar(EstimativaPreco e, double? teto) =>
        teto is double t && t < e.Valor ? e with { Valor = t, Teto = t } : e;

    private static double? MenorAnuncio(FichaMercado alvo, IReadOnlyList<AnuncioMercado> ativos)
    {
        var semCriterios = CriteriosAusentes(alvo, ativos);
        var concorrentes = ativos.Where(a => a.Moeda == Moeda.Ouro && a.Qtd == 1 && Comparavel(alvo, a, semCriterios, false)).ToList();
        return concorrentes.Count == 0 ? null : concorrentes.Min(a => a.Preco);
    }

    private static double? Valor(CriterioComparavel c, FichaMercado f) => c switch
    {
        CriterioComparavel.Nivel => f.Nivel,
        CriterioComparavel.Nota => f.Nota,
        CriterioComparavel.Refino => f.Refino,
        _ => f.IvTotal,
    };

    private static bool MesmoGrupo(FichaMercado a, FichaMercado b) =>
        a.EspecieId == b.EspecieId && a.Forma == b.Forma && a.Shiny == b.Shiny && a.P5 == b.P5;

    private static List<CriterioComparavel> CriteriosAusentes(FichaMercado alvo, IReadOnlyCollection<FichaMercado> candidatos) =>
        Criterios.Where(c =>
        {
            if (Valor(c, alvo) is null)
                return true;
            var sem = candidatos.Count(f => Valor(c, f) is null);
            return sem * 2 > candidatos.Count;
        }).ToList();

    private static bool Comparavel(FichaMercado alvo, FichaMercado f, IReadOnlyCollection<CriterioComparavel> ignorar, bool estrito)
    {
        bool Usa(CriterioComparavel c) => !ignorar.Contains(c);
        var toleranciaNota = estrito ? ToleranciaNota : ToleranciaNotaGrupo;
        if (Usa(CriterioComparavel.Refino) && f.Refino != alvo.Refino)
            return false;
        if (FaixaDeNivel(f.Nivel) != FaixaDeNivel(alvo.Nivel))
            return false;
        if (Usa(CriterioComparavel.Nota) && (f.Nota is not double nota || Math.Abs(nota - (alvo.Nota ?? double.NaN)) > toleranciaNota))
            return false;
        if (!estrito)
            return true;
        return !(Usa(CriterioComparavel.Iv) && (f.IvTotal is not double iv || Math.Abs(iv - (alvo.IvTotal ?? double.NaN)) > ToleranciaIv));
    }

    private static EstimativaPreco? Degrau<T>(FichaMercado alvo, IReadOnlyList<T> candidatos, Func<T, double> preco, bool estrito, FontePreco fonte, int minimo)
        where T : FichaMercado
    {
        var semCriterios = CriteriosAusentes(alvo, candidatos);
        var comparaveis = candidatos.Where(f => Comparavel(alvo, f, semCriterios, estrito)).ToList();
        if (comparaveis.Count < minimo)
            return null;
        return new EstimativaPreco(Mediana(comparaveis.Select(preco).ToList()), fonte, comparaveis.Count, semCriterios);
    }

    private static List<VendaMercado> SemRevendas(IEnumerable<VendaMercado> vendas)
    {
        var avulsas = new List<VendaMercado>();
        var ordem = new List<string>();
        var maisRecente = new Dictionary<string, VendaMercado>();
        foreach (var v in vendas)
        {
            if (v.PokemonId is not string pokemonId)
            {
                avulsas.Add(v);
                continue;
            }
            if (!maisRecente.TryGetValue(pokemonId, out var atual))
                ordem.Add(pokemonId);
            if (atual is null || v.Em > atual.Em)
                maisRecente[pokemonId] = v;
        }
        return [.. avulsas, .. ordem.Select(id => maisRecente[id])];
    }
}
