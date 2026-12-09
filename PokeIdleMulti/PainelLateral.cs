using PokeIdleDeck.Painel.Conta;

namespace PokeIdleMulti;

internal sealed class PainelLateral : UserControl
{
    public const string AbaPadrao = "sessao";
    public const int LarguraMinima = 260;
    public const int LarguraMaxima = 900;

    public static readonly IReadOnlyList<(string Chave, string Titulo)> Abas = new[]
    {
        ("sessao", "Sessão"),
        ("hunts", "Hunts"),
        ("topcatch", "Top Catch"),
        ("progresso", "Progresso"),
        ("time", "Time"),
        ("economia", "Economia"),
        ("drops", "Drops"),
        ("bestiario", "Bestiário"),
        ("historico", "Histórico"),
        ("automacao", "Automação"),
        ("mercado", "Mercado"),
        ("opcoes", "Opções"),
    };

    private readonly ComboBox _contas = new() { DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Top, FlatStyle = FlatStyle.Flat };
    private readonly Label _status = new() { Dock = DockStyle.Top, Height = 24, TextAlign = ContentAlignment.MiddleLeft, Padding = new Padding(4, 0, 4, 0), AutoEllipsis = true };
    private readonly TabControl _abas = new() { Dock = DockStyle.Fill, Multiline = true };
    private readonly FaixaResumo _faixa = new() { Dock = DockStyle.Top };
    private readonly AbaSessao _abaSessao = new() { Dock = DockStyle.Fill };
    private bool _preenchendo;

    public PainelLateral()
    {
        BackColor = Theme.Back;
        ForeColor = Theme.Text;
        Padding = new Padding(4);
        _contas.BackColor = Theme.Bar;
        _contas.ForeColor = Theme.Text;
        _status.ForeColor = Theme.Muted;
        foreach (var (chave, titulo) in Abas)
            _abas.TabPages.Add(new TabPage(titulo) { Name = chave, BackColor = Theme.Back, ForeColor = Theme.Text });
        _contas.SelectedIndexChanged += (_, _) =>
        {
            if (!_preenchendo && _contas.SelectedIndex >= 0)
                ContaEscolhida?.Invoke(_contas.SelectedIndex);
        };
        _abas.SelectedIndexChanged += (_, _) =>
        {
            if (!_preenchendo && _abas.SelectedTab is { } aba)
                AbaEscolhida?.Invoke(aba.Name);
        };
        _abas.TabPages[AbaPadrao]!.Controls.Add(_abaSessao);
        _faixa.Clicada += () =>
        {
            Aba = AbaPadrao;
            AbaEscolhida?.Invoke(AbaPadrao);
        };
        _abaSessao.MetaAlterada += nivel => MetaAlterada?.Invoke(nivel);
        _abaSessao.DetalhesAlternados += aberto => DetalhesAlternados?.Invoke(aberto);
        Controls.Add(_abas);
        Controls.Add(_faixa);
        Controls.Add(_status);
        Controls.Add(_contas);
        Mostrar(null);
    }

    public event Action<int>? ContaEscolhida;

    public event Action<string>? AbaEscolhida;

    public event Action<int?>? MetaAlterada;

    public event Action<bool>? DetalhesAlternados;

    internal string TextoDaFaixa => _faixa.TextoDaFaixa;

    internal string TextoDaAbaSessao => _abaSessao.TextoDaAbaSessao;

    public bool DetalhesSessao
    {
        get => _abaSessao.Detalhes;
        set => _abaSessao.Detalhes = value;
    }

    public int ContaSelecionada => _contas.SelectedIndex;

    public string TextoStatus => _status.Text;

    public string Aba
    {
        get => _abas.SelectedTab?.Name ?? AbaPadrao;
        set
        {
            _preenchendo = true;
            try
            {
                var aba = _abas.TabPages[value] ?? _abas.TabPages[AbaPadrao];
                if (aba is not null)
                    _abas.SelectedTab = aba;
            }
            finally
            {
                _preenchendo = false;
            }
        }
    }

    public void SelecionarConta(int conta) => _contas.SelectedIndex = conta;

    public void MostrarContas(IReadOnlyList<string> nomes, int selecionada)
    {
        var nomesFinais = nomes.Select((n, i) => string.IsNullOrWhiteSpace(n) ? $"Conta {i + 1}" : n).ToList();
        if (_contas.Items.Cast<string>().SequenceEqual(nomesFinais) && _contas.SelectedIndex == selecionada)
            return;
        _preenchendo = true;
        try
        {
            _contas.BeginUpdate();
            _contas.Items.Clear();
            foreach (var nome in nomesFinais)
                _contas.Items.Add(nome);
            _contas.SelectedIndex = Math.Clamp(selecionada, 0, Math.Max(0, nomesFinais.Count - 1));
            _contas.EndUpdate();
        }
        finally
        {
            _preenchendo = false;
        }
    }

    public void MostrarModelo(ModeloConta? modelo)
    {
        _faixa.Mostrar(modelo);
        _abaSessao.Mostrar(modelo, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
    }

    public void Mostrar(Instantaneo? i)
    {
        MostrarModelo(i?.Modelo);
        if (i is null)
        {
            _status.Text = "○ sem conexão";
            _status.ForeColor = Theme.Muted;
            return;
        }
        var partes = new List<string> { i.Conectado ? "● conectado" : "○ sem conexão" };
        if (!string.IsNullOrEmpty(i.Nick))
            partes.Add(i.Nick);
        if (!string.IsNullOrEmpty(i.HuntNome ?? i.HuntSlug))
            partes.Add(i.HuntNome ?? i.HuntSlug!);
        if (i.Level is int nivel)
            partes.Add($"Nv {nivel}");
        _status.Text = string.Join(" · ", partes);
        _status.ForeColor = i.Conectado ? Theme.Ok : Theme.Muted;
    }
}
