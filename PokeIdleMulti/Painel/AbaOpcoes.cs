using PokeIdleDeck.Painel.Apresentacao;
using PokeIdleDeck.Painel.Conta;
using PokeIdleDeck.Painel.Registro;
using static PokeIdleMulti.ControlesPainel;

namespace PokeIdleMulti;

internal sealed class AbaOpcoes : AbaRolavel
{
    private readonly Label _vazio = Rotulo(Theme.Muted);
    private readonly Label _tituloBackup = Titulo(VistaOpcoes.TituloBackup);
    private readonly Label _tituloReconexao = Titulo(VistaOpcoes.TituloReconexao);
    private readonly CheckBox _reconectar = new UiSwitch(VistaOpcoes.TextoReconectar) { Margin = new Padding(2, 4, 2, 2) };
    private readonly Label _dicaReconectar = Rotulo(Theme.Muted);
    private readonly Label _tituloJanela = Titulo(VistaOpcoes.TituloJanela);
    private readonly CheckBox _bandeja = new UiSwitch(VistaOpcoes.TextoMinimizarBandeja) { Margin = new Padding(2, 4, 2, 2) };
    private readonly Label _dicaBandeja = Rotulo(Theme.Muted);
    private readonly CheckBox _avisos = new UiSwitch(VistaOpcoes.TextoAvisosWindows) { Margin = new Padding(2, 4, 2, 2) };
    private readonly Label _dicaAvisos = Rotulo(Theme.Muted);
    private readonly CheckBox _automatico = new UiSwitch(VistaOpcoes.TextoBackupAutomatico) { Margin = new Padding(2, 4, 2, 2) };
    private readonly FlowLayoutPanel _botoesBackup = Linha();
    private readonly Button _fazerBackup = Botao(VistaOpcoes.TextoFazerBackup);
    private readonly Button _importarBackup = Botao(VistaOpcoes.TextoImportarBackup);
    private readonly Button _abrirPasta = Botao(VistaOpcoes.TextoAbrirPastaBackup);
    private readonly Label _explicacao = Rotulo(Theme.Muted);
    private readonly Label _mensagem = Rotulo(Theme.Destaque);
    private readonly Label _tituloImportacao = Titulo(VistaOpcoes.TituloImportacao);
    private readonly Label _importacao = Rotulo();
    private readonly Label _explicacaoImportacao = Rotulo(Theme.Muted);
    private readonly Button _reimportar = Botao(VistaOpcoes.TextoReimportar);
    private readonly Label _tituloHistorico = Titulo(VistaOpcoes.TituloHistorico);
    private readonly FlowLayoutPanel _limpeza = Linha();
    private readonly Button _limpar = Botao(VistaOpcoes.TextoLimpar);
    private readonly Label _confirmacao = Rotulo(Theme.Warn);
    private readonly Button _simApagar = Botao(VistaOpcoes.TextoSimApagar);
    private readonly Button _cancelar = Botao(VistaOpcoes.TextoCancelar);
    private readonly Label _tituloDiagnostico = Titulo(VistaOpcoes.TituloDiagnostico);
    private readonly TableLayoutPanel _diagnostico = new() { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, ColumnCount = 2, Margin = new Padding(2, 4, 2, 4) };
    private readonly Button _abrirLogs = Botao(VistaOpcoes.TextoAbrirLogs);
    private readonly Label _erroLocal = Rotulo(Theme.Warn);
    private string? _nick;
    private bool _ignorarCaixa;

    public AbaOpcoes()
    {
        _botoesBackup.Controls.AddRange([_fazerBackup, _importarBackup, _abrirPasta]);
        _limpeza.Controls.AddRange([_limpar, _confirmacao, _simApagar, _cancelar]);
        _confirmacao.Text = VistaOpcoes.TextoConfirmarLimpar;
        _confirmacao.Margin = new Padding(2, 8, 2, 2);
        _simApagar.ForeColor = Theme.Warn;
        _limpar.ForeColor = Theme.Warn;
        _explicacaoImportacao.Text = VistaOpcoes.TextoExplicacaoImportacao;
        MostrarConfirmacao(false);
        foreach (var c in new Control[] { _vazio, _tituloBackup, _automatico, _botoesBackup, _explicacao, _mensagem, _erroLocal, _tituloImportacao, _importacao, _explicacaoImportacao, _reimportar, _tituloHistorico, _limpeza, _tituloReconexao, _reconectar, _dicaReconectar, _tituloJanela, _bandeja, _dicaBandeja, _avisos, _dicaAvisos, _tituloDiagnostico, _diagnostico, _abrirLogs })
            Fluxo.Empilhado(c);
        _automatico.CheckedChanged += (_, _) =>
        {
            if (!_ignorarCaixa)
                BackupAutomaticoAlterado?.Invoke(_automatico.Checked);
        };
        _dicaReconectar.Text = VistaOpcoes.DicaReconectar;
        _reconectar.CheckedChanged += (_, _) =>
        {
            if (!_ignorarCaixa)
                ReconectarAlterado?.Invoke(_reconectar.Checked);
        };
        _dicaBandeja.Text = VistaOpcoes.DicaMinimizarBandeja;
        _dicaAvisos.Text = VistaOpcoes.DicaAvisosWindows;
        foreach (var caixa in new[] { _bandeja, _avisos })
            caixa.CheckedChanged += (_, _) =>
            {
                if (!_ignorarCaixa)
                    JanelaAlterada?.Invoke(_bandeja.Checked, _avisos.Checked);
            };
        _fazerBackup.Click += (_, _) => FazerBackupPedido?.Invoke();
        _importarBackup.Click += (_, _) => EscolherBackup();
        _abrirPasta.Click += (_, _) => AbrirPastaBackupPedido?.Invoke(_nick);
        _reimportar.Click += (_, _) => ReimportarPedido?.Invoke();
        _limpar.Click += (_, _) => MostrarConfirmacao(true);
        _cancelar.Click += (_, _) => MostrarConfirmacao(false);
        _simApagar.Click += (_, _) =>
        {
            MostrarConfirmacao(false);
            LimparHistoricoPedido?.Invoke();
        };
        _abrirLogs.Click += (_, _) => AbrirLogsPedido?.Invoke();
        Redesenhar(() => PreencherVista(VistaOpcoes.Montar(null, null, null, 0, null, Versao, TimeZoneInfo.Local, RaizBackup)));
    }

