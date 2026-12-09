using System.Globalization;
using PokeIdleDeck.Painel.Apresentacao;
using PokeIdleDeck.Painel.Automacao;
using PokeIdleDeck.Painel.Conta;
using static PokeIdleMulti.ControlesPainel;

namespace PokeIdleMulti;

internal sealed class AbaTopCatch : UserControl
{
    private const int MaxLinhasPlacar = 4;
    private readonly Pilha _fluxo = new() { Location = new Point(0, 0) };
    private readonly Label[] _placar = Enumerable.Range(0, MaxLinhasPlacar).Select(i => Rotulo(i == 1 ? Theme.Muted : null, negrito: i == 0)).ToArray();
    private readonly Button _atualizar = Botao("Atualizar");
    private readonly CheckBox _ligar = new() { AutoSize = true, ForeColor = Theme.Text, Text = "Rodar as hunts até pegar cada espécie", Margin = new Padding(2, 4, 2, 2) };
    private readonly FlowLayoutPanel _linhaLimite = new() { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = false, Margin = new Padding(2, 2, 2, 2) };
    private readonly TextBox _limite = new() { Width = 48, BackColor = Theme.Bar, ForeColor = Theme.Text, BorderStyle = BorderStyle.FixedSingle };
    private readonly Label _rotuloLimite = new() { AutoSize = true, ForeColor = Theme.Text, Margin = new Padding(4, 4, 0, 0) };
    private readonly Label _avisoLigar = Rotulo(Theme.Muted);
    private readonly Label _explicacao = Rotulo(Theme.Muted);
    private readonly Label _status = Rotulo();
    private readonly Button _pular = Botao("Pular esta");
    private readonly Label _pulados = Rotulo(Theme.Muted);
    private readonly Label _tituloOnde = Titulo("Onde pegar");
    private readonly Label _resumoOnde = Rotulo(Theme.Muted);
    private readonly ListView _alvos = Tabela(("Hunt", 140, HorizontalAlignment.Left), ("Nível", 50, HorizontalAlignment.Right), ("Falta pegar", 200, HorizontalAlignment.Left));
    private readonly Label _maisAlvos = Rotulo(Theme.Muted);
    private readonly ListView _shinies = Tabela(("Hunt", 140, HorizontalAlignment.Left), ("Quando", 90, HorizontalAlignment.Left), ("Bolas", 50, HorizontalAlignment.Right), ("Resultado", 100, HorizontalAlignment.Left));
    private readonly Label _semShinies = Rotulo(Theme.Muted);
    private readonly Label _tituloNunca = Titulo("Shiny visto e nunca capturado");
    private readonly Label _nunca = Rotulo();
    private ModeloConta? _modelo;
    private string? _nickDaEdicao;
    private string? _alvo;
    private bool _preenchendo;

