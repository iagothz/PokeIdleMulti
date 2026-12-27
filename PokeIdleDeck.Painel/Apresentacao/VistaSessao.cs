using System.Text;
using PokeIdleDeck.Painel.Analise;
using PokeIdleDeck.Painel.Automacao;
using PokeIdleDeck.Painel.Conta;
using PokeIdleDeck.Painel.Dominio;

namespace PokeIdleDeck.Painel.Apresentacao;

public sealed record ItemFaixa(string Rotulo, string Valor);

public sealed record Kpi(string Rotulo, string Valor, double? Nota, string Detalhe, string? Dica = null);

public sealed record KpiMeta(string Valor, string Placeholder, int? Salvo, bool Proximo);

public sealed record Metrica(string Rotulo, string Valor, double? Nota = null, string? Dica = null);

public sealed record Alerta(string Texto, bool Aviso);

public sealed record ParteTempo(string Rotulo, double Fracao, string Pct, string Por);

public sealed record LinhaMeta(string Alvo, string Feito, string Faltam, string NoRitmo);

public sealed record LinhaConsumido(string Nome, string Qtd, string Custo);

public sealed record LinhaAutonomiaVista(string Item, string Estoque, string UsoH, string AcabaEm, double? Nota, bool Total);

public sealed record LinhaDrop(string Nome, string Qtd, string ACada);

