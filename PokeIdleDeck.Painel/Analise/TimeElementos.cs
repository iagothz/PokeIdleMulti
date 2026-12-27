using PokeIdleDeck.Painel.Dominio;

namespace PokeIdleDeck.Painel.Analise;

public enum LocalPokemon
{
    Equipe,
    Guardado,
}

public sealed record CandidatoTime(
    PokemonJogador Pokemon,
    LocalPokemon Local,
    IReadOnlyList<string> Ataque,
    IReadOnlyList<string> Cobre,
    double Forca,
    double ForcaAtual,
    double? NivelProjetado = null,
    double XpFaltando = 0);

public sealed record CoberturaTipo(string Tipo, CandidatoTime? Melhor, int Opcoes);

public sealed record HuntDaCaptura(string Slug, string Nome, double Nivel);

public sealed record CapturaSugerida(int SpeciesId, IReadOnlyList<string> Ataque, IReadOnlyList<string> Cobre, HuntDaCaptura Hunt);

public sealed record ResultadoTimeElementos(
    IReadOnlyList<string> Tipos,
    double ForcaMaxima,
    IReadOnlyList<CoberturaTipo> Cobertura,
    IReadOnlyList<CandidatoTime> Sugerido,
    IReadOnlyList<string> DescobertosNoSugerido,
    IReadOnlyList<CapturaSugerida> Capturas,
    IReadOnlyDictionary<string, IReadOnlyList<CapturaSugerida>> CapturasPorTipo,
    double? NivelAlvo = null);

public sealed record EntradaTimeElementos(
    IReadOnlyList<PokemonJogador> Pokemons,
    string? ActiveId,
    CatalogoEspecies Catalogo,
    IReadOnlyDictionary<string, IReadOnlyDictionary<string, double>> Tabela,
    IReadOnlyList<Hunt> Hunts,
    double? NivelTreinador,
    double NivelMinimo = 0,
    bool ConsiderarPotencial = false,
    double? NivelAlvo = null);

public static class TimeElementos
{
    public const int TamanhoEquipe = 5;
    public const double SuperEfetivo = 2;
    public const double FolgaSobreTreinador = 5;
    private const int MaxCapturasPorTipo = 3;
    private const int MaxCapturasGerais = 8;
    private const double ForcaSemStats = 50;

    public static IReadOnlyList<string> TiposDoJogo(IReadOnlyDictionary<string, IReadOnlyDictionary<string, double>> tabela)
    {
        var tipos = new HashSet<string>();
        foreach (var (atq, linha) in tabela)
        {
            tipos.Add(atq.ToUpperInvariant());
            foreach (var def in linha.Keys)
                tipos.Add(def.ToUpperInvariant());
        }
        return tipos.OrderBy(t => t, StringComparer.Ordinal).ToList();
    }

    private static List<string> Cobertos(IReadOnlyList<string> ataque, IReadOnlyList<string> tipos, IReadOnlyDictionary<string, IReadOnlyDictionary<string, double>> tabela) =>
        ataque.Count == 0 ? [] : tipos.Where(t => Tipos.MelhorEfetividade(ataque, [t], tabela) >= SuperEfetivo).ToList();

    private static List<string> AtaqueDe(PokemonJogador pk, CatalogoEspecies catalogo)
    {
        var base_ = DicasTipo.TiposDoPokemon(pk, catalogo)?.Ataque ?? [];
        var tm = pk.TmElemental is { Length: > 0 } t ? new[] { t.ToUpperInvariant() } : [];
        return base_.Select(x => x.ToUpperInvariant()).Concat(tm).Distinct().ToList();
    }

    private static bool NaEquipe(PokemonJogador pk, string? activeId) => pk.Slot is not null || pk.Id.Texto == activeId;

    private static double? AlvoPadrao(EntradaTimeElementos e)
    {
        var niveis = e.Pokemons.Where(p => NaEquipe(p, e.ActiveId)).Select(p => p.Level ?? 1).OrderDescending().Take(2).ToList();
        return niveis.Count > 0 ? niveis[^1] : null;
    }

    private static double? AlvoEfetivo(EntradaTimeElementos e)
    {
        if (!e.ConsiderarPotencial || (e.NivelAlvo ?? AlvoPadrao(e)) is not double alvo)
            return null;
        return e.NivelTreinador is double treinador ? Math.Min(alvo, treinador + FolgaSobreTreinador) : alvo;
    }

    private static Bases Escalar(Bases b, double fator) =>
        new(b.Hp * fator, b.Atk * fator, b.Def * fator, b.SpAtk * fator, b.SpDef * fator, b.Speed * fator);

    private static CandidatoTime Candidato(PokemonJogador pk, EntradaTimeElementos e, IReadOnlyList<string> ataque, IReadOnlyList<string> cobre, double? alvo)
    {
        var local = NaEquipe(pk, e.ActiveId) ? LocalPokemon.Equipe : LocalPokemon.Guardado;
        var nivel = Math.Max(1, pk.Level ?? 1);
        var atual = ForcaOfensiva(pk, e.Catalogo);
        if (alvo is not double destino || destino <= nivel)
            return new CandidatoTime(pk, local, ataque, cobre, atual, atual);
        var xpAtual = Math.Max(pk.Xp ?? 0, Progressao.XpTotalDoNivel(nivel));
        return new CandidatoTime(pk, local, ataque, cobre, ForcaOfensiva(pk, e.Catalogo, destino), atual, destino, Math.Max(0, Progressao.XpTotalDoNivel(destino) - xpAtual));
    }

