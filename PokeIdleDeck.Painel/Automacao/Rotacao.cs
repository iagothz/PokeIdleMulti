using PokeIdleDeck.Painel.Analise;
using PokeIdleDeck.Painel.Registro;

namespace PokeIdleDeck.Painel.Automacao;

public sealed record CandidataRotacao(string Slug, double Nivel, double? LucroH, double XpH, double GoldH, Confianca? Confianca = null);

public sealed record OpcoesRotacao(
    Func<CriterioRotacao> Criterio,
    Func<IReadOnlyList<CandidataRotacao>> Candidatas,
    Action<string> Viajar,
    Func<bool>? Ocupada = null,
    Func<long>? IntervaloMs = null,
    Func<double>? Margem = null);

public sealed class Rotacao
{
    private readonly IContextoAutomacao _ctx;
    private readonly OpcoesRotacao _o;
    private double? _nivelVisto;
    private string? _huntVista;
    private long _desde;

    public Rotacao(IContextoAutomacao ctx, OpcoesRotacao o)
    {
        _ctx = ctx;
        _o = o;
    }

    public static IReadOnlyList<string> Melhores(IEnumerable<CandidataRotacao> candidatas, double nivel, CriterioRotacao criterio) =>
        candidatas
            .Where(c => c.Nivel <= nivel)
            .OrderByDescending(c => Valor(c, criterio))
            .ThenBy(c => c.Confianca == PokeIdleDeck.Painel.Analise.Confianca.Baixa ? 1 : 0)
            .Select(c => c.Slug)
            .ToList();

    internal static double Valor(CandidataRotacao c, CriterioRotacao criterio) => criterio switch
    {
        CriterioRotacao.Xp => c.XpH,
        CriterioRotacao.Nivel => c.Nivel,
        _ => c.LucroH ?? c.GoldH,
    };

    private static CriterioRotacao Desempate(CriterioRotacao c) => c switch
    {
        CriterioRotacao.Xp => CriterioRotacao.Lucro,
        CriterioRotacao.Lucro => CriterioRotacao.Xp,
        _ => CriterioRotacao.Lucro,
    };

    private static CandidataRotacao? MaiorPor(IEnumerable<CandidataRotacao> lista, CriterioRotacao criterio)
    {
        CandidataRotacao? melhor = null;
        foreach (var c in lista)
            if (melhor is null || Valor(c, criterio) > Valor(melhor, criterio))
                melhor = c;
        return melhor;
    }

    public static CandidataRotacao? EscolherHunt(
        IReadOnlyList<CandidataRotacao> candidatas,
        double nivelTreinador,
        CriterioRotacao criterio,
        double margem = 0,
        string? atual = null,
        bool aceitarBaixa = false)
    {
        var liberadas = candidatas.Where(c => c.Nivel <= nivelTreinador).ToList();
        var confiaveis = aceitarBaixa ? liberadas : liberadas.Where(c => c.Confianca != Confianca.Baixa || c.Slug == atual).ToList();
        var base_ = confiaveis.Count > 0 ? confiaveis : liberadas;
        var topo = MaiorPor(base_, criterio);
        if (topo is null)
            return null;
        var corte = criterio == CriterioRotacao.Nivel ? Valor(topo, criterio) : Valor(topo, criterio) * (1 - margem);
        var empatadas = base_.Where(c => Valor(c, criterio) >= corte).ToList();
        return empatadas.FirstOrDefault(c => c.Slug == atual) ?? MaiorPor(empatadas, Desempate(criterio));
    }

    public void Reiniciar()
    {
        _nivelVisto = null;
        _huntVista = null;
    }

    public string? Tique()
    {
        var j = _ctx.Jogador();
        if (j?.Level is not double nivel)
            return null;
        var agora = _ctx.Agora();
        if (_huntVista != j.HuntSlug)
        {
            _huntVista = j.HuntSlug;
            _desde = agora;
        }
        var anterior = _nivelVisto;
        _nivelVisto = nivel;
        if (_o.Ocupada?.Invoke() == true)
            return null;
        var candidatas = _o.Candidatas();
        var liberouNova = anterior is double a && nivel > a && candidatas.Any(c => c.Nivel > a && c.Nivel <= nivel);
        var intervalo = _o.IntervaloMs?.Invoke() ?? 0;
        var venceu = intervalo > 0 && agora - _desde >= intervalo;
        if (!liberouNova && !venceu)
            return null;
        _desde = agora;
        var criterio = _o.Criterio();
        var destino = EscolherHunt(candidatas, nivel, criterio, _o.Margem?.Invoke() ?? 0, j.HuntSlug, liberouNova);
        if (destino is null || destino.Slug == j.HuntSlug)
            return null;
        _ctx.Log.Info(liberouNova ? "Rotação: hunt nova liberada" : "Rotação: reavaliação",
            Ctx.De(("nivel", nivel), ("origem", j.HuntSlug), ("destino", destino.Slug), ("criterio", PreferenciasAutomacao.NomeCriterio(criterio))));
        _o.Viajar(destino.Slug);
        return destino.Slug;
    }
}
