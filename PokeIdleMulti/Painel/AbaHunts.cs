using PokeIdleDeck.Painel.Analise;
using PokeIdleDeck.Painel.Apresentacao;
using PokeIdleDeck.Painel.Conta;
using static PokeIdleMulti.ControlesPainel;

namespace PokeIdleMulti;

internal sealed class AbaHunts : UserControl
{
    private const int AlturaLinha = 36;
    private const int MaxTextosAvancado = 4;
    private const string DicaIrAgora = "Ligue a automação e a viagem na aba Automação";
    private const string DicaLinha = "Duplo clique para viajar para esta hunt";
    private readonly Pilha _fluxo = new() { Location = new Point(0, 0) };
    private readonly Label _vazio = Rotulo(Theme.Muted);
    private readonly Label _viagem = Rotulo(Theme.Accent);
    private VistaHunts? _vista;
    private readonly CardRecomendacao _card = new();
    private readonly FlowLayoutPanel _controles = new() { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = false, Margin = new Padding(2, 6, 2, 2) };
    private readonly RadioButton _xp = Segmento("XP/h");
    private readonly RadioButton _lucro = Segmento("Lucro/h");
    private readonly CheckBox _soLiberadas = new() { AutoSize = true, ForeColor = Theme.Text, Margin = new Padding(8, 5, 2, 2) };
    private readonly CheckBox _botaoAvancado = new() { Appearance = Appearance.Button, FlatStyle = FlatStyle.Flat, AutoSize = true, ForeColor = Theme.Text, Margin = new Padding(2, 6, 2, 2) };
    private readonly Pilha _avancado = new() { Padding = new Padding(8, 0, 0, 0) };
    private readonly ComboBox _base = new() { DropDownStyle = ComboBoxStyle.DropDownList, FlatStyle = FlatStyle.Flat, Width = 220, BackColor = Theme.Bar, ForeColor = Theme.Text };
    private readonly CheckBox _comBonus = new() { AutoSize = true, ForeColor = Theme.Text, Text = "simular com bônus ativos atualmente", Margin = new Padding(2, 4, 2, 2) };
    private readonly Label[] _textosAvancado = Enumerable.Range(0, MaxTextosAvancado).Select(_ => Rotulo(Theme.Muted)).ToArray();
    private readonly Label _avisoNivel = Rotulo(Theme.Warn);
    private readonly ListView _tabela = TabelaHunts();
    private readonly Label _rodape = Rotulo(Theme.Muted);
    private readonly ToolTip _dicas = new();
    private FiltrosHunts _filtros = FiltrosHunts.Padrao;
    private ModeloConta? _modelo;
    private IReadOnlyList<LinhaHuntVista> _linhas = [];
    private bool _preenchendo;
    private string _texto = "";