    public static double ForcaOfensiva(PokemonJogador pk, CatalogoEspecies catalogo, double? noNivel = null)
    {
        var nivelAtual = Math.Max(1, pk.Level ?? 1);
        var nivel = Math.Max(1, noNivel ?? nivelAtual);
        var fatorNivel = 2 * nivel / 5 + 2;
        var a = Atacantes.De(pk, catalogo);
        var stats = a?.StatsProntos is { } prontos
            ? Escalar(prontos, nivel / nivelAtual)
            : a?.Especie.Bases is { } b ? Combate.StatsNoNivel(b, a.Ivs, nivel, a.Qualidade, a.Mult) : null;
        var ofensivo = stats is not null ? Math.Max(stats.Atk, stats.SpAtk) : ForcaSemStats * (nivel / 100);
        return fatorNivel * Math.Max(1, ofensivo);
    }

    private static (List<CandidatoTime> Time, List<string> Faltam) EscolherTime(IReadOnlyList<CandidatoTime> candidatos, IReadOnlyList<string> tipos)
    {
        var faltam = new HashSet<string>(tipos);
        var atual = new Dictionary<string, double>();
        var time = new List<CandidatoTime>();
        var restantes = candidatos.ToList();
        while (time.Count < TamanhoEquipe)
        {
            CandidatoTime? melhor = null;
            double ganho = 0;
            foreach (var c in restantes)
            {
                var g = c.Cobre.Sum(tipo => Math.Max(0, c.Forca - atual.GetValueOrDefault(tipo)));
                if (g > ganho)
                {
                    melhor = c;
                    ganho = g;
                }
            }
            if (melhor is null || ganho <= 0)
                break;
            time.Add(melhor);
            restantes.Remove(melhor);
            foreach (var t in melhor.Cobre)
            {
                faltam.Remove(t);
                atual[t] = Math.Max(atual.GetValueOrDefault(t), melhor.Forca);
            }
        }
        return (time, tipos.Where(faltam.Contains).ToList());
    }

    private static List<CapturaSugerida> CapturasPara(IReadOnlyList<string> descobertos, EntradaTimeElementos e)
    {
        if (descobertos.Count == 0)
            return [];
        var porEspecie = new Dictionary<int, CapturaSugerida>();
        var ordem = new List<int>();
        foreach (var h in e.Hunts)
        {
            if (e.NivelTreinador is not double nivel || h.Nivel > nivel)
                continue;
            foreach (var esp in h.Especies)
            {
                if (e.Catalogo.Obter(esp.PokeId) is not { } especie)
                    continue;
                var ataque = (especie.TiposAtaque.Count > 0 ? especie.TiposAtaque : especie.Tipos).Select(t => t.ToUpperInvariant()).ToList();
                var cobre = Cobertos(ataque, descobertos, e.Tabela);
                if (cobre.Count == 0)
                    continue;
                if (porEspecie.TryGetValue(esp.PokeId, out var atual) && h.Nivel <= atual.Hunt.Nivel)
                    continue;
                if (!porEspecie.ContainsKey(esp.PokeId))
                    ordem.Add(esp.PokeId);
                porEspecie[esp.PokeId] = new CapturaSugerida(esp.PokeId, ataque, cobre, new HuntDaCaptura(h.Slug, string.IsNullOrEmpty(h.Nome) ? h.Slug : h.Nome, h.Nivel));
            }
        }
        return ordem.Select(id => porEspecie[id])
            .OrderByDescending(c => c.Cobre.Count)
            .ThenByDescending(c => c.Hunt.Nivel)
            .ToList();
    }

    public static ResultadoTimeElementos Montar(EntradaTimeElementos e)
    {
        var tipos = TiposDoJogo(e.Tabela);
        var alvo = AlvoEfetivo(e);
        var candidatos = new List<CandidatoTime>();
        foreach (var pokemon in e.Pokemons)
        {
            if ((pokemon.Level ?? 0) < e.NivelMinimo)
                continue;
            var ataque = AtaqueDe(pokemon, e.Catalogo);
            var cobre = Cobertos(ataque, tipos, e.Tabela);
            if (cobre.Count == 0)
                continue;
            candidatos.Add(Candidato(pokemon, e, ataque, cobre, alvo));
        }
        var porForca = candidatos.OrderByDescending(c => c.Forca).ToList();
        var cobertura = tipos.Select(tipo =>
        {
            var opcoes = porForca.Where(c => c.Cobre.Contains(tipo)).ToList();
            return new CoberturaTipo(tipo, opcoes.FirstOrDefault(), opcoes.Count);
        }).ToList();
        var (time, faltam) = EscolherTime(porForca, tipos);
        var alvoCaptura = cobertura.Where(c => c.Melhor is null).Select(c => c.Tipo).Concat(faltam).Distinct().ToList();
        var capturas = CapturasPara(alvoCaptura, e);
        var porTipo = alvoCaptura.ToDictionary(t => t, t => (IReadOnlyList<CapturaSugerida>)capturas.Where(c => c.Cobre.Contains(t)).Take(MaxCapturasPorTipo).ToList());
        return new ResultadoTimeElementos(
            tipos,
            porForca.FirstOrDefault()?.Forca ?? 0,
            cobertura,
            time,
            faltam,
            capturas.Take(MaxCapturasGerais).ToList(),
            porTipo,
            alvo);
    }
}
