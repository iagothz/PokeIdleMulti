using System.Globalization;
using PokeIdleDeck.Painel.Dominio;

namespace PokeIdleDeck.Painel.Apresentacao;

public enum TomLive
{
    Normal,
    Apagado,
    Bom,
    Aviso,
    Ruim,
}

public enum AcaoVaga
{
    Abrir,
    Fechar,
}

public sealed record CelulaLive(string Texto, TomLive Tom);

public sealed record EtiquetaLive(string Texto, TomLive Tom);

public sealed record LinhaBonusLive(string Nome, IReadOnlyList<CelulaLive> Celulas);

public sealed record LinhaCanalLive(string Canal, string Nome)
{
    public bool Aberta { get; init; }
    public Uri? Foto { get; init; }
    public required string Estado { get; init; }
    public TomLive TomEstado { get; init; }
    public required string Saldo { get; init; }
    public TomLive TomSaldo { get; init; }
    public double? Progresso { get; init; }
    public string? Ganho { get; init; }
    public IReadOnlyList<EtiquetaLive> Etiquetas { get; init; } = [];
    public required string TextoResgatar { get; init; }
    public bool PodeResgatar { get; init; }
    public AcaoVaga Vaga { get; init; }
    public bool PodeMudarVaga { get; init; }
    public bool PodeMostrarPontos { get; init; }
}

public sealed record VistaSiteLives(SiteLive Site, string Titulo, string? Problema, string? Vazio, IReadOnlyList<LinhaCanalLive> Linhas);