    public static string Versao { get; set; } = "";

    public static string RaizBackup { get; set; } = "Downloads";

    public event Action<bool>? BackupAutomaticoAlterado;

    public event Action<bool>? ReconectarAlterado;

    public bool Reconectar
    {
        get => _reconectar.Checked;
        set
        {
            _ignorarCaixa = true;
            _reconectar.Checked = value;
            _ignorarCaixa = false;
        }
    }

    public event Action<bool, bool>? JanelaAlterada;

    public void DefinirJanela(bool bandeja, bool avisos)
    {
        _ignorarCaixa = true;
        _bandeja.Checked = bandeja;
        _avisos.Checked = avisos;
        _ignorarCaixa = false;
    }

    internal void RolarAteJanela() => AutoScrollPosition = new Point(0, Math.Max(0, Fluxo.Top - AutoScrollPosition.Y + _tituloJanela.Top - 8));

    public event Action? FazerBackupPedido;

    public event Action<IReadOnlyList<string>>? ImportarBackupPedido;

    public event Action<string?>? AbrirPastaBackupPedido;

    public event Action? ReimportarPedido;

    public event Action? LimparHistoricoPedido;

    public event Action? AbrirLogsPedido;

    public void Mostrar(ModeloConta? modelo)
    {
        _nick = modelo?.Nick;
        var v = VistaOpcoes.Montar(modelo?.Nick, modelo?.Backup, modelo?.Importacao, modelo?.SessoesSalvas ?? 0, modelo?.Diagnostico, Versao, TimeZoneInfo.Local, RaizBackup);
        Redesenhar(() => PreencherVista(v));
    }

    private void MostrarConfirmacao(bool confirmando)
    {
        _limpar.Visible = !confirmando;
        _confirmacao.Visible = _simApagar.Visible = _cancelar.Visible = confirmando;
    }

    private void EscolherBackup()
    {
        using var dialogo = new OpenFileDialog
        {
            Filter = "Backup do helper (*.json)|*.json|Todos os arquivos (*.*)|*.*",
            Multiselect = true,
            Title = "Importar backup",
        };
        if (dialogo.ShowDialog(this) != DialogResult.OK)
            return;
        try
        {
            var textos = dialogo.FileNames.Select(File.ReadAllText).ToList();
            Definir(_erroLocal, null);
            ImportarBackupPedido?.Invoke(textos);
        }
        catch (Exception erro) when (erro is IOException or UnauthorizedAccessException)
        {
            Log?.Error("Falha ao ler o arquivo de backup", null, erro);
            Definir(_erroLocal, $"Falha ao ler o arquivo: {erro.Message}");
        }
    }

    private void PreencherVista(VistaOpcoes v)
    {
        TextoDaAba = string.Join("\n", v.Textos());
        var tem = v.Vazio is null;
        Definir(_vazio, v.Vazio);
        foreach (var c in new Control[] { _tituloBackup, _automatico, _botoesBackup, _tituloImportacao, _explicacaoImportacao, _reimportar, _tituloHistorico, _limpeza })
            c.Visible = tem;
        if (_automatico.Checked != v.BackupAutomatico)
        {
            _ignorarCaixa = true;
            _automatico.Checked = v.BackupAutomatico;
            _ignorarCaixa = false;
        }
        Definir(_explicacao, tem ? v.ExplicacaoBackup : null);
        Definir(_mensagem, tem ? v.MensagemBackup : null);
        Definir(_importacao, tem ? v.Importacao : null);
        PreencherDiagnostico(v.Diagnostico);
    }

    private void PreencherDiagnostico(IReadOnlyList<LinhaDiagnostico> linhas)
    {
        var atuais = _diagnostico.Controls.OfType<Label>().Select(l => l.Text).ToList();
        var novas = linhas.SelectMany(l => new[] { l.Rotulo, l.Valor }).ToList();
        if (atuais.SequenceEqual(novas))
            return;
        _diagnostico.SuspendLayout();
        _diagnostico.Controls.Clear();
        _diagnostico.RowCount = linhas.Count;
        for (var i = 0; i < linhas.Count; i++)
        {
            _diagnostico.Controls.Add(new Label { Text = linhas[i].Rotulo, AutoSize = true, ForeColor = Theme.Muted, Margin = new Padding(0, 2, 12, 2) }, 0, i);
            _diagnostico.Controls.Add(new Label { Text = linhas[i].Valor, AutoSize = true, ForeColor = Theme.Text, Margin = new Padding(0, 2, 0, 2), MaximumSize = new Size(220, 0) }, 1, i);
        }
        _diagnostico.ResumeLayout(true);
    }
}
