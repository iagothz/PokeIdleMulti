using PokeIdleDeck.Painel.Analise;
using PokeIdleDeck.Painel.Conta;
using PokeIdleDeck.Painel.Dominio;

namespace PokeIdleDeck.Painel.Apresentacao;

public sealed record LinhaTimeVista(string Nome, string Nivel, string Detalhes, string Valor, string ValorCompleto, double Fracao, double Nota, string Coluna3, bool Ativo);

public sealed record LinhaCoberturaVista(string Tipo, string Melhor, string Opcoes, bool Descoberto);

public sealed record LinhaSugeridoVista(string Pokemon, string Cobre, string Nome, string Nivel, string Forca);

public sealed record LinhaCapturaVista(string Tipo, string Capturas);

public sealed record VistaElementos(
    string TituloSugerido,
    IReadOnlyList<LinhaSugeridoVista> Sugerido,
    string? NenhumSugerido,
    string? SemCobertura,
    string? TodosCobertos,
    IReadOnlyList<LinhaCoberturaVista> Cobertura,
    string? NotaCapturas,
    IReadOnlyList<LinhaCapturaVista> Capturas,
    string? Treinar = null,
    string? NivelAlvo = null,
    string? ForaDaEquipe = null)
{
    public IEnumerable<string> Textos()
    {
        yield return "Time por elementos";
        yield return TituloSugerido;
        foreach (var l in Sugerido)
            yield return $"{l.Pokemon} {l.Cobre}";
        foreach (var t in new[] { ForaDaEquipe, Treinar, NenhumSugerido, SemCobertura, TodosCobertos })
            if (t is not null)
                yield return t;
        yield return "Cobertura por elemento";
        foreach (var c in Cobertura)
            yield return $"{c.Tipo} {c.Melhor} {c.Opcoes}";
        if (NotaCapturas is not null)
            yield return NotaCapturas;
        foreach (var c in Capturas)
            yield return $"{c.Tipo} {c.Capturas}";
    }
}

public sealed record VistaTime(string? Vazio, string? Titulo, string? Calibracao, IReadOnlyList<LinhaTimeVista> Linhas, string? SemEspecies)
{
    public const string TextoSemHunt = "Entre numa hunt para simular o seu time contra os selvagens dela.";
    public const string NotaGolpes = "“Golpes” é quantos ataques seu pokémon precisa por abate; “aguenta” é quanto tempo ele resiste a um selvagem sem poção.";
    public const string NotaElementos = "Um pokémon cobre um elemento quando tem golpe super efetivo (×2 ou mais) contra ele, contando o TM elemental. Procura na equipe, no depot e na coleção. A força vem do nível e do maior entre Atk e SpAtk (com IV, qualidade, potência e refino), em escala de 100 para o seu mais forte; o time sugerido soma a força do melhor contra cada elemento. Com “Considerar potencial”, quem está abaixo do nível-alvo é comparado com a força que terá nele, mantendo IV, qualidade, potência e refino; o alvo vazio usa o segundo nível mais alto da equipe, até treinador + 5.";
    private const double ResistenciaLongaS = 600;

    public IEnumerable<string> Textos()
    {
        foreach (var t in new[] { Vazio, Titulo, Calibracao, SemEspecies })
            if (t is not null)
                yield return t;
        foreach (var l in Linhas)
            yield return $"{l.Nome} nv {l.Nivel} {l.Detalhes} {l.Valor} {l.Coluna3}";
    }

    public static string ForcaRelativa(double forca, double maxima) => Formatar.Numero(Math.Max(1, Js.Round(forca / maxima * 100)));

    public static double LerNivelMinimo(string? texto)
    {
        var n = Math.Floor(Json.Coagir(System.Text.Json.Nodes.JsonValue.Create(texto ?? "")));
        return double.IsFinite(n) ? Math.Max(0, n) : 0;
    }

    public static double? LerNivelAlvo(string? texto) => LerNivelMinimo(texto) is var n and > 0 ? n : null;

    public static string NomeDe(PokemonJogador p) => p.Nome ?? p.Nick ?? $"#{p.Id.Texto}";

    public static string Resistencia(double? s) => s is not double v ? Formatar.Vazio : v >= ResistenciaLongaS ? "10min+" : Formatar.Duracao(v * 1000);

