using System.Globalization;
using System.Text.RegularExpressions;
using PokeIdleDeck.Painel.Analise;
using PokeIdleDeck.Painel.Dominio;
using PokeIdleDeck.Painel.Mercado;

namespace PokeIdleDeck.Painel.Apresentacao;

public enum CampoMercado
{
    MargemMinima,
    DiasAnuncio,
    PrecoMin,
    PrecoMax,
    AmostrasMinimas,
    DiasVendas,
    PaginasMax,
    MargemCompra,
    PrecoMaxCompra,
    GastoMaxDia,
    ReservaGold,
}

public sealed record LinhaOportunidadeVista(string Id, IReadOnlyList<string> Celulas, double MargemPct, double Preco = 0, string Confirmacao = "", string FonteCurta = "");

public sealed record VistaMercado(
    string? Vazio,
    bool Varrendo,
    string Botao,
    string Progresso,
    string? AvisoRmt,
    string? Aviso,
    string? Instrucao,
    string? Totais,
    IReadOnlyList<LinhaOportunidadeVista> Oportunidades,
    string? SemOportunidades,
    IReadOnlyList<string> Sumidos,
    string? TextoCompra = null,
    string? MensagemCompra = null,
    IReadOnlyList<string>? UltimasCompras = null,
    bool PodeComprar = false)
{
    public const int MaxLinhasCompras = 10;
    public const string TituloCompra = "Compra automática";
    public const string TituloCompras = "Últimas compras do Deck";
    public const string TextoChaveCompra = "Comprar sozinho as oportunidades";
    public const string TextoAjudaCompra = "Só no modo Automático, só pokémon à venda por Coins, um de cada vez. O Deck confere o anúncio antes e espera o sorteio. Deixar um limite vazio impede a compra. O gasto conta as últimas 24 h, com as compras do botão Comprar; esse botão só exige Coins suficientes.";
    public const string TextoComprar = "Comprar";
    public const string TituloConfirmarCompra = "Comprar no Mercado";
    public const string TituloConfirmarChave = "Compra automática";
    public const string VerboConfirmarChave = "Ligar a compra";
    public const string TextoConfirmarChave = "No modo Automático o Deck vai gastar Coins de verdade nas oportunidades que couberem nos seus limites. O valor justo é uma estimativa e a compra não tem volta.";

    public IReadOnlyList<string> Compras => UltimasCompras ?? [];

    public const int MaxLinhasOportunidades = 100;
    public const string TextoVarrer = "Varrer";
    public const string TextoParar = "Parar";
    public const string TextoAvisoRmt = "Não use o RMT do jogo durante a varredura: as páginas se misturam.";
    public const string TextoInstrucao = "Clique em Varrer para ler os anúncios em ouro do Mercado da Comunidade e os preços das vendas recentes. Varrer não compra nada; anunciar continua no jogo, pela sua mão.";
    public const string TextoSemOportunidades = "Nenhum anúncio com margem acima do mínimo nos dados atuais.";
    public const string TituloSumidos = "Sumidos nas últimas 24 h";
    public static readonly IReadOnlyList<string> Colunas = ["Espécie", "Nv", "Nota", "IV", "Refino", "Preço", "Justo", "Fonte", "Margem", "%"];

    public static readonly IReadOnlyList<(CampoMercado Campo, string Rotulo)> Campos =
    [
        (CampoMercado.MargemMinima, "Margem mínima (%)"),
        (CampoMercado.DiasAnuncio, "Dias de anúncio"),
        (CampoMercado.PrecoMin, "Preço mín"),
        (CampoMercado.PrecoMax, "Preço máx"),
        (CampoMercado.AmostrasMinimas, "Amostras mínimas"),
        (CampoMercado.DiasVendas, "Dias de vendas"),
        (CampoMercado.PaginasMax, "Páginas por varredura"),
    ];

    public static readonly IReadOnlyList<(CampoMercado Campo, string Rotulo)> CamposCompra =
    [
        (CampoMercado.MargemCompra, "Margem mínima (%)"),
        (CampoMercado.PrecoMaxCompra, "Preço máximo por compra"),
        (CampoMercado.GastoMaxDia, "Gasto máximo por dia"),
        (CampoMercado.ReservaGold, "Reserva de Coins"),
    ];

    private static readonly CultureInfo Pt = CultureInfo.GetCultureInfo("pt-BR");

    public IEnumerable<string> Textos()
    {
        if (Vazio is not null)
        {
            yield return Vazio;
            yield break;
        }
        foreach (var t in new[] { Botao, Progresso, AvisoRmt, Aviso, Instrucao, Totais, SemOportunidades })
            if (!string.IsNullOrEmpty(t))
                yield return t;
        foreach (var o in Oportunidades)
            yield return string.Join(" ", o.Celulas);
        foreach (var t in new[] { TextoCompra, MensagemCompra })
            if (!string.IsNullOrEmpty(t))
                yield return t;
        foreach (var c in Compras)
            yield return c;
        if (Sumidos.Count > 0)
        {
            yield return TituloSumidos;
            foreach (var s in Sumidos)
                yield return s;
        }
    }

    public static string TextoFonteCurto(EstimativaPreco p) => p.Teto is not null
        ? "menor anúncio"
        : $"{p.Fonte switch { FontePreco.VendasEstrito => "vendas", FontePreco.VendasGrupo => "grupo", _ => "anúncios" }} · {Formatar.Numero(p.Amostras)}";

    public static string TextoFonte(EstimativaPreco p)
    {
        var partes = new List<string>
        {
            p.Fonte switch
            {
                FontePreco.VendasEstrito => "vendas",
                FontePreco.VendasGrupo => "vendas (grupo)",
                _ => "anúncios",
            },
            $"{Formatar.Numero(p.Amostras)} {(p.Amostras == 1 ? "amostra" : "amostras")}",
        };
        var sem = p.SemCriterios.SelectMany(c => c switch
        {
            CriterioComparavel.Refino => new[] { "refino" },
            CriterioComparavel.Iv => new[] { "IV" },
            _ => [],
        }).ToList();
        if (sem.Count > 0)
            partes.Add($"sem {string.Join('/', sem)}");
        if (p.Teto is not null)
            partes.Add("limitado pelo anúncio mais barato");
        return string.Join(" · ", partes);
    }

    public static string NomeFicha(FichaMercado f)
    {
        var marcas = string.Join(' ', new[] { f.Shiny ? "✨" : "", f.P5 ? "P5" : "" }.Where(m => m.Length > 0));
        return marcas.Length > 0 ? $"{f.Nome} {marcas}" : f.Nome;
    }

    private static string MotivoFim(string motivo) => motivo switch
    {
        "concluída" => "concluída",
        "parada" => "interrompida",
        "tempo limite" => "encerrada: o jogo parou de responder",
        "respostas fora do esperado" => "encerrada: respostas do Mercado fora do esperado (RMT em uso?)",
        _ => motivo,
    };

    public static string TextoProgresso(ProgressoVarredura p) => p.Fase switch
    {
        FaseVarredura.Anuncios => $"Lendo anúncios: página {Formatar.Numero(p.Pagina + 1)} · {Formatar.Numero(p.Anuncios)} anúncios",
        FaseVarredura.Vendas => $"Lendo preços: espécie {Formatar.Numero(p.Pagina + 1)} de {Formatar.Numero(p.Especies)} · {Formatar.Numero(p.Vendas)} vendas novas",
        _ => p.MotivoFim is { } m ? $"Última varredura {MotivoFim(m)}." : "",
    };

    private static string Hora(long ms, TimeZoneInfo fuso) =>
        TimeZoneInfo.ConvertTime(DateTimeOffset.FromUnixTimeMilliseconds(ms), fuso).ToString("dd/MM HH:mm", Pt);

    public static VistaMercado Montar(ModeloMercado? m, TimeZoneInfo fuso)
    {
        if (m is null)
            return new VistaMercado(ServicoMercado.AvisoSemNick, false, TextoVarrer, "", null, null, null, null, [], null, []);
        var varrendo = m.Progresso.Fase != FaseVarredura.Parada;
        var semDados = m.Totais.AnunciosAtivos == 0 && m.Oportunidades.Count == 0;
        var progresso = TextoProgresso(m.Progresso) + (varrendo && m.Progresso.Pausada ? " · pausada (Torre ou jogo sem conexão)" : "");
        var linhas = semDados
            ? []
            : m.Oportunidades.Take(MaxLinhasOportunidades).Select(o =>
            {
                var a = o.Anuncio;
                return new LinhaOportunidadeVista(a.Id,
                [
                    NomeFicha(a),
                    Formatar.Numero(a.Nivel),
                    Formatar.Fracao(a.Nota),
                    Formatar.Numero(a.IvTotal),
                    a.Refino is double r ? $"+{Formatar.Numero(r)}" : Formatar.Vazio,
                    Formatar.Curto(a.Preco),
                    Formatar.Curto(o.Preco.Valor),
                    TextoFonte(o.Preco),
                    Formatar.Curto(o.Margem),
                    $"{Formatar.Numero(o.MargemPct)}%",
                ], o.MargemPct, a.Preco, TextoConfirmacao(o), TextoFonteCurto(o.Preco));
            }).ToList();
        var sumidos = m.Sumidos.Select(a =>
            $"{NomeFicha(a)} Nv {Formatar.Numero(a.Nivel)} · {Formatar.Curto(a.Preco)}" + (a.SumiuEm is long s ? $" · {Hora(s, fuso)}" : "")).ToList();
        return new VistaMercado(
            null,
            varrendo,
            varrendo ? TextoParar : TextoVarrer,
            progresso,
            varrendo ? TextoAvisoRmt : null,
            m.Aviso,
            semDados ? TextoInstrucao : null,
            semDados ? null : $"{Formatar.Numero(m.Totais.AnunciosAtivos)} anúncios ativos · {Formatar.Numero(m.Totais.Vendas)} vendas recentes"
                + (m.UltimaVarreduraEm is long u ? $" · varrido em {Hora(u, fuso)}" : ""),
            linhas,
            !semDados && linhas.Count == 0 ? TextoSemOportunidades : null,
            sumidos,
            m.Compra?.Texto,
            m.Compra?.Mensagem,
            (m.Compra?.Compras ?? []).Take(MaxLinhasCompras).Select(c => LinhaCompra(c, fuso)).ToList(),
            m.Compra is { Ocupada: false });
    }

    private static string TextoConfirmacao(Oportunidade o)
    {
        var a = o.Anuncio;
        return $"Comprar {NomeFicha(a)}, nível {Formatar.Numero(a.Nivel)}, por {a.Preco.ToString("N0", Pt)} Coins?\n\n"
            + $"Margem estimada: {Formatar.Curto(o.Margem)} ({Formatar.Numero(o.MargemPct)}%), com valor justo de {Formatar.Curto(o.Preco.Valor)} ({TextoFonte(o.Preco)}).\n\n"
            + "O jogo pode sortear o anúncio entre os interessados. A compra não tem volta.";
    }

    private static string LinhaCompra(CompraRegistrada c, TimeZoneInfo fuso)
    {
        var situacao = c.Situacao switch
        {
            SituacaoCompra.Comprada => "comprado",
            SituacaoCompra.NaoComprada => "não comprado",
            _ => "conferindo",
        };
        return $"{Hora(c.Em, fuso)} · {c.Nome} Nv {Formatar.Numero(c.Nivel)} · {Formatar.Curto(c.Preco)} · {situacao}{(c.Automatica ? " · automática" : "")}";
    }

    public static string ValorCampo(PreferenciasMercado p, CampoMercado campo) => campo switch
    {
        CampoMercado.MargemMinima => p.MargemMinimaPct.ToString(CultureInfo.InvariantCulture),
        CampoMercado.DiasAnuncio => p.DiasAnuncio.ToString(CultureInfo.InvariantCulture),
        CampoMercado.PrecoMin => p.PrecoMin?.ToString(CultureInfo.InvariantCulture) ?? "",
        CampoMercado.PrecoMax => p.PrecoMax?.ToString(CultureInfo.InvariantCulture) ?? "",
        CampoMercado.AmostrasMinimas => p.AmostrasMinimas.ToString(CultureInfo.InvariantCulture),
        CampoMercado.DiasVendas => p.DiasVendas.ToString(CultureInfo.InvariantCulture),
        CampoMercado.MargemCompra => p.MargemCompraPct.ToString(CultureInfo.InvariantCulture),
        CampoMercado.PrecoMaxCompra => p.PrecoMaxCompra?.ToString(CultureInfo.InvariantCulture) ?? "",
        CampoMercado.GastoMaxDia => p.GastoMaxDia?.ToString(CultureInfo.InvariantCulture) ?? "",
        CampoMercado.ReservaGold => p.ReservaGold?.ToString(CultureInfo.InvariantCulture) ?? "",
        _ => p.PaginasMax.ToString(CultureInfo.InvariantCulture),
    };

    private static double? Numero(string texto) =>
        double.TryParse(texto.Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var n) && double.IsFinite(n) ? n : null;

    private static int Inteiro(string texto, int padrao) =>
        Numero(texto) is double n && Math.Floor(n) > 0 ? (int)Math.Min(int.MaxValue, Math.Floor(n)) : padrao;

    private static readonly Regex ComMilhares = new(@"^\d{1,3}([.,\s]\d{3})+$", RegexOptions.CultureInvariant);

    private static long? PrecoOuNulo(string texto, double minimo = 1)
    {
        var limpo = texto.Trim();
        if (ComMilhares.IsMatch(limpo))
            limpo = string.Concat(limpo.Where(char.IsAsciiDigit));
        return limpo.Length > 0 && Numero(limpo) is double n && n >= minimo ? (long)Math.Min(PreferenciasMercado.PrecoMaximo, Math.Floor(n)) : null;
    }

    public static PreferenciasMercado AplicarCampo(PreferenciasMercado p, CampoMercado campo, string texto)
    {
        var novo = campo switch
        {
            CampoMercado.MargemMinima => p with { MargemMinimaPct = Math.Max(0, Numero(texto) ?? 0) },
            CampoMercado.DiasAnuncio => p with { DiasAnuncio = Inteiro(texto, p.DiasAnuncio) },
            CampoMercado.PrecoMin => p with { PrecoMin = PrecoOuNulo(texto) },
            CampoMercado.PrecoMax => p with { PrecoMax = PrecoOuNulo(texto) },
            CampoMercado.AmostrasMinimas => p with { AmostrasMinimas = Inteiro(texto, p.AmostrasMinimas) },
            CampoMercado.DiasVendas => p with { DiasVendas = Inteiro(texto, p.DiasVendas) },
            CampoMercado.MargemCompra => p with { MargemCompraPct = Numero(texto) is double m && m >= 1 ? m : p.MargemCompraPct },
            CampoMercado.PrecoMaxCompra => p with { PrecoMaxCompra = PrecoOuNulo(texto) },
            CampoMercado.GastoMaxDia => p with { GastoMaxDia = PrecoOuNulo(texto) },
            CampoMercado.ReservaGold => p with { ReservaGold = PrecoOuNulo(texto, 0) },
            _ => p with { PaginasMax = Inteiro(texto, p.PaginasMax) },
        };
        return PreferenciasMercado.Ler(System.Text.Json.JsonSerializer.SerializeToNode(novo, JsonMercado.Opcoes));
    }
}
