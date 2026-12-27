using System.Globalization;
using PokeIdleDeck.Painel.Conta;
using ArquivoBackup = PokeIdleDeck.Painel.Dominio.Backup;

namespace PokeIdleDeck.Painel.Apresentacao;

public sealed record LinhaDiagnostico(string Rotulo, string Valor);

public sealed record VistaOpcoes(
    string? Vazio,
    bool BackupAutomatico,
    string ExplicacaoBackup,
    string? MensagemBackup,
    string Importacao,
    IReadOnlyList<LinhaDiagnostico> Diagnostico)
{
    public const string TextoSemConta = "Aguardando o jogador entrar no jogo para abrir os dados da conta.";
    public const string TituloBackup = "Backup em arquivo";
    public const string TituloReconexao = "Reconexão";
    public const string TextoReconectar = "Reconectar sozinho (todas as contas)";
    public const string DicaReconectar = "Se o jogo cair, recarrega a conta após 90 s e tenta de novo em 1, 2, 5 e 10 min. Se a conta for aberta em outro aparelho, retoma uma vez depois de 5 min.";
    public const string TituloJanela = "Janela e avisos (todas as contas)";
    public const string TextoMinimizarBandeja = "Minimizar para a bandeja";
    public const string DicaMinimizarBandeja = "Ao minimizar, o Deck sai da barra de tarefas e fica no ícone ao lado do relógio; dois cliques nele abrem de novo. As contas continuam rodando. O X continua fechando o Deck.";
    public const string TextoAvisosWindows = "Avisos do Windows";
    public const string DicaAvisosWindows = "Avisa quando uma conta cai e não volta em 5 min, a automação recua para Recomendar, aparece oportunidade no Mercado, uma compra é feita, o Prey fica sem opção ou o Depot ou a Coleção está enchendo. No máximo um aviso de cada tipo por conta a cada 10 min.";
    public const string TextoAbrirDeck = "Abrir o Deck";
    public const string TextoFecharDeck = "Fechar o Deck";
    public const string TextoBackupAutomatico = "Backup automático";
    public const string TextoFazerBackup = "Fazer backup";
    public const string TextoImportarBackup = "Importar…";
    public const string TextoAbrirPastaBackup = "Abrir pasta";
    public const string TituloImportacao = "Dados da extensão PokeIdle Helper";
    public const string TextoReimportar = "Importar de novo";
    public const string TextoExplicacaoImportacao = "Na primeira vez que a conta entra, o Deck copia o histórico, os logs e o Mercado que a extensão guardava no navegador, e depois desliga a extensão nesta conta. Ela pode ser religada em Extensões.";
    public const string TituloHistorico = "Histórico";
    public const string TextoLimpar = "Limpar histórico";
    public const string TextoConfirmarLimpar = "Apagar todas as sessões salvas?";
    public const string TextoSimApagar = "Sim, apagar";
    public const string TextoCancelar = "Cancelar";
    public const string TituloDiagnostico = "Diagnóstico";
    public const string TextoAbrirLogs = "Abrir pasta de logs";

    private static readonly CultureInfo Pt = CultureInfo.GetCultureInfo("pt-BR");

    private static readonly IReadOnlyList<(string Loja, string Nome)> NomesLojas =
    [
        ("sessoes", "sessões"),
        ("logs", "logs"),
        ("meta", "valores"),
        ("anunciosMercado", "anúncios"),
        ("vendasMercado", "vendas"),
    ];

    public IEnumerable<string> Textos()
    {
        if (Vazio is not null)
            yield return Vazio;
        else
        {
            yield return TituloBackup;
            yield return TextoBackupAutomatico + (BackupAutomatico ? ": ligado" : ": desligado");
            yield return ExplicacaoBackup;
            if (MensagemBackup is not null)
                yield return MensagemBackup;
            yield return TituloImportacao;
            yield return Importacao;
            yield return TituloHistorico;
        }
        yield return TituloDiagnostico;
        foreach (var d in Diagnostico)
            yield return $"{d.Rotulo}: {d.Valor}";
    }

    public static string ExplicacaoDoBackup(string? nick, string raiz = "Downloads")
    {
        var pasta = ArquivoBackup.PastaDaConta(nick) ?? "<nick da conta>";
        var caminho = string.Join('\\', raiz.TrimEnd('\\'), ArquivoBackup.PastaRaiz, pasta, ArquivoBackup.NomeDaParte(0));
        return $"A cada 5 min e ao fechar cada sessão, grava todas as sessões em {caminho} (sobrescreve o anterior da mesma conta; cada conta tem a sua pasta). Desmarque para parar o backup automático; o botão continua funcionando. Importar mescla sem duplicar.";
    }

    private static string TextoImportacao(EstadoImportacaoExtensao? e, TimeZoneInfo fuso)
    {
        if (e is null || !e.Feita)
            return e?.Mensagem ?? "Ainda não importados.";
        var quando = e.Em is long em
            ? " em " + TimeZoneInfo.ConvertTime(DateTimeOffset.FromUnixTimeMilliseconds(em), fuso).ToString("dd/MM HH:mm", Pt)
            : "";
        var contagens = e.Contagens ?? new Dictionary<string, int>();
        if (contagens.Values.All(v => v == 0))
            return $"Conferido{quando}: a extensão não tinha dados nesta conta.";
        var partes = NomesLojas.Select(l => $"{Formatar.Numero(contagens.GetValueOrDefault(l.Loja))} {l.Nome}");
        var texto = $"Importados{quando}: {string.Join(" · ", partes)}.";
        return e.Mensagem is null ? texto : $"{texto} {e.Mensagem}";
    }

    public static VistaOpcoes Montar(string? nick, EstadoBackup? backup, EstadoImportacaoExtensao? importacao, int sessoesSalvas, DiagnosticoConta? diag, string versao, TimeZoneInfo fuso, string raizBackup = "Downloads")
    {
        var diagnostico = new List<LinhaDiagnostico> { new("Versão do Deck", versao) };
        if (diag is not null)
        {
            diagnostico.Add(new("Login capturado", diag.LoginCapturado ? "sim" : "não"));
            diagnostico.Add(new("Espécies no catálogo", Formatar.Numero(diag.Especies)));
            diagnostico.Add(new("Sessões salvas", Formatar.Numero(sessoesSalvas)));
            diagnostico.Add(new("Banco da conta", diag.ArquivoBanco ?? "não aberto"));
        }
        if (backup is null || diag?.ArquivoBanco is null)
            return new VistaOpcoes(TextoSemConta, true, ExplicacaoDoBackup(nick, raizBackup), null, "", diagnostico);
        return new VistaOpcoes(null, backup.Automatico, ExplicacaoDoBackup(nick, raizBackup), backup.Mensagem, TextoImportacao(importacao, fuso), diagnostico);
    }
}