    public AbaHunts()
    {
        AutoScroll = true;
        BackColor = Theme.Back;
        ForeColor = Theme.Text;
        _botaoAvancado.FlatAppearance.BorderColor = Theme.Border;
        _controles.Controls.AddRange([_xp, _lucro, _soLiberadas]);
        var linhaBase = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = false, Margin = new Padding(2, 4, 2, 2) };
        linhaBase.Controls.Add(new Label { Text = "Base", AutoSize = true, ForeColor = Theme.Text, Margin = new Padding(0, 6, 4, 0) });
        linhaBase.Controls.Add(_base);
        foreach (var f in FiltrosHunts.Fontes)
            _base.Items.Add(VistaHunts.RotuloFonte[f]);
        _avancado.Empilhado(linhaBase);
        _avancado.Empilhado(_comBonus);
        foreach (var t in _textosAvancado)
            _avancado.Empilhado(t);
        _fluxo.Empilhado(_vazio);
        _fluxo.Empilhado(_card);
        _fluxo.Empilhado(_viagem);
        _fluxo.Empilhado(_controles);
        _fluxo.Empilhado(_botaoAvancado);
        _fluxo.Empilhado(_avancado);
        _fluxo.Empilhado(_avisoNivel);
        _fluxo.Empilhado(_tabela);
        _fluxo.Empilhado(_rodape);
        Controls.Add(_fluxo);
        _xp.CheckedChanged += (_, _) => Alterar(_filtros with { Criterio = _xp.Checked ? Criterio.Xp : Criterio.Lucro });
        _soLiberadas.CheckedChanged += (_, _) => Alterar(_filtros with { SoLiberadas = _soLiberadas.Checked });
        _comBonus.CheckedChanged += (_, _) => Alterar(_filtros with { ComBonus = _comBonus.Checked });
        _botaoAvancado.CheckedChanged += (_, _) => Alterar(_filtros with { Avancado = _botaoAvancado.Checked });
        _base.SelectedIndexChanged += (_, _) =>
        {
            if (_base.SelectedIndex >= 0)
                Alterar(_filtros with { Fonte = FiltrosHunts.Fontes[_base.SelectedIndex] });
        };
        _dicas.SetToolTip(_card.IrAgora, DicaIrAgora);
        _card.IrAgora.Click += (_, _) =>
        {
            if (_vista is { PodeViajar: true, DestinoRecomendado: { } slug })
                ViajarPedido?.Invoke(slug);
        };
        _tabela.DoubleClick += (_, _) =>
        {
            if (_vista is { PodeViajar: true } && _tabela.SelectedItems.Count == 1 && _tabela.SelectedItems[0].Tag is LinhaHuntVista l)
                ViajarPedido?.Invoke(l.Slug);
        };
        Resize += (_, _) => AjustarLargura();
        Mostrar(null);
    }

    public event Action<FiltrosHunts>? FiltrosAlterados;

    public event Action<string>? ViajarPedido;

    internal string TextoDaAbaHunts => _texto;

    public FiltrosHunts Filtros
    {
        get => _filtros;
        set
        {
            _filtros = value;
            Mostrar(_modelo);
        }
    }

    internal void EscolherCriterio(Criterio criterio) => (criterio == Criterio.Xp ? _xp : _lucro).Checked = true;

    private void Alterar(FiltrosHunts novos)
    {
        if (_preenchendo || novos == _filtros)
            return;
        _filtros = novos;
        Mostrar(_modelo);
        FiltrosAlterados?.Invoke(novos);
    }

    public void Mostrar(ModeloConta? modelo)
    {
        _modelo = modelo;
        var v = VistaHunts.Montar(modelo, _filtros);
        _vista = v;
        _texto = v.Texto();
        SuspendLayout();
        _preenchendo = true;
        try
        {
            SincronizarControles(v);
            var temRanking = v.Vazio is null;
            Definir(_vazio, v.Vazio);
            _card.Visible = _controles.Visible = _botaoAvancado.Visible = _tabela.Visible = temRanking;
            _avancado.Visible = temRanking && _filtros.Avancado;
            if (!temRanking)
            {
                Definir(_avisoNivel, null);
                Definir(_viagem, null);
                Definir(_rodape, null);
                return;
            }
            _card.Mostrar(v.CardRecomendacao);
            _card.IrAgora.Enabled = v.PodeViajar && v.DestinoRecomendado is not null;
            _dicas.SetToolTip(_card.IrAgora, v.PodeViajar ? null : DicaIrAgora);
            _dicas.SetToolTip(_tabela, v.PodeViajar ? DicaLinha : null);
            Definir(_viagem, v.TextoViagem);
            for (var i = 0; i < MaxTextosAvancado; i++)
                Definir(_textosAvancado[i], i < v.TextosAvancado.Count ? v.TextosAvancado[i] : null);
            Definir(_avisoNivel, v.AvisoNivel);
            Definir(_rodape, v.Rodape);
            PreencherTabela(v);
        }
        finally
        {
            _preenchendo = false;
            ResumeLayout(true);
            AjustarLargura();
            _avancado.Empilhar();
            _fluxo.Empilhar();
        }
    }

    private void SincronizarControles(VistaHunts v)
    {
        if (_xp.Checked != (_filtros.Criterio == Criterio.Xp))
            _xp.Checked = _filtros.Criterio == Criterio.Xp;
        if (_lucro.Checked != (_filtros.Criterio == Criterio.Lucro))
            _lucro.Checked = _filtros.Criterio == Criterio.Lucro;
        if (_soLiberadas.Checked != _filtros.SoLiberadas)
            _soLiberadas.Checked = _filtros.SoLiberadas;
        if (_soLiberadas.Text != v.RotuloLiberadas)
            _soLiberadas.Text = v.RotuloLiberadas;
        if (_comBonus.Checked != _filtros.ComBonus)
            _comBonus.Checked = _filtros.ComBonus;
        if (_botaoAvancado.Checked != _filtros.Avancado)
            _botaoAvancado.Checked = _filtros.Avancado;
        var rotulo = (_filtros.Avancado ? "▾ " : "▸ ") + v.ResumoAvancado;
        if (_botaoAvancado.Text != rotulo)
            _botaoAvancado.Text = rotulo;
        var indice = Math.Max(0, FiltrosHunts.Fontes.ToList().IndexOf(_filtros.Fonte));
        if (_base.SelectedIndex != indice)
            _base.SelectedIndex = indice;
        if (_tabela.Columns[1].Text != v.CabecalhoValor)
            _tabela.Columns[1].Text = v.CabecalhoValor;
    }

    private void PreencherTabela(VistaHunts v)
    {
        if (_linhas.SequenceEqual(v.Linhas))
            return;
        _linhas = v.Linhas;
        _tabela.BeginUpdate();
        try
        {
            _tabela.Items.Clear();
            foreach (var l in v.Linhas)
                _tabela.Items.Add(new ListViewItem([l.Nome, l.Valor, RotuloTipo(l.Tipo)]) { Tag = l, ToolTipText = l.Dica });
            var altura = AlturaLinha * v.Linhas.Count + 26;
            if (_tabela.Height != altura)
                _tabela.Height = altura;
        }
        finally
        {
            _tabela.EndUpdate();
        }
    }

    private void AjustarLargura()
    {
        var largura = Math.Max(160, ClientSize.Width - SystemInformation.VerticalScrollBarWidth - 8);
        foreach (var c in _fluxo.Ordem)
            Encaixar(c, largura);
        foreach (var c in _avancado.Ordem)
            Encaixar(c, largura - _avancado.Padding.Left);
    }

    private static string RotuloTipo(Classificacao c) => c switch
    {
        Classificacao.Vantagem => "vantagem",
        Classificacao.Neutro => "neutro",
        Classificacao.Desvantagem => "desvantagem",
        _ => "?",
    };

    private static RadioButton Segmento(string texto) => new()
    {
        Text = texto,
        Appearance = Appearance.Button,
        FlatStyle = FlatStyle.Flat,
        AutoSize = true,
        ForeColor = Theme.Text,
        Margin = new Padding(0, 2, 0, 2),
        FlatAppearance = { BorderColor = Theme.Border, CheckedBackColor = Theme.Accent },
    };

    private static ListView TabelaHunts()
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
            OwnerDraw = true,
            ShowItemToolTips = true,
            SmallImageList = new ImageList { ImageSize = new Size(1, AlturaLinha) },
            Margin = new Padding(2, 6, 2, 4),
        };
        lv.Columns.Add("Hunt", 160, HorizontalAlignment.Left);
        lv.Columns.Add("XP/h", 120, HorizontalAlignment.Right);
        lv.Columns.Add("Tipo", 90, HorizontalAlignment.Left);
        lv.DrawColumnHeader += (_, e) =>
        {
            using var fundo = new SolidBrush(Theme.Back);
            e.Graphics.FillRectangle(fundo, e.Bounds);
            var flags = TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | (e.Header!.TextAlign == HorizontalAlignment.Right ? TextFormatFlags.Right : TextFormatFlags.Left);
            TextRenderer.DrawText(e.Graphics, e.Header.Text, lv.Font, e.Bounds, Theme.Muted, flags);
        };
        lv.DrawSubItem += (_, e) => DesenharCelula(lv, e);
        return lv;
    }

    private static void DesenharCelula(ListView lv, DrawListViewSubItemEventArgs e)
    {
        if (e.Item?.Tag is not LinhaHuntVista l)
            return;
        var g = e.Graphics;
        using (var fundo = new SolidBrush(l.Atual ? Theme.Border : lv.BackColor))
            g.FillRectangle(fundo, e.Bounds);
        var b = Rectangle.Inflate(e.Bounds, -4, 0);
        var cima = new Rectangle(b.X, b.Y + 2, b.Width, b.Height / 2 - 2);
        var baixo = new Rectangle(b.X, b.Y + b.Height / 2, b.Width, b.Height / 2 - 2);
        const TextFormatFlags Base = TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding;
        using var negrito = new Font(lv.Font, FontStyle.Bold);
        using var pequena = new Font(lv.Font.FontFamily, lv.Font.Size * 0.85f);
        switch (e.ColumnIndex)
        {
            case 0:
                var largura = TextRenderer.MeasureText(g, l.Nome, negrito, cima.Size, Base).Width;
                TextRenderer.DrawText(g, l.Nome, negrito, cima, Theme.Text, Base);
                var resto = new Rectangle(cima.X + largura + 4, cima.Y, Math.Max(0, cima.Width - largura - 4), cima.Height);
                TextRenderer.DrawText(g, l.Nivel + (l.Atual ? " · você está aqui" : ""), pequena, resto, Theme.Muted, Base);
                TextRenderer.DrawText(g, l.Segunda.TrimStart(' ', '·'), pequena, baixo, Theme.Muted, Base);
                break;
            case 1:
                var cor = CoresNota.Texto(l.Nota);
                TextRenderer.DrawText(g, l.Valor, negrito, cima, cor, Base | TextFormatFlags.Right);
                var barra = new Rectangle(b.X, cima.Bottom, (int)(b.Width * Math.Clamp(l.FracaoBarra, 0, 1)), 3);
                using (var pincel = new SolidBrush(CoresNota.De(l.Nota) ?? Theme.Muted))
                    g.FillRectangle(pincel, barra);
                var partes = new List<string>();
                if (l.Delta is { } d)
                    partes.Add(d);
                partes.Add(l.Confianca);
                if (l.Time is { } t)
                    partes.Add(t);
                TextRenderer.DrawText(g, string.Join(" · ", partes), pequena, baixo, l.Delta is null ? Theme.Muted : l.DeltaPositivo ? Theme.Ok : Theme.Warn, Base | TextFormatFlags.Right);
                break;
            default:
                TextRenderer.DrawText(g, RotuloTipo(l.Tipo), lv.Font, cima, l.Tipo == Classificacao.Desvantagem ? Theme.Warn : l.Tipo == Classificacao.Vantagem ? Theme.Ok : Theme.Text, Base);
                if (l.Perigo)
                    TextRenderer.DrawText(g, "apanha forte", pequena, baixo, Theme.Warn, Base);
                break;
        }
    }

    private sealed class CardRecomendacao : Pilha, IEncaixavel
    {
        private readonly Label _titulo = Rotulo(negrito: true);
        private readonly Label _valores = Rotulo();
        private readonly Label _motivos = Rotulo(Theme.Muted);
        private readonly Label _vazio = Rotulo(Theme.Muted);

        public CardRecomendacao()
        {
            BackColor = Theme.Bar;
            Padding = new Padding(6, 4, 6, 4);
            Margin = new Padding(2, 4, 2, 4);
            Empilhado(_vazio);
            Empilhado(_titulo);
            Empilhado(_valores);
            Empilhado(_motivos);
            Empilhado(IrAgora);
        }

        public Button IrAgora { get; } = new() { Text = "Ir agora", Enabled = false, AutoSize = true, FlatStyle = FlatStyle.Flat, Margin = new Padding(2, 4, 2, 2) };

        public void Mostrar(CardRecomendacaoVista? c)
        {
            Definir(_vazio, c?.Vazio);
            var temCard = c is { Vazio: null };
            Definir(_titulo, temCard ? c!.Titulo : null);
            Definir(_valores, temCard ? $"{c!.Valores} · {c.Confianca}" : null);
            Definir(_motivos, temCard ? c!.Motivos : null);
            IrAgora.Visible = temCard && c!.Vale;
            _titulo.ForeColor = temCard && c!.Vale ? Theme.Accent : Theme.Ok;
            Empilhar();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            using var borda = new SolidBrush(_titulo.ForeColor);
            e.Graphics.FillRectangle(borda, 0, 0, 3, Height);
        }

        public void Encaixar(int largura)
        {
            LarguraFixa = largura;
            foreach (var c in Ordem)
                ControlesPainel.Encaixar(c, largura - Padding.Horizontal - 4);
            Empilhar();
        }
    }
}
