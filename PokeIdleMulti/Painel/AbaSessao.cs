using PokeIdleDeck.Painel.Apresentacao;
using PokeIdleDeck.Painel.Conta;

namespace PokeIdleMulti;

internal sealed class AbaSessao : UserControl
{
    private const int MaxAlertas = 4;
    private readonly Pilha _fluxo = new() { Location = new Point(0, 0) };
    private readonly Label _hunt = Rotulo(negrito: true);
    private readonly Label _resumo = Rotulo(Theme.Muted);
    private readonly Label _sazonal = Rotulo(Theme.Muted);
    private readonly Label _farm = Rotulo(Theme.Muted);
    private readonly Label _vazio = Rotulo(Theme.Muted);
    private readonly Label[] _alertas = Enumerable.Range(0, MaxAlertas).Select(_ => Rotulo()).ToArray();
    private readonly TableLayoutPanel _placar = new() { ColumnCount = 2, RowCount = 2, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink };
    private readonly CartaoKpi[] _kpis = [new(), new(), new()];
    private readonly CartaoKpi _meta = new();
    private readonly NumericUpDown _nivelMeta = new() { Minimum = 0, Maximum = 1_000_000, Width = 64, BackColor = Theme.Bar, ForeColor = Theme.Text, BorderStyle = BorderStyle.FixedSingle };
    private readonly CheckBox _botaoDetalhes = new() { Appearance = Appearance.Button, FlatStyle = FlatStyle.Flat, Text = "▸ Detalhes da sessão", AutoSize = true, ForeColor = Theme.Text };
    private readonly Pilha _detalhes = new();
    private readonly TableLayoutPanel _grade = new() { ColumnCount = 2, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink };
    private readonly List<(Label Rotulo, Label Valor)> _celulas = new();
    private readonly Label _tituloTempo = Titulo("Onde vai o tempo");
    private readonly BarraFases _barra = new();
    private readonly Label _legenda = Rotulo(Theme.Muted);
    private readonly Label _golpes = Rotulo(Theme.Muted);
    private readonly Label _tituloMetas = Titulo("Próximo nível");
    private readonly ListView _metas = Tabela(("Alvo", 0), ("Feito", 1), ("Faltam", 1), ("No ritmo", 1));
    private readonly Label _tipo = Rotulo();
    private readonly ListView _consumidos = Tabela(("Consumível", 0), ("Qtd", 1), ("Custo", 1));
    private readonly Label _semConsumiveis = Rotulo(Theme.Muted);
    private readonly Label _tituloAutonomia = Titulo("Autonomia");
    private readonly Label _resumoAutonomia = Rotulo();
    private readonly ListView _autonomia = Tabela(("Item", 0), ("Estoque", 1), ("Uso/h", 1), ("Acaba em", 1));
    private readonly ListView _drops = Tabela(("Drop", 0), ("Qtd", 1), ("1 a cada", 1));
    private readonly Label _rodapeDrops = Rotulo(Theme.Muted);
    private bool _preenchendo;
    private string _texto = "";