    public AbaTopCatch()
    {
        AutoScroll = true;
        BackColor = Theme.Back;
        ForeColor = Theme.Text;
        _fluxo.Empilhado(Titulo("Top Catch da semana"));
        foreach (var l in _placar)
            _fluxo.Empilhado(l);
        _fluxo.Empilhado(_atualizar);
        _fluxo.Empilhado(Titulo("Caçar espécies novas"));
        _fluxo.Empilhado(_ligar);
        _linhaLimite.Controls.Add(new Label { Text = "Desistir após", AutoSize = true, ForeColor = Theme.Text, Margin = new Padding(0, 4, 4, 0) });
        _linhaLimite.Controls.Add(_limite);
        _linhaLimite.Controls.Add(_rotuloLimite);
        _fluxo.Empilhado(_linhaLimite);
        _fluxo.Empilhado(_avisoLigar);
        _explicacao.Text = VistaTopCatch.TextoExplicacao;
        _fluxo.Empilhado(_explicacao);
        _fluxo.Empilhado(_status);
        _fluxo.Empilhado(_pular);
        _fluxo.Empilhado(_pulados);
        _fluxo.Empilhado(_tituloOnde);
        _fluxo.Empilhado(_resumoOnde);
        _fluxo.Empilhado(_alvos);
        _fluxo.Empilhado(_maisAlvos);
        _fluxo.Empilhado(Titulo("Shinies vistos"));
        _fluxo.Empilhado(_shinies);
        _fluxo.Empilhado(_semShinies);
        var nota = Rotulo(Theme.Muted);
        nota.Text = VistaTopCatch.TextoNotaShinies;
        _fluxo.Empilhado(nota);
        _fluxo.Empilhado(_tituloNunca);
        _fluxo.Empilhado(_nunca);
        Controls.Add(_fluxo);
        _atualizar.Click += (_, _) => AtualizarPedido?.Invoke();
        _pular.Click += (_, _) =>
        {
            if (_alvo is { } slug)
                PularHunt?.Invoke(slug);
        };
        _ligar.CheckedChanged += (_, _) =>
        {
            if (!_preenchendo)
                Salvar(p => VistaTopCatch.LigarCaca(p, _ligar.Checked), _modelo?.Nick);
        };
        _limite.Enter += (_, _) => _nickDaEdicao = _modelo?.Nick;
        _limite.Leave += (_, _) => AplicarLimite();
        _limite.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter)
                AplicarLimite();
        };
        Resize += (_, _) => AjustarLargura();
        Mostrar(null, 0);
    }

    public event Action? AtualizarPedido;

    public event Action<string>? PularHunt;

    public event Action<Func<PreferenciasAutomacao, PreferenciasAutomacao>, string?>? PreferenciasAlteradas;

    internal string TextoDaAba { get; private set; } = "";

    private PreferenciasAutomacao Atuais => _modelo?.PreferenciasAutomacao ?? PreferenciasAutomacao.Padrao;

    private void Salvar(Func<PreferenciasAutomacao, PreferenciasAutomacao> mudar, string? nick) => PreferenciasAlteradas?.Invoke(mudar, nick);

    private void AplicarLimite()
    {
        if (int.TryParse(_limite.Text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) && n >= 0 && n <= VistaTopCatch.LimiteMaximoMin)
        {
            if (n != Atuais.TopCatch.LimiteMin)
                Salvar(p => VistaTopCatch.DefinirLimite(p, n), _nickDaEdicao);
            return;
        }
        _limite.Text = Atuais.TopCatch.LimiteMin.ToString(CultureInfo.InvariantCulture);
    }

    public void Mostrar(ModeloConta? modelo, long agora)
    {
        _modelo = modelo;
        var v = modelo is null ? null : VistaTopCatch.Montar(modelo, agora);
        SuspendLayout();
        _preenchendo = true;
        try
        {
            var placar = v?.Placar ?? new[] { VistaTopCatch.TextoSemLogin };
            for (var i = 0; i < MaxLinhasPlacar; i++)
                Definir(_placar[i], i < placar.Count ? placar[i] : null);
            _atualizar.Visible = modelo?.TopCatch is not null;
            MostrarCaca(v?.Automacao);
            MostrarOndePegar(v?.OndePegar);
            MostrarShinies(v?.Shinies);
            TextoDaAba = v is null ? string.Join("\n", placar) : string.Join("\n", v.Placar.Append(v.Automacao.Status ?? "").Append(v.OndePegar.Resumo).Concat(v.OndePegar.Linhas.Select(l => $"{l.Hunt} {l.Nivel} {l.Faltam}")));
        }
        finally
        {
            _preenchendo = false;
            ResumeLayout(true);
            AjustarLargura();
            _fluxo.Empilhar();
        }
    }

    private void MostrarCaca(SecaoCaca? c)
    {
        var prefs = Atuais;
        if (_ligar.Checked != (c?.Ligado ?? false))
            _ligar.Checked = c?.Ligado ?? false;
        _ligar.Enabled = c?.Habilitado ?? false;
        if (!_limite.Focused)
        {
            var texto = prefs.TopCatch.LimiteMin.ToString(CultureInfo.InvariantCulture);
            if (_limite.Text != texto)
                _limite.Text = texto;
        }
        _rotuloLimite.Text = c?.RotuloLimite ?? "";
        Definir(_avisoLigar, c?.AvisoLigar);
        Definir(_status, c?.Status);
        _status.ForeColor = c?.Destaque == true ? Theme.Accent : Theme.Warn;
        _alvo = c?.AlvoSlug;
        _pular.Visible = _alvo is not null;
        Definir(_pulados, c?.Pulados);
    }

    private void MostrarOndePegar(SecaoOndePegar? o)
    {
        var visivel = o is { Visivel: true };
        _tituloOnde.Visible = visivel;
        Definir(_resumoOnde, visivel ? o!.Resumo : null);
        Preencher(_alvos, visivel ? o!.Linhas.Select(l => new ListViewItem([l.Hunt + (l.Alvo ? " · alvo" : l.Pulada ? " · pulada" : ""), l.Nivel, l.Faltam]) { ForeColor = l.Pulada ? Theme.Muted : l.Alvo ? Theme.Accent : Theme.Text }).ToList() : []);
        Definir(_maisAlvos, visivel ? o!.Mais : null);
    }

    private void MostrarShinies(SecaoShinies? s)
    {
        Preencher(_shinies, (s?.Linhas ?? []).Select(l => new ListViewItem([l.Hunt, l.Quando, l.Bolas, l.Resultado]) { ForeColor = l.Escapou ? Theme.Warn : Theme.Text }).ToList());
        Definir(_semShinies, s?.Vazio ?? (s is null ? "Nenhum shiny visto nas sessões gravadas." : null));
        _tituloNunca.Visible = s?.NuncaCapturados is not null;
        Definir(_nunca, s?.NuncaCapturados);
    }

    private static void Preencher(ListView lv, IReadOnlyList<ListViewItem> itens)
    {
        var atual = lv.Items.Cast<ListViewItem>().Select(i => string.Join("\t", i.SubItems.Cast<ListViewItem.ListViewSubItem>().Select(s => s.Text)));
        var novo = itens.Select(i => string.Join("\t", i.SubItems.Cast<ListViewItem.ListViewSubItem>().Select(s => s.Text)));
        lv.Visible = itens.Count > 0;
        if (atual.SequenceEqual(novo))
            return;
        lv.BeginUpdate();
        try
        {
            lv.Items.Clear();
            lv.Items.AddRange(itens.ToArray());
            var altura = (itens.Count + 1) * (lv.Font.Height + 6) + 4;
            if (lv.Height != altura)
                lv.Height = altura;
        }
        finally
        {
            lv.EndUpdate();
        }
    }

    private void AjustarLargura()
    {
        var largura = Math.Max(160, ClientSize.Width - SystemInformation.VerticalScrollBarWidth - 8);
        foreach (var c in _fluxo.Ordem)
            Encaixar(c, largura);
    }

    private static Button Botao(string texto) => new() { Text = texto, AutoSize = true, FlatStyle = FlatStyle.Flat, ForeColor = Theme.Text, Margin = new Padding(2, 4, 2, 2) };

    private static ListView Tabela(params (string Titulo, int Largura, HorizontalAlignment Alinhamento)[] colunas)
    {
        var lv = new ListView
        {
            View = View.Details,
            FullRowSelect = true,
            HeaderStyle = ColumnHeaderStyle.Nonclickable,
            BackColor = Theme.Bar,
            ForeColor = Theme.Text,
            BorderStyle = BorderStyle.None,
            Scrollable = false,
            Margin = new Padding(2, 6, 2, 4),
        };
        foreach (var (titulo, largura, alinhamento) in colunas)
            lv.Columns.Add(titulo, largura, alinhamento);
        return lv;
    }
}