    public static string Detalhes(double golpes, double tAbateS, double? segundosParaDesmaiar) =>
        $"{Formatar.Fracao(golpes)} golpes · {Formatar.Fracao(tAbateS)} s/abate · aguenta {Resistencia(segundosParaDesmaiar)}";

    public static string TextoCalibracao(Calibracao? cal)
    {
        if (cal is null)
            return "sem calibração ainda (cace 5 min com um pokémon para calibrar)";
        var partes = new List<string> { $"calibrado por {Formatar.Numero(cal.Sessoes)} sessões" };
        var c = cal.Componentes;
        if (c?.FatorDano is double fd && fd != 0)
            partes.Add($"dano real ×{Formatar.Fracao(fd)} do simulado");
        if (c?.DeslocamentoPorAbateS is double d)
            partes.Add($"andando {Formatar.Fracao(d)} s/abate");
        if (c?.EsperaPorOndaS is double e)
            partes.Add($"espera {Formatar.Fracao(e)} s/onda");
        partes.Add($"ajuste final ×{Formatar.Fracao(cal.Fator)}");
        return string.Join(" · ", partes);
    }

    public static VistaTime Montar(ModeloConta m)
    {
        if (m.Time is not { } t)
            return new VistaTime(TextoSemHunt, null, null, [], null);
        var melhor = t.Linhas.Count > 0 ? t.Linhas[0].XpPokemonH : 0;
        var linhas = t.Linhas.Select(a => new LinhaTimeVista(
            NomeDe(a.Pokemon),
            Formatar.Numero(a.Pokemon.Level),
            Detalhes(a.AcoesPorAbate, a.TAbateS, a.SegundosParaDesmaiar),
            Formatar.Curto(a.XpPokemonH),
            Formatar.Numero(a.XpPokemonH),
            Fracao(a.XpPokemonH, melhor),
            Tons.NotaVsMelhor(a.XpPokemonH, melhor),
            Formatar.Numero(a.AbatesH),
            a.Pokemon.Id.Texto == t.AtivoId)).ToList();
        return new VistaTime(
            null,
            $"Seu time em {t.HuntNome} · nv {Formatar.Numero(t.HuntNivel)}",
            TextoCalibracao(t.Calibracao),
            linhas,
            linhas.Count == 0 ? "Faltam os dados de espécie dos seus pokémons para simular." : null);
    }

    public static string TituloValor(string criterio) => criterio == "gold" ? "Gold/h" : "XP/h";

    public static IReadOnlyList<LinhaTimeVista> Simulacao(IReadOnlyList<AnaliseDeHunt> hunts, string criterio)
    {
        double ValorDe(AnaliseDeHunt h) => criterio == "gold" ? h.Analise.GoldH : h.Analise.XpPokemonH;
        var melhor = hunts.Count > 0 ? ValorDe(hunts[0]) : 0;
        return hunts.Select(h => new LinhaTimeVista(
            h.Nome,
            Formatar.Numero(h.Nivel),
            Detalhes(h.Analise.AcoesPorAbate, h.Analise.TAbateS, h.Analise.SegundosParaDesmaiar),
            Formatar.Curto(ValorDe(h)),
            Formatar.Numero(ValorDe(h)),
            Fracao(ValorDe(h), melhor),
            Tons.NotaVsMelhor(ValorDe(h), melhor),
            Formatar.Fracao(h.Analise.TAbateS),
            false)).ToList();
    }

    private static double Fracao(double v, double melhor) => melhor > 0 && double.IsFinite(v) ? Math.Clamp(v / melhor, 0, 1) : 0;

    private static string Local(LocalPokemon l) => l == LocalPokemon.Equipe ? "na equipe" : "no depot/coleção";

    private static string NomeCandidato(CandidatoTime c, double maxima, Func<int?, string> nomeEspecie)
    {
        var forca = TextoForca(c, maxima) is { Length: > 0 } f ? $" · força {f}" : "";
        return $"{NomeOuEspecie(c.Pokemon, nomeEspecie)} (nv {TextoNivel(c)}{forca} · {Local(c.Local)})";
    }

    private static string TextoNivel(CandidatoTime c) =>
        c.NivelProjetado is double n ? $"{Formatar.Numero(c.Pokemon.Level)} → {Formatar.Numero(n)}" : Formatar.Numero(c.Pokemon.Level);