public sealed record VistaLives(
    string? Aviso,
    IReadOnlyList<LinhaBonusLive> Bonus,
    string? AvisoBonus,
    IReadOnlyList<VistaSiteLives> Sites,
    IReadOnlyList<string> Resgates,
    string? Mensagem)
{
    public const string TituloBonus = "Bônus no jogo";
    public const string TituloResgate = "Resgate automático";
    public const string TituloResgates = "Últimos resgates";
    public const string TextoLigar = "Lives nesta conta";
    public const string TextoGuarda = "Guarda do bônus nesta conta";
    public const string TextoBau = "Pegar o baú da Twitch (todas as contas)";
    public const string TextoSoNoAr = "Só no ar";
    public const string TextoRegistro = "Registro…";
    public const string TextoLote = "Resgate em lote…";
    public const string TextoConfig = "Config…";
    public const string DicaPacote = "O Deck resgata o pacote mais barato liberado no canal. O preço por hora é o mesmo em todos.";
    public const string TituloConfirmar = "Resgatar agora";
    public const string VerboConfirmar = "Resgatar";
    public const string TextoSemJogo = "O jogo ainda não informou os bônus desta conta.";
    public const string TextoDesligada = "As lives estão desligadas nesta conta. Ligue a chave acima para juntar pontos.";
    public const string TextoContaDesligada = "Conta desligada no Deck: as lives voltam quando ela ligar.";
    public const string TextoSemCanais = "Nenhum canal na lista. Adicione em Config…";
    public const string TextoNenhumNoAr = "Nenhum canal no ar agora.";
    public const string TextoSemResgates = "Nenhum resgate registrado nos últimos dias.";
    private const int AvisoSegundos = 30 * 60;
    private const int QuantosResgates = 5;

    public static readonly IReadOnlyList<(BonusLive? Bonus, string Texto)> OpcoesBonus =
    [
        (null, "Nenhum"),
        (BonusLive.Xp, "XP"),
        (BonusLive.Captura, "Captura"),
        (BonusLive.Shiny, "Shiny"),
    ];

    private static readonly BonusLive[] TodosOsBonus = [BonusLive.Xp, BonusLive.Captura, BonusLive.Shiny];

    public static VistaLives Montar(MomentoLives m, bool soNoAr) => new(
        m.ContaParada ? TextoContaDesligada : m.Ligada ? null : TextoDesligada,
        TodosOsBonus.Select(b => new LinhaBonusLive(ResgateManual.Nome(b), m.Sites.Select(s => Restante(s, b)).ToList())).ToList(),
        m.Sites.Any(s => s.Vinculado is not null) ? null : TextoSemJogo,
        m.Sites.Select(s => DoSite(m, s, soNoAr)).ToList(),
        m.Resgates.Count > 0 ? m.Resgates : [TextoSemResgates],
        m.Mensagem);

    public static IReadOnlyList<string> UltimosResgates(IReadOnlyList<string> registro) =>
        registro.Where(l => l.Contains(": resgatou ", StringComparison.Ordinal)).TakeLast(QuantosResgates).Reverse().Select(SemConta).ToList();

    public string Textos() => string.Join("\n", Pedacos().Where(p => !string.IsNullOrEmpty(p)));

    private IEnumerable<string?> Pedacos()
    {
        yield return Aviso;
        yield return Mensagem;
        yield return AvisoBonus;
        foreach (var b in Bonus)
            yield return b.Nome + ": " + string.Join(" · ", b.Celulas.Select(c => c.Texto));
        foreach (var s in Sites)
        {
            yield return s.Titulo;
            yield return s.Problema;
            yield return s.Vazio;
            foreach (var l in s.Linhas)
                yield return string.Join(" | ", new[] { l.Nome, l.Estado, l.Saldo, l.Ganho, string.Join(", ", l.Etiquetas.Select(e => e.Texto)), l.TextoResgatar }.Where(t => !string.IsNullOrEmpty(t)));
        }
        foreach (var r in Resgates)
            yield return r;
    }

    private static string SemConta(string linha)
    {
        foreach (var site in Enum.GetNames<SiteLive>())
        {
            var i = linha.IndexOf($" · {site} · ", StringComparison.Ordinal);
            if (i >= 0 && linha.Length >= 14)
                return $"{linha[..5]} {linha[9..14]}{linha[i..]}";
        }
        return linha;
    }

    private static CelulaLive Restante(SiteLives s, BonusLive bonus)
    {
        if (s.Vinculado is null)
            return new("—", TomLive.Apagado);
        if (s.Vinculado == false)
            return new("não vinculada", TomLive.Ruim);
        var segundos = s.Restam?.GetValueOrDefault(bonus) ?? 0;
        return segundos <= 0 ? new("sem bônus", TomLive.Apagado) : new(Tempo(segundos), segundos < AvisoSegundos ? TomLive.Aviso : TomLive.Bom);
    }

    private static string Tempo(int segundos) =>
        segundos >= 3600 ? $"{segundos / 3600} h {(segundos % 3600 / 60).ToString("00", CultureInfo.InvariantCulture)} min" : $"{Math.Max(1, segundos / 60)} min";

    private static VistaSiteLives DoSite(MomentoLives m, SiteLives s, bool soNoAr)
    {
        var linhas = s.Canais.Where(c => !soNoAr || c.Aberta || c.NoAr != false).OrderBy(Grupo).Select(c => Linha(m, s, c)).ToList();
        var titulo = $"{s.Site} · {s.Canais.Count(c => c.Aberta)} de {s.Vagas} {(s.Vagas == 1 ? "vaga" : "vagas")} · {s.Canais.Count(c => c.NoAr == true)} no ar";
        var vazio = linhas.Count > 0 ? null : s.Canais.Count == 0 ? TextoSemCanais : TextoNenhumNoAr;
        return new(s.Site, titulo, s.Problema, vazio, linhas);
    }

    private static int Grupo(CanalLive c) => c.Aberta ? 0 : c.NoAr switch { true => 1, null => 2, false => 3 };

    private static LinhaCanalLive Linha(MomentoLives m, SiteLives s, CanalLive c)
    {
        var (saldo, tomSaldo) = TextoDoSaldo(c.Saldo);
        var impedimento = m.ContaParada ? "conta desligada" : Impedimento(s, c);
        return new LinhaCanalLive(c.Canal, c.Nome ?? c.Canal)
        {
            Aberta = c.Aberta,
            Foto = c.Foto,
            Estado = Estado(m, c),
            TomEstado = c.Aberta ? TomLive.Bom : c.NoAr == true && !c.FechadaPorVoce ? TomLive.Normal : TomLive.Apagado,
            Saldo = saldo,
            TomSaldo = tomSaldo,
            Progresso = c.Saldo is { Pontos: int pontos, Custo: int custo and > 0 } ? Math.Clamp((double)pontos / custo, 0, 1) : null,
            Ganho = c.GanhoHora > 0 ? $"+{ResgateManual.Numero(c.GanhoHora)}/h" : null,
            Etiquetas = Etiquetas(s, c).ToList(),
            PodeResgatar = impedimento is null,
            TextoResgatar = impedimento is not null ? $"Resgatar agora ({impedimento})"
                : c.Saldo is { Horas: int horas } ? $"Resgatar agora ({horas} h por {ResgateManual.Numero(c.Saldo.Custo!.Value)})"
                : $"Resgatar agora (por {ResgateManual.Numero(c.Saldo!.Custo!.Value)})",
            Vaga = c.Aberta ? AcaoVaga.Fechar : AcaoVaga.Abrir,
            PodeMudarVaga = c.Aberta || c.FechadaPorVoce,
            PodeMostrarPontos = c.Aberta,
        };
    }

    private static string? Impedimento(SiteLives s, CanalLive c)
    {
        if (s.Bonus is null)
            return $"escolha o bônus da {s.Site}";
        if (c.Resgatando)
            return "resgatando…";
        if (s.Vinculado == false)
            return $"{s.Site} não vinculada no jogo";
        if (c.Saldo is not { Pontos: int pontos })
            return "saldo não lido";
        if (c.Saldo.Custo is not (int custo and > 0))
            return "canal sem o bônus";
        if (c.Saldo.Pausado)
            return "pausado no canal";
        return pontos < custo ? $"faltam {ResgateManual.Numero(custo - pontos)} pontos" : null;
    }

    private static string Estado(MomentoLives m, CanalLive c)
    {
        if (c.FechadaPorVoce && !c.Aberta)
            return "fechada por você";
        var assistindo = c.Espectadores is int n ? $"{ResgateManual.Numero(n)} assistindo" : null;
        if (c.Aberta)
            return assistindo ?? "aberta";
        return c.NoAr switch
        {
            true when m.Ligada => (c.Espectadores is int publico ? ResgateManual.Numero(publico) : "no ar") + " · sem vaga",
            true => assistindo ?? "no ar",
            false => "offline",
            null => "sem resposta do site",
        };
    }

    private static (string Texto, TomLive Tom) TextoDoSaldo(SaldoCanal? s)
    {
        if (s is null)
            return ("saldo ainda não lido", TomLive.Apagado);
        if (s.Pontos is not int pontos)
            return (s.Problema ?? LeituraLives.RespostaEstranha, TomLive.Aviso);
        if (s.Custo is not int custo)
            return ($"{ResgateManual.Numero(pontos)} pontos", TomLive.Normal);
        var pacote = s.Horas is int horas ? $" ({horas} h)" : "";
        return ($"{ResgateManual.Numero(pontos)} / {ResgateManual.Numero(custo)}{pacote}", pontos >= custo ? TomLive.Bom : TomLive.Normal);
    }

    private static IEnumerable<EtiquetaLive> Etiquetas(SiteLives s, CanalLive c)
    {
        if (c is { Aberta: true, SemRenderMin: int minutos })
            yield return new($"sem render há {minutos} min", TomLive.Aviso);
        if (c.Saldo?.Oferta == OfertaBonus.SemPokeIdle)
            yield return new("sem bônus do PokeIdle", TomLive.Aviso);
        else if (c.Saldo?.Oferta == OfertaBonus.SemEste && s.Bonus is BonusLive bonus)
            yield return new($"sem bônus de {ResgateManual.Nome(bonus)}", TomLive.Aviso);
        if (c.Saldo is { Pausado: true, Custo: not null })
            yield return new("pausado", TomLive.Apagado);
    }
}
