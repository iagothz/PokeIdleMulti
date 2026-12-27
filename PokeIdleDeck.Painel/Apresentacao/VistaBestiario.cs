using System.Globalization;
using PokeIdleDeck.Painel.Analise;

namespace PokeIdleDeck.Painel.Apresentacao;

public sealed record LinhaTipoBestiarioVista(string Tipo, string Bonus, string Especies, bool ComBonus);

public sealed record LinhaProximoBestiarioVista(string Especie, string Tipos, string Abates, string Proximo, string Faltam, string Ritmo, string Tempo);

public sealed record VistaBestiario(
    string? Vazio,
    string Explicacao,
    IReadOnlyList<LinhaTipoBestiarioVista> Tipos,
    IReadOnlyList<LinhaProximoBestiarioVista> Proximos,
    string? SemProximos)
{
    public const string TextoSemLogin = "Esperando o jogo carregar…";
    public const string Todos = "todos";
    public const string NenhumProximo = "Nenhuma espécie desse elemento com degrau pela frente.";
    public const string NotaRitmo = "O ritmo é o da hunt onde você mais abateu essa espécie por hora ativa, pelas suas sessões gravadas; o tempo estimado assume ficar nessa hunt.";
    private const int MaxProximos = 25;
    private static readonly CultureInfo Pt = CultureInfo.GetCultureInfo("pt-BR");

    public static string TextoBp(double bp) => "+" + Analise.Bestiario.PctDoBp(bp).ToString("N2", Pt) + "%";

    public static string ExplicacaoDegraus =>
        $"Cada espécie dá dano extra contra a tipagem dela ao atingir {string.Join(", ", Analise.Bestiario.Degraus.Select(g => $"{Formatar.Curto(g.Abates)} abates ({TextoBp(g.Bp)})"))}. Vale o maior degrau; espécies da mesma tipagem somam. Só conta contra selvagens das hunts do Mapa (sem PvP, Boss ou Ginásio). Os abates vêm da Pokédex.";

    public IEnumerable<string> Textos()
    {
        if (Vazio is not null)
        {
            yield return Vazio;
            yield break;
        }
        yield return Explicacao;
        foreach (var t in Tipos)
            yield return $"{t.Tipo} {t.Bonus} {t.Especies}";
        foreach (var p in Proximos)
            yield return $"{p.Especie} {p.Abates} {p.Proximo} {p.Faltam} {p.Ritmo} {p.Tempo}";
        if (SemProximos is not null)
            yield return SemProximos;
    }

    public static VistaBestiario Montar(ResultadoBestiario? b, string filtro, Func<int?, string> nomeEspecie)
    {
        if (b is null)
            return new VistaBestiario(TextoSemLogin, "", [], [], null);
        var tipos = b.Tipos.Select(t => new LinhaTipoBestiarioVista(
            t.Tipo,
            t.Bp > 0 ? TextoBp(t.Bp) : Formatar.Vazio,
            $"{Formatar.Numero(t.Com)} / {Formatar.Numero(t.Total)}",
            t.Bp > 0)).ToList();
        var proximos = b.Proximos
            .Where(e => filtro == Todos || e.Tipos.Contains(filtro))
            .Take(MaxProximos)
            .Select(e => new LinhaProximoBestiarioVista(
                nomeEspecie(e.SpeciesId),
                string.Join(" ", e.Tipos),
                Formatar.Numero(e.Abates),
                e.Proximo is { } p ? $"{Formatar.Curto(p.Abates)} → {TextoBp(p.Bp)}" : Formatar.Vazio,
                Formatar.Numero(e.Faltam),
                e.Ritmo is { } r ? $"{Formatar.Numero(r.AbatesH)}/h em {r.Nome}" : "sem sessão",
                e.EtaMs is double eta ? Formatar.Duracao(eta) : Formatar.Vazio))
            .ToList();
        return new VistaBestiario(null, ExplicacaoDegraus, tipos, proximos, proximos.Count == 0 ? NenhumProximo : null);
    }
}