    private static string TextoForca(CandidatoTime c, double maxima)
    {
        if (maxima <= 0)
            return "";
        var antes = c.NivelProjetado is not null ? $"{ForcaRelativa(c.ForcaAtual, maxima)} → " : "";
        return antes + ForcaRelativa(c.Forca, maxima);
    }

    private static string? TextoForaDaEquipe(ResultadoTimeElementos r, Func<int?, string> nomeEspecie)
    {
        var fora = r.Sugerido.Where(c => c.Local == LocalPokemon.Guardado).Select(c => NomeOuEspecie(c.Pokemon, nomeEspecie)).ToList();
        return fora.Count > 0 ? $"No depot/coleção: {string.Join(" · ", fora)}" : null;
    }

    private static string NomeOuEspecie(PokemonJogador p, Func<int?, string> nomeEspecie) => p.Nome ?? p.Nick ?? nomeEspecie(p.SpeciesId);

    private static string? TextoTreinar(ResultadoTimeElementos r, Func<int?, string> nomeEspecie)
    {
        var treinar = r.Sugerido.Where(c => c.NivelProjetado is not null).ToList();
        return r.NivelAlvo is double alvo && treinar.Count > 0
            ? $"Treinar até o nv {Formatar.Numero(alvo)}: {string.Join(" · ", treinar.Select(c => $"{NomeOuEspecie(c.Pokemon, nomeEspecie)} (faltam {Formatar.Curto(c.XpFaltando)} XP)"))}"
            : null;
    }

    public static VistaElementos? Elementos(ResultadoTimeElementos? r, Func<int?, string>? nomeEspecie = null)
    {
        if (r is null)
            return null;
        var nome = nomeEspecie ?? (id => id is int n ? $"#{n}" : "?");
        var semNinguem = r.Cobertura.Where(c => c.Melhor is null).Select(c => c.Tipo).ToList();
        var tiposCaptura = r.CapturasPorTipo.Where(kv => kv.Value.Count > 0).Select(kv => kv.Key).ToList();
        return new VistaElementos(
            $"Time sugerido ({r.Sugerido.Count} de {Analise.TimeElementos.TamanhoEquipe})",
            r.Sugerido.Select(c => new LinhaSugeridoVista(NomeCandidato(c, r.ForcaMaxima, nome), string.Join(" ", c.Cobre), NomeOuEspecie(c.Pokemon, nome), TextoNivel(c), TextoForca(c, r.ForcaMaxima))).ToList(),
            r.Sugerido.Count == 0 ? "Nenhum pokémon seu tem golpe super efetivo contra algum elemento." : null,
            r.DescobertosNoSugerido.Count > 0 ? $"Fica sem cobertura: {string.Join(" ", r.DescobertosNoSugerido)}" : null,
            r.DescobertosNoSugerido.Count == 0 && r.Sugerido.Count > 0 && r.Tipos.Count > 0 ? $"Esse time cobre todos os {Formatar.Numero(r.Tipos.Count)} elementos." : null,
            r.Cobertura.Select(c => new LinhaCoberturaVista(
                c.Tipo,
                c.Melhor is null ? "sem cobertura" : NomeCandidato(c.Melhor, r.ForcaMaxima, nome),
                Formatar.Numero(c.Opcoes),
                c.Melhor is null)).ToList(),
            tiposCaptura.Count > 0
                ? $"Espécies das hunts liberadas que batem forte nos elementos que faltam{(semNinguem.Count > 0 ? "" : " no time sugerido")}. Quanto mais elementos uma cobre, antes ela aparece; no empate, a da hunt de nível mais alto."
                : null,
            tiposCaptura.Select(t => new LinhaCapturaVista(
                t,
                string.Join(" · ", r.CapturasPorTipo[t].Select(c =>
                    $"{nome(c.SpeciesId)} em {c.Hunt.Nome} (nv {Formatar.Numero(c.Hunt.Nivel)}){(c.Cobre.Count > 1 ? $" · cobre {Formatar.Numero(c.Cobre.Count)}" : "")}")))).ToList(),
            TextoTreinar(r, nome),
            r.NivelAlvo is double alvo ? Formatar.Numero(alvo) : null,
            TextoForaDaEquipe(r, nome));
    }
}