    public AbaSessao()
    {
        AutoScroll = true;
        BackColor = Theme.Back;
        ForeColor = Theme.Text;
        _botaoDetalhes.FlatAppearance.BorderColor = Theme.Border;
        _placar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        _placar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        _placar.Controls.Add(_kpis[0], 0, 0);
        _placar.Controls.Add(_kpis[1], 1, 0);
        _placar.Controls.Add(_kpis[2], 0, 1);
        _placar.Controls.Add(_meta, 1, 1);
        var linhaMeta = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = Padding.Empty };
        linhaMeta.Controls.Add(new Label { Text = "até o nv", AutoSize = true, ForeColor = Theme.Muted, Margin = new Padding(0, 6, 2, 0) });
        linhaMeta.Controls.Add(_nivelMeta);
        _meta.TrocarDetalhe(linhaMeta);
        _meta.Definir("Meta do treinador", Formatar.Vazio, null);
        _nivelMeta.ValueChanged += (_, _) =>
        {
            if (!_preenchendo)
                MetaAlterada?.Invoke(_nivelMeta.Value == 0 ? null : (int)_nivelMeta.Value);
        };
        _grade.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        _grade.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        _semConsumiveis.Text = VistaSessao.TextoSemConsumiveis;
        _rodapeDrops.Text = VistaSessao.TextoDropsMercado;
        _botaoDetalhes.CheckedChanged += (_, _) =>
        {
            _detalhes.Visible = _botaoDetalhes.Checked;
            _botaoDetalhes.Text = (_botaoDetalhes.Checked ? "▾" : "▸") + " Detalhes da sessão";
            if (!_preenchendo)
                DetalhesAlternados?.Invoke(_botaoDetalhes.Checked);
        };
        _detalhes.Visible = false;
        foreach (var c in new Control[] { _grade, _tituloTempo, _barra, _legenda, _golpes, _tituloMetas, _metas, _tipo, _consumidos, _semConsumiveis, _tituloAutonomia, _resumoAutonomia, _autonomia, _drops, _rodapeDrops })
            _detalhes.Empilhado(c);
        _fluxo.Empilhado(_hunt);
        _fluxo.Empilhado(_resumo);
        _fluxo.Empilhado(_sazonal);
        _fluxo.Empilhado(_farm);
        _fluxo.Empilhado(_vazio);
        foreach (var a in _alertas)
            _fluxo.Empilhado(a);
        _fluxo.Empilhado(_placar);
        _fluxo.Empilhado(_botaoDetalhes);
        _fluxo.Empilhado(_detalhes);
        Controls.Add(_fluxo);
        Resize += (_, _) => AjustarLargura();
        Mostrar(null, 0);
    }

    public event Action<int?>? MetaAlterada;

    public event Action<bool>? DetalhesAlternados;

    internal string TextoDaAbaSessao => _texto;

    public bool Detalhes
    {
        get => _botaoDetalhes.Checked;
        set
        {
            _preenchendo = true;
            try
            {
                _botaoDetalhes.Checked = value;
            }
            finally
            {
                _preenchendo = false;
            }
        }
    }

    public void Mostrar(ModeloConta? modelo, long agora)
    {
        var v = VistaSessao.Montar(modelo, agora);
        _texto = v.Texto();
        SuspendLayout();
        try
        {
            var temSessao = v.Vazio is null;
            Definir(_vazio, v.Vazio);
            Definir(_hunt, v.Hunt);
            Definir(_resumo, v.Resumo);
            Definir(_sazonal, v.Sazonal);
            Definir(_farm, v.Farm);
            for (var i = 0; i < MaxAlertas; i++)
            {
                var a = i < v.Alertas.Count ? v.Alertas[i] : null;
                Definir(_alertas[i], a?.Texto);
                if (a is not null)
                    _alertas[i].ForeColor = a.Aviso ? Theme.Warn : Theme.Accent;
            }
            _placar.Visible = _botaoDetalhes.Visible = temSessao;
            _detalhes.Visible = temSessao && _botaoDetalhes.Checked;
            if (!temSessao)
                return;
            for (var i = 0; i < _kpis.Length && i < v.Kpis.Count; i++)
            {
                var k = v.Kpis[i];
                _kpis[i].Definir(k.Rotulo, k.Valor, k.Nota, k.Detalhe, k.Dica);
            }
            if (v.Meta is { } meta)
            {
                _meta.Definir(meta.Proximo ? "Meta do treinador (próximo)" : "Meta do treinador", meta.Valor, null);
                if (!_nivelMeta.Focused)
                {
                    _preenchendo = true;
                    try
                    {
                        _nivelMeta.Value = Math.Clamp(meta.Salvo ?? 0, 0, (int)_nivelMeta.Maximum);
                    }
                    finally
                    {
                        _preenchendo = false;
                    }
                }
            }
            MostrarGrade(v.Grade);
            _tituloTempo.Visible = _barra.Visible = _legenda.Visible = v.Tempo.Count > 0;
            _barra.Partes = v.Tempo.Select(p => p.Fracao).ToArray();
            Definir(_legenda, v.Tempo.Count > 0 ? string.Join("   ", v.Tempo.Select(p => $"{p.Rotulo} {p.Pct} ({p.Por})")) : null);
            Definir(_golpes, v.Golpes);
            _tituloMetas.Visible = _metas.Visible = v.Metas.Count > 0;
            Preencher(_metas, v.Metas.Select(m => new[] { m.Alvo, m.Feito, m.Faltam, m.NoRitmo }), null);
            Definir(_tipo, v.Tipo is { } t ? $"Tipo do ativo nesta hunt: {t.Rotulo}{(t.Perigo ? " · apanha forte" : "")}" : null);
            _consumidos.Visible = v.Consumidos.Count > 0;
            _semConsumiveis.Visible = v.Consumidos.Count == 0;
            Preencher(_consumidos, v.Consumidos.Select(c => new[] { c.Nome, c.Qtd, c.Custo }), null);
            _tituloAutonomia.Visible = _autonomia.Visible = v.AutonomiaResumo is not null;
            Definir(_resumoAutonomia, v.AutonomiaResumo);
            _resumoAutonomia.ForeColor = v.AutonomiaAviso ? Theme.Warn : Theme.Muted;
            Preencher(_autonomia, v.Autonomia.Select(l => new[] { l.Item, l.Estoque, l.UsoH, l.AcabaEm }), i => v.Autonomia[i].Nota);
            _drops.Visible = _rodapeDrops.Visible = v.Drops.Count > 0;
            Preencher(_drops, v.Drops.Select(d => new[] { d.Nome, d.Qtd, d.ACada }), null);
        }
        finally
        {
            ResumeLayout(true);
            AjustarLargura();
            _detalhes.Empilhar();
            _fluxo.Empilhar();
        }
    }

    private void MostrarGrade(IReadOnlyList<Metrica> grade)
    {
        while (_celulas.Count < grade.Count)
        {
            var celula = new Panel { Height = 36, Margin = new Padding(2), BackColor = Theme.Bar };
            var rotulo = new Label { Dock = DockStyle.Top, Height = 16, ForeColor = Theme.Muted, Font = new Font(Font.FontFamily, 7.5f), AutoEllipsis = true };
            var valor = new Label { Dock = DockStyle.Fill, Font = new Font(Font.FontFamily, 9.5f, FontStyle.Bold), AutoEllipsis = true };
            celula.Controls.Add(valor);
            celula.Controls.Add(rotulo);
            _grade.Controls.Add(celula, _celulas.Count % 2, _celulas.Count / 2);
            _celulas.Add((rotulo, valor));
        }
        for (var i = 0; i < _celulas.Count; i++)
        {
            var (rotulo, valor) = _celulas[i];
            rotulo.Parent!.Visible = i < grade.Count;
            if (i >= grade.Count)
                continue;
            var m = grade[i];
            if (rotulo.Text != m.Rotulo)
                rotulo.Text = m.Rotulo;
            if (valor.Text != m.Valor)
                valor.Text = m.Valor;
            valor.ForeColor = CoresNota.Texto(m.Nota);
        }
    }

    private void AjustarLargura()
    {
        var largura = Math.Max(120, ClientSize.Width - SystemInformation.VerticalScrollBarWidth - 8);
        foreach (var c in _fluxo.Ordem)
            Encaixar(c, largura);
        foreach (var c in _detalhes.Ordem)
            Encaixar(c, largura);
        foreach (Control c in _grade.Controls)
            c.Width = largura / 2 - 6;
        foreach (var k in _kpis.Append(_meta))
            k.Width = largura / 2 - 6;
    }

    private static void Encaixar(Control c, int largura)
    {
        if (c is Label l)
            l.MaximumSize = new Size(largura, 0);
        else if (c is ListView lv)
        {
            lv.Width = largura;
            var resto = lv.ClientSize.Width - lv.Columns.Cast<ColumnHeader>().Skip(1).Sum(h => h.Width);
            if (lv.Columns.Count > 0)
                lv.Columns[0].Width = Math.Max(80, resto);
        }
        else if (c is BarraFases)
            c.Width = largura;
    }

    private static void Definir(Label l, string? texto)
    {
        l.Visible = !string.IsNullOrEmpty(texto);
        if (l.Text != (texto ?? ""))
            l.Text = texto ?? "";
    }

    private static Label Rotulo(Color? cor = null, bool negrito = false)
    {
        var l = new Label { AutoSize = true, ForeColor = cor ?? Theme.Text, Margin = new Padding(2, 3, 2, 3) };
        if (negrito)
            l.Font = new Font(l.Font, FontStyle.Bold);
        return l;
    }

    private static Label Titulo(string texto)
    {
        var l = Rotulo(negrito: true);
        l.Text = texto;
        l.Margin = new Padding(2, 10, 2, 3);
        return l;
    }

    private static ListView Tabela(params (string Titulo, int Alinhamento)[] colunas)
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
            Margin = new Padding(2, 4, 2, 4),
        };
        foreach (var (titulo, alinhamento) in colunas)
            lv.Columns.Add(titulo, alinhamento == 0 ? 140 : 72, alinhamento == 0 ? HorizontalAlignment.Left : HorizontalAlignment.Right);
        lv.DrawColumnHeader += (_, e) =>
        {
            using var fundo = new SolidBrush(Theme.Back);
            e.Graphics.FillRectangle(fundo, e.Bounds);
            var flags = TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | (e.Header!.TextAlign == HorizontalAlignment.Right ? TextFormatFlags.Right : TextFormatFlags.Left);
            TextRenderer.DrawText(e.Graphics, e.Header.Text, lv.Font, e.Bounds, Theme.Muted, flags);
        };
        lv.DrawSubItem += (_, e) =>
        {
            using var fundo = new SolidBrush(lv.BackColor);
            e.Graphics.FillRectangle(fundo, e.Bounds);
            var alinhamento = lv.Columns[e.ColumnIndex].TextAlign == HorizontalAlignment.Right ? TextFormatFlags.Right : TextFormatFlags.Left;
            var cor = e.SubItem!.ForeColor;
            TextRenderer.DrawText(e.Graphics, e.SubItem.Text, lv.Font, e.Bounds, cor, alinhamento | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        };
        return lv;
    }

    private static void Preencher(ListView lv, IEnumerable<string[]> linhas, Func<int, double?>? notaDaUltima)
    {
        var novas = linhas.ToList();
        var atuais = lv.Items.Cast<ListViewItem>().Select(i => i.SubItems.Cast<ListViewItem.ListViewSubItem>().Select(s => s.Text).ToArray()).ToList();
        if (atuais.Count == novas.Count && atuais.Zip(novas).All(p => p.First.SequenceEqual(p.Second)))
            return;
        lv.BeginUpdate();
        try
        {
            lv.Items.Clear();
            for (var i = 0; i < novas.Count; i++)
            {
                var item = new ListViewItem(novas[i]) { UseItemStyleForSubItems = false };
                foreach (ListViewItem.ListViewSubItem s in item.SubItems)
                    s.ForeColor = Theme.Text;
                if (notaDaUltima is not null)
                    item.SubItems[^1].ForeColor = CoresNota.Texto(notaDaUltima(i));
                lv.Items.Add(item);
            }
            var alturaLinha = lv.Items.Count > 0 ? lv.GetItemRect(0).Height : 18;
            lv.Height = alturaLinha * (novas.Count + 1) + 6;
        }
        finally
        {
            lv.EndUpdate();
        }
    }

    private sealed class Pilha : Panel
    {
        private readonly List<Control> _ordem = new();

        public IReadOnlyList<Control> Ordem => _ordem;

        public void Empilhado(Control c)
        {
            _ordem.Add(c);
            Controls.Add(c);
        }

        protected override void OnLayout(LayoutEventArgs levent)
        {
            base.OnLayout(levent);
            Empilhar();
        }

        public void Empilhar()
        {
            var y = 0;
            foreach (var c in _ordem)
            {
                if (!c.Visible)
                    continue;
                c.Location = new Point(c.Margin.Left, y + c.Margin.Top);
                y += c.Margin.Top + c.Height + c.Margin.Bottom;
            }
            var largura = _ordem.Where(c => c.Visible).Select(c => c.Right + c.Margin.Right).DefaultIfEmpty(0).Max();
            if (Height != y || Width != largura)
                Size = new Size(largura, y);
        }
    }

    private sealed class CartaoKpi : Panel
    {
        private readonly Panel _borda = new() { Dock = DockStyle.Top, Height = 3, BackColor = Theme.Border };
        private readonly Label _rotulo = new() { Dock = DockStyle.Top, Height = 16, ForeColor = Theme.Muted, AutoEllipsis = true };
        private readonly Label _valor = new() { Dock = DockStyle.Top, Height = 24, AutoEllipsis = true };
        private readonly Label _detalhe = new() { Dock = DockStyle.Top, Height = 18, ForeColor = Theme.Muted, AutoEllipsis = true };
        private readonly ToolTip _dica = new();
        private Control _rodape;

        public CartaoKpi()
        {
            Height = 66;
            Margin = new Padding(2);
            BackColor = Theme.Bar;
            _rotulo.Font = new Font(Font.FontFamily, 7.5f);
            _valor.Font = new Font(Font.FontFamily, 12f, FontStyle.Bold);
            _rodape = _detalhe;
            Controls.Add(_detalhe);
            Controls.Add(_valor);
            Controls.Add(_rotulo);
            Controls.Add(_borda);
        }

        public void TrocarDetalhe(Control novo)
        {
            Controls.Remove(_rodape);
            novo.Dock = DockStyle.Top;
            Controls.Add(novo);
            Controls.SetChildIndex(novo, 0);
            _rodape = novo;
            Height = 74;
        }

        public void Definir(string rotulo, string valor, double? nota, string? detalhe = null, string? dica = null)
        {
            if (_rotulo.Text != rotulo)
                _rotulo.Text = rotulo;
            if (_valor.Text != valor)
                _valor.Text = valor;
            var cor = CoresNota.De(nota);
            _valor.ForeColor = cor ?? Theme.Text;
            _borda.BackColor = cor ?? Theme.Border;
            if (detalhe is not null && _detalhe.Text != detalhe)
                _detalhe.Text = detalhe;
            if (_dica.GetToolTip(this) != (dica ?? ""))
            {
                _dica.SetToolTip(this, dica);
                _dica.SetToolTip(_valor, dica);
            }
        }
    }

    private sealed class BarraFases : Control
    {
        private static readonly Color[] Cores = [Theme.Accent, Theme.Warn, Theme.Muted];
        private double[] _partes = [];

        public BarraFases()
        {
            Height = 10;
            Margin = new Padding(2, 2, 2, 4);
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
        }

        public double[] Partes
        {
            get => _partes;
            set
            {
                if (_partes.SequenceEqual(value))
                    return;
                _partes = value;
                Invalidate();
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            using (var fundo = new SolidBrush(Theme.Bar))
                e.Graphics.FillRectangle(fundo, ClientRectangle);
            var x = 0f;
            for (var i = 0; i < _partes.Length; i++)
            {
                var w = (float)(_partes[i] * Width);
                using var pincel = new SolidBrush(Cores[i % Cores.Length]);
                e.Graphics.FillRectangle(pincel, x, 0, w, Height);
                x += w;
            }
        }
    }
}
