using PokeIdleDeck.Painel.Apresentacao;
using PokeIdleDeck.Painel.Conta;

namespace PokeIdleDeck.Painel.Tests.Apresentacao;

public sealed class VistaOpcoesTests
{
    private static readonly DiagnosticoConta Diag = new(true, 1025, @"C:\x\Ash.db");

    private static string Plano(string? s) => (s ?? "").Replace(Formatar.Espaco, ' ');

    [Fact]
    public void Sem_conta_mostra_que_aguarda_o_jogador()
    {
        var v = VistaOpcoes.Montar(null, null, null, 0, null, "1.0.0", TimeZoneInfo.Utc);
        Assert.Equal(VistaOpcoes.TextoSemConta, v.Vazio);
        Assert.Contains(new LinhaDiagnostico("Versão do Deck", "1.0.0"), v.Diagnostico);
    }

    [Fact]
    public void Backup_mostra_o_estado_o_caminho_e_a_mensagem()
    {
        var v = VistaOpcoes.Montar("Ash.K", new EstadoBackup(false, "Backup gravado"), null, 3, Diag, "1.0.0", TimeZoneInfo.Utc);
        Assert.Null(v.Vazio);
        Assert.False(v.BackupAutomatico);
        Assert.Equal("Backup gravado", v.MensagemBackup);
        Assert.Contains(@"Downloads\pokeidle-helper\Ash_K\pokeidle-helper-backup.json", v.ExplicacaoBackup);
        Assert.Contains(@"D:\Baixados\pokeidle-helper\Ash_K", VistaOpcoes.Montar("Ash.K", null, null, 0, null, "1", TimeZoneInfo.Utc, @"D:\Baixados").ExplicacaoBackup);
        Assert.StartsWith("A cada 5 min e ao fechar cada sessão", v.ExplicacaoBackup);
    }

    [Fact]
    public void Importacao_pendente_feita_e_com_falha()
    {
        var pendente = VistaOpcoes.Montar("Ash", new EstadoBackup(true, null), new EstadoImportacaoExtensao(false, null, null, 0, null), 0, Diag, "1", TimeZoneInfo.Utc);
        Assert.Equal("Ainda não importados.", pendente.Importacao);
        var contagens = new Dictionary<string, int> { ["sessoes"] = 1234, ["logs"] = 5, ["meta"] = 3, ["anunciosMercado"] = 80, ["vendasMercado"] = 9 };
        var feita = VistaOpcoes.Montar("Ash", new EstadoBackup(true, null), new EstadoImportacaoExtensao(true, 1_800_000_000_000, contagens, 2, "2 registros ilegíveis ignorados."), 0, Diag, "1", TimeZoneInfo.Utc);
        Assert.Equal("Importados em 15/01 08:00: 1.234 sessões · 5 logs · 3 valores · 80 anúncios · 9 vendas. 2 registros ilegíveis ignorados.", Plano(feita.Importacao));
        var falha = VistaOpcoes.Montar("Ash", new EstadoBackup(true, null), new EstadoImportacaoExtensao(false, null, null, 0, "Não foi possível importar"), 0, Diag, "1", TimeZoneInfo.Utc);
        Assert.Equal("Não foi possível importar", falha.Importacao);
    }

    [Fact]
    public void Diagnostico_lista_login_especies_sessoes_e_banco()
    {
        var v = VistaOpcoes.Montar("Ash", new EstadoBackup(true, null), null, 1500, Diag, "2.0.0", TimeZoneInfo.Utc);
        Assert.Equal(
            [("Versão do Deck", "2.0.0"), ("Login capturado", "sim"), ("Espécies no catálogo", "1.025"), ("Sessões salvas", "1.500"), ("Banco da conta", @"C:\x\Ash.db")],
            v.Diagnostico.Select(d => (d.Rotulo, Plano(d.Valor))));
        Assert.Contains("Login capturado: sim", Plano(string.Join("\n", v.Textos())));
    }

    [Fact]
    public void Textos_da_reconexao()
    {
        Assert.Equal("Reconectar sozinho (todas as contas)", VistaOpcoes.TextoReconectar);
        Assert.Equal("Se o jogo cair, recarrega a conta após 90 s e tenta de novo em 1, 2, 5 e 10 min. Se a conta for aberta em outro aparelho, retoma uma vez depois de 5 min.", VistaOpcoes.DicaReconectar);
    }
}