public sealed record VistaSessao(
    string? Vazio,
    string? Hunt,
    string? Resumo,
    string? Sazonal,
    string? Farm,
    IReadOnlyList<Alerta> Alertas,
    IReadOnlyList<Kpi> Kpis,
    KpiMeta? Meta,
    IReadOnlyList<Metrica> Grade,
    IReadOnlyList<ParteTempo> Tempo,
    string? Golpes,
    IReadOnlyList<LinhaMeta> Metas,
    (string Rotulo, bool Perigo)? Tipo,
    IReadOnlyList<LinhaConsumido> Consumidos,
    string? AutonomiaResumo,
    bool AutonomiaAviso,
    IReadOnlyList<LinhaAutonomiaVista> Autonomia,
    IReadOnlyList<LinhaDrop> Drops,
    string? DicaDoTipo = null)
{
    public const string TextoVazio = "Nenhuma hunt ativa. Entre numa hunt para começar a medir.";
    public const string TextoMedindoConsumo = "Medindo o consumo: precisa de 5 min ativos e 3 usos.";
    public const string TextoSemConsumiveis = "Nenhum consumível usado nesta sessão.";
    public const string TextoDropsMercado = "Desde 15/10/2026 o NPC não compra esses itens: só valem no Mercado da comunidade.";
    private const string Medindo = "medindo…";
    private const double AutonomiaCurtaMs = 15 * 60_000;

    public static IReadOnlyList<ItemFaixa> Faixa(ModeloConta? m)
    {
        var s = m?.Sessao;
        var r = m?.Resumo;
        string Taxa(Func<string> v) => s is null ? Formatar.Vazio : r!.Medindo ? Medindo : v();
        var meta = r?.Meta;
        var itens = new List<ItemFaixa>
        {
            new("XP/h", Taxa(() => Formatar.Curto(s!.Taxas.XpPokemonH))),
            new("Lucro/h", Taxa(() => Formatar.ComSinal(s!.Taxas.LucroRealH))),
            new("Autonomia", r?.AutonomiaMs is double a ? $"~{Formatar.Duracao(a)}" : Formatar.Vazio),
            new(meta is null ? "Meta" : $"nv {Formatar.Numero(meta.Nivel)}", meta?.MsAte is double ms ? $"~{Formatar.Duracao(ms)}" : Formatar.Vazio),
        };
        if (m?.Automacao is { } auto && auto.Modo != ModoAutomacao.Manual)
            itens.Add(new("Automação", auto.PausaAte is not null ? "Pausada" : auto.Modo == ModoAutomacao.Automatico ? "Ligada" : "Sugere"));
        if (VistaTopCatch.Cacando(m?.Automacao) is { } cacando)
            itens.Add(new("Top Catch", $"caçando {cacando}"));
        else if (r?.MelhorHunt is { Vale: true } melhor)
            itens.Add(new("Melhor hunt", $"{melhor.Melhor.Nome} {VistaHunts.TextoGanho(melhor.Ganho)}"));
        return itens;
    }

    public static string TextoAvisoSazonal(MudancaSazonal m, EfeitoSazonal? efeito, string? nomeAtivo)
    {
        var quem = nomeAtivo ?? "Seu ativo";
        var texto = efeito switch
        {
            EfeitoSazonal.Perdeu => $" {quem} ({m.De}) perdeu o bônus do dia: deixa de causar dano ×2 e de receber só ¼ do dano.",
            EfeitoSazonal.Ganhou => $" {quem} é {m.Para} e ganhou o bônus do dia: causa dano ×2 e recebe só ¼ do dano.",
            _ => "",
        };
        return $"O dia sazonal mudou de {m.De} para {m.Para}.{texto} Sem o Shield do Novato, selvagens {m.Para} também ficam mais fortes. O ranking passa a usar as sessões medidas em dia {m.Para} quando houver.";
    }

    private static string? TextoDicaDoTipo(ModeloSazonal? z)
    {
        if (z?.DoTipo is not { } d)
            return null;
        var p = d.Pokemon;
        var nome = p.Nome ?? p.Nick ?? $"Pokémon {p.Id.Texto}";
        return $"Hoje é dia {z.Tipo}: o seu {nome}"
            + (p.Level is double lv ? $" (nv {Formatar.Numero(lv)})" : "")
            + $" causa dano ×2 e recebe ¼ do dano. Melhor hunt para ele: {d.HuntNome}, com {Formatar.Curto(d.XpH)} XP/h"
            + (d.AtivoXpH is double xa ? $" (seu ativo faz {Formatar.Curto(xa)} na melhor hunt dele{(d.AtivoHuntNome is { } h ? $", {h}" : "")})" : "")
            + ".";
    }

    public static VistaSessao Montar(ModeloConta? m, long agora)
    {
        var sazonal = LinhaSazonal(m?.Sazonal, agora);
        var farm = LinhaFarm(m?.Farm);
        var s = m?.Sessao;
        if (s is null)
            return new VistaSessao(TextoVazio, null, null, sazonal, farm, [], [], null, [], [], null, [], null, [], null, false, [], [], TextoDicaDoTipo(m?.Sazonal));
        var limite = s.Autonomia.Limitante;
        var (tempo, golpes) = TempoDe(s);
        return new VistaSessao(
            null,
            s.HuntNome,
            $"{Formatar.Duracao(s.Taxas.MsAtivo)} ativo · {Formatar.Numero(s.Abates)} abates",
            sazonal,
            farm,
            AlertasDe(s),
            KpisDe(s),
            MetaKpi(m!.Meta),
            GradeDe(s),
            tempo,
            golpes,
            MetasDe(s),
            s.Tipo is { } t ? (RotuloTipo(t.Classificacao), t.Perigo) : null,
            s.Consumidos.Select(c => new LinhaConsumido(c.Nome, Formatar.Numero(c.Qtd), Formatar.Numero(c.Custo))).ToList(),
            s.Autonomia.Linhas.Count == 0 ? null : limite is null
                ? TextoMedindoConsumo
                : $"Dá para ficar ~{Formatar.Duracao(limite.MsRestante ?? 0)} no ritmo atual (acaba primeiro: {limite.Nome.ToLowerInvariant()}). Soma todas as poções e revives que o auto do jogo pode usar, contando por unidade.",
            limite?.MsRestante is double resta && resta < AutonomiaCurtaMs,
            s.Autonomia.Linhas.Concat(s.Autonomia.Totais).Select(LinhaAutonomiaDe).ToList(),
            s.Drops.Select(d => new LinhaDrop(d.Nome, Formatar.Numero(d.Qtd), d.ACadaAbates is double c ? $"{Formatar.Numero(Js.Round(c))} abates" : Formatar.Vazio)).ToList(),
            TextoDicaDoTipo(m.Sazonal));
    }

    public string Texto()
    {
        var sb = new StringBuilder();
        void Linha(string? t)
        {
            if (!string.IsNullOrEmpty(t))
                sb.AppendLine(t);
        }
        Linha(Vazio);
        Linha(Hunt is null ? null : $"{Hunt} {Resumo}");
        Linha(Sazonal);
        Linha(DicaDoTipo);
        Linha(Farm);
        foreach (var a in Alertas)
            Linha(a.Texto);
        foreach (var k in Kpis)
            Linha($"{k.Rotulo}: {k.Valor} ({k.Detalhe})");
        if (Meta is not null)
            Linha($"Meta do treinador: {Meta.Valor}");
        foreach (var g in Grade)
            Linha($"{g.Rotulo}: {g.Valor}");
        foreach (var c in Consumidos)
            Linha($"{c.Nome} {c.Qtd} {c.Custo}");
        Linha(AutonomiaResumo);
        foreach (var d in Drops)
            Linha($"{d.Nome} {d.Qtd} {d.ACada}");
        return sb.ToString();
    }

    private static string RotuloTipo(Classificacao c) => c switch
    {
        Classificacao.Vantagem => "vantagem",
        Classificacao.Neutro => "neutro",
        Classificacao.Desvantagem => "desvantagem",
        _ => "?",
    };

    private static string? LinhaSazonal(ModeloSazonal? z, long agora)
    {
        if (z is null)
            return null;
        var restante = z.Fim is long fim ? fim - agora : (long?)null;
        return $"Dia sazonal: {z.Tipo}"
            + (z.AtivoDoTipo ? " (seu ativo é do tipo: dano ×2 e recebe ÷4)" : "")
            + (restante > 0 ? $" · troca em {Formatar.Duracao(restante.Value)}" : "");
    }

    private static string? LinhaFarm(ModeloFarm? f)
    {
        if (f is null)
            return null;
        var bike = f.Bicicleta is Raridade r ? $"Bike {CasasBikes.Rotulo[r]} (passo {Formatar.Fracao(f.FatorBike)}× mais rápido)" : "A pé";
        var partes = new List<string>();
        if (f.Postos > 0)
            partes.Add($"{Formatar.Numero(f.Postos)} {(f.Postos == 1 ? "posto" : "postos")}");
        if (f.ComItem > 0)
            partes.Add($"{Formatar.Numero(f.ComItem)} com Exp. Share");
        return partes.Count == 0 ? bike : $"{bike} · XP Share: {string.Join(", ", partes)}, +{Formatar.Numero(Js.Round(f.PctXpShare * 100))}% do XP do ativo";
    }

    private static string NomeDe(PokemonJogador? p, string padrao) => p?.Nome ?? p?.Nick ?? padrao;

    private static IReadOnlyList<Alerta> AlertasDe(ModeloSessao s)
    {
        var nomeAtivo = NomeDe(s.Ativo, "seu pokémon ativo");
        var alertas = new List<Alerta>();
        if (s.Tipo is { Classificacao: Classificacao.Desvantagem } t)
            alertas.Add(new Alerta($"{nomeAtivo} está em desvantagem de tipo aqui (dano médio ×{Formatar.Fracao(t.Ofensiva)}).", true));
        if (s.Dano.Suficiente)
            alertas.Add(new Alerta(
                $"{Formatar.Numero(Js.Round(s.Dano.FracaoSuperEfetivos * 100))}% dos golpes recebidos foram super efetivos ({Formatar.Numero(s.Dano.Golpes)} golpes, dano médio {Formatar.Numero(Js.Round(s.Dano.DanoMedio))})."
                + (s.Dano.Perigo ? " Atenção às poções." : ""),
                s.Dano.Perigo));
        else if (s.Tipo?.Perigo == true)
            alertas.Add(new Alerta($"Os pokémon desta hunt acertam {nomeAtivo} com super efetivo; atenção às poções.", true));
        if (s.Sugestao is { } sug)
            alertas.Add(new Alerta($"Dica: {NomeDe(sug, "outro pokémon")} do seu time rende mais nesta hunt.", false));
        return alertas;
    }

    private static bool Comparavel(ModeloSessao s) => s.Taxas.MsAtivo >= ModeloConta.AmostraFaixaMs;

    private static NotaDinamica Dinamico(ModeloSessao s, double valor, Func<OutrasHunts, IReadOnlyList<double>> outras, Func<ValoresHunt, double> chave)
    {
        if (!Comparavel(s))
            return new NotaDinamica(valor < 0 ? 0 : 0.5, null, null);
        return Tons.NotaDinamica(valor, outras(s.Referencia.Outras), s.Referencia.Historico is { } h ? chave(h) : null);
    }

    public static string Explicar(NotaDinamica d)
    {
        var partes = new List<string>();
        if (d.Percentil is double p)
            partes.Add($"melhor que {Formatar.Numero(Js.Round(p * 100))}% das hunts");
        if (d.VsHistorico is double vs)
        {
            var pct = Js.Round(vs * 100);
            partes.Add($"{(pct > 0 ? "+" : "")}{Formatar.Numero(pct)}% vs sua média");
        }
        return string.Join(" · ", partes);
    }

    private static string Detalhe(NotaDinamica d, ModeloSessao s)
    {
        if (!Comparavel(s))
            return Medindo;
        var e = Explicar(d);
        return e.Length > 0 ? e : "sem outras hunts para comparar";
    }

    private static IReadOnlyList<Kpi> KpisDe(ModeloSessao s)
    {
        var t = s.Taxas;
        var lucro = Dinamico(s, t.LucroLiquidoH, o => o.Lucro, h => h.Lucro);
        var xp = Dinamico(s, t.XpPokemonH, o => o.Xp, h => h.Xp);
        var limite = s.Autonomia.Limitante;
        return
        [
            new("Lucro/h", Formatar.ComSinal(t.LucroRealH), t.LucroRealH < 0 ? 0 : lucro.Nota, Detalhe(lucro, s),
                $"Real (com vendas automáticas): {Formatar.Numero(t.LucroRealH)} · líquido como o jogo: {Formatar.Numero(t.LucroLiquidoH)}"),
            new("XP/h", Formatar.Curto(t.XpPokemonH), xp.Nota, Detalhe(xp, s), $"{Formatar.Numero(t.XpPokemonH)} XP de pokémon por hora"),
            new("Autonomia", limite?.MsRestante is double ms ? $"~{Formatar.Duracao(ms)}" : Formatar.Vazio,
                limite is null ? null : Tons.NotaAutonomia(limite.MsRestante), limite is null ? "medindo consumo" : $"acaba: {limite.Nome}"),
        ];
    }

    private static KpiMeta? MetaKpi(MetaResumo? meta) =>
        new(meta?.MsAte is double ms ? $"~{Formatar.Duracao(ms)}" : Formatar.Vazio, meta is null ? "nível" : meta.Nivel.ToString(System.Globalization.CultureInfo.InvariantCulture), meta is { Definida: true } ? meta.Nivel : null, meta is { Definida: false });

    private static IReadOnlyList<Metrica> GradeDe(ModeloSessao s)
    {
        var t = s.Taxas;
        var gold = Dinamico(s, t.GoldH, o => o.Gold, h => h.Gold);
        var abates = Dinamico(s, t.AbatesH, o => o.Abates, h => h.Abates);
        var tentativas = s.Capturas + s.Fugas;
        var grade = new List<Metrica>
        {
            new("Gold/h", Formatar.Curto(t.GoldH), gold.Nota, Explicar(gold)),
            new("Abates/min", Formatar.Fracao(t.AbatesMin), abates.Nota, Explicar(abates)),
            new("XP treinador/h", Formatar.Curto(t.XpTreinadorH)),
            new("Consumíveis/h", Formatar.Curto(t.CustoH)),
            new("Lucro líquido/h", Formatar.ComSinal(t.LucroLiquidoH), t.LucroLiquidoH < 0 ? 0 : 0.5),
            new("Vendas auto/h", Formatar.Curto(t.VendasAutoH), t.VendasAutoH > 0 ? 1 : 0.5),
            new("Lucro real/h", Formatar.ComSinal(t.LucroRealH), t.LucroRealH < 0 ? 0 : 0.5),
            new("Desmaios", Formatar.Numero(s.Desmaios), Tons.NotaContagem(s.Desmaios)),
            new("XP perdido", Formatar.Numero(s.XpPerdido), Tons.NotaContagem(s.XpPerdido)),
            new("Captura", tentativas > 0 ? $"{Formatar.Numero(Js.Round((double)s.Capturas / tentativas * 100))}%" : Formatar.Vazio),
        };
        if (s.Dano.Suficiente)
            grade.Add(new("Super efetivos recebidos", $"{Formatar.Numero(Js.Round(s.Dano.FracaoSuperEfetivos * 100))}%", Tons.NotaSuperEfetivos(s.Dano.FracaoSuperEfetivos)));
        return grade;
    }

    private static (IReadOnlyList<ParteTempo>, string?) TempoDe(ModeloSessao s)
    {
        var f = s.Fases;
        double total = f.LutaMs + f.DeslocamentoMs + f.EsperaMs;
        string? golpes = s.GolpesDados > 0
            ? $"{Formatar.Fracao((double)s.GolpesDados / Math.Max(1, s.Abates))} golpes por abate · dano médio {Formatar.Numero(Js.Round(s.DanoCausado / s.GolpesDados))}"
            : null;
        if (total <= 0)
            return ([], golpes);
        double abates = Math.Max(1, s.Abates);
        ParteTempo Parte(string rotulo, long ms, string por) => new(rotulo, ms / total, $"{Formatar.Numero(Js.Round(ms / total * 100))}%", por);
        return (
            [
                Parte("Lutando", f.LutaMs, $"{Formatar.Fracao(f.LutaMs / 1000.0 / abates)} s/abate"),
                Parte("Andando", f.DeslocamentoMs, $"{Formatar.Fracao(f.DeslocamentoMs / 1000.0 / abates)} s/abate"),
                Parte("Esperando onda", f.EsperaMs, f.Ondas > 0 ? $"{Formatar.Fracao(f.EsperaMs / 1000.0 / f.Ondas)} s/onda" : Formatar.Vazio),
            ],
            golpes);
    }

    private static IReadOnlyList<LinhaMeta> MetasDe(ModeloSessao s)
    {
        LinhaMeta Linha(string rotulo, PrevisaoNivel p) => new(
            rotulo + (p.NivelAlvo is double n ? $" nv {Formatar.Numero(n)}" : ""),
            $"{Formatar.Numero(Math.Floor(p.Progresso * 100))}%",
            Formatar.Numero(p.Faltam),
            p.MsAte is double ms ? $"~{Formatar.Duracao(ms)}" : Formatar.Vazio);
        var linhas = new List<LinhaMeta>();
        if (s.Metas.Treinador is { } t)
            linhas.Add(Linha("Treinador", t));
        if (s.Metas.Pokemon is { } p)
            linhas.Add(Linha(NomeDe(s.Ativo, "Pokémon ativo"), p));
        return linhas;
    }

    private static LinhaAutonomiaVista LinhaAutonomiaDe(LinhaAutonomia l) => new(
        l.Nome,
        Formatar.Numero(l.Estoque),
        l.Suficiente ? Formatar.Numero(Js.Round(l.PorHora)) : Formatar.Vazio,
        l.MsRestante is double ms ? Formatar.Duracao(ms) : "medindo",
        l.MsRestante is null ? null : l.Categoria == CategoriaConsumivel.Bola ? 0.5 : Tons.NotaAutonomia(l.MsRestante),
        l.Id == Analise.Autonomia.IdTotal);
}
