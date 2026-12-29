namespace PokeIdleMulti;

internal static class ControlesPainel
{
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Control, object> Legiveis = new();

    public static void LegivelQuandoDesligado(Control raiz)
    {
        foreach (Control c in raiz.Controls)
        {
            if (c is Button and not UiButton or CheckBox and not UiSwitch && !Legiveis.TryGetValue(c, out _))
            {
                Legiveis.Add(c, new object());
                c.Paint += PintarDesligado;
                c.EnabledChanged += (_, _) => c.Invalidate();
            }
            if (c.HasChildren)
                LegivelQuandoDesligado(c);
        }
    }

    private static void PintarDesligado(object? origem, PaintEventArgs e)
    {
        if (origem is not Control c || c.Enabled)
            return;
        var fundo = c is Button b && b.BackColor != Color.Transparent ? b.BackColor : Fundo(c);
        if (c is CheckBox caixa)
        {
            var glifo = CheckBoxRenderer.GetGlyphSize(e.Graphics, System.Windows.Forms.VisualStyles.CheckBoxState.UncheckedDisabled).Width + 3;
            var area = new Rectangle(glifo, 0, c.Width - glifo, c.Height);
            using var pincel = new SolidBrush(fundo);
            e.Graphics.FillRectangle(pincel, area);
            TextRenderer.DrawText(e.Graphics, caixa.Text, caixa.Font, area, Theme.Muted, fundo, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak);
            return;
        }
        using (var pincel = new SolidBrush(fundo))
            e.Graphics.FillRectangle(pincel, c.ClientRectangle);
        using (var borda = new Pen(Theme.Border))
            e.Graphics.DrawRectangle(borda, 0, 0, c.Width - 1, c.Height - 1);
        TextRenderer.DrawText(e.Graphics, c.Text, c.Font, c.ClientRectangle, Theme.Muted, fundo, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
    }

    private static Color Fundo(Control c)
    {
        for (var p = c.Parent; p is not null; p = p.Parent)
            if (p.BackColor != Color.Transparent)
                return p.BackColor;
        return Theme.Back;
    }

    public static UiButton Botao(string texto, UiLook aparencia = UiLook.Normal)
    {
        var b = new UiButton(texto, aparencia) { Margin = new Padding(2, 4, 6, 2) };
        b.TextChanged += (_, _) => b.Width = Math.Max(84, TextRenderer.MeasureText(b.Text, b.Font).Width + 28);
        return b;
    }

    public static ListView Tabela(params (string Titulo, int Largura, HorizontalAlignment Alinhamento)[] colunas)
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
            Margin = new Padding(2, 6, 2, 4),
        };
        foreach (var (titulo, largura, alinhamento) in colunas)
            lv.Columns.Add(titulo, largura, alinhamento);
        lv.DrawColumnHeader += (_, e) =>
        {
            using var fundo = new SolidBrush(Theme.Back);
            e.Graphics.FillRectangle(fundo, e.Bounds);
            using var linha = new Pen(Theme.Border);
            e.Graphics.DrawLine(linha, e.Bounds.Left, e.Bounds.Bottom - 1, e.Bounds.Right, e.Bounds.Bottom - 1);
            var flags = TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | (e.Header!.TextAlign == HorizontalAlignment.Right ? TextFormatFlags.Right : TextFormatFlags.Left);
            var area = new Rectangle(e.Bounds.X + 4, e.Bounds.Y, e.Bounds.Width - 8, e.Bounds.Height);
            TextRenderer.DrawText(e.Graphics, e.Header.Text, lv.Font, area, Theme.Muted, flags);
        };
        lv.DrawItem += (_, e) => e.DrawDefault = true;
        lv.DrawSubItem += (_, e) => e.DrawDefault = true;
        return lv;
    }

    public static void Alternavel(ButtonBase b)
    {
        b.FlatStyle = FlatStyle.Flat;
        b.BackColor = Ui.Control;
        b.ForeColor = Theme.Text;
        b.Cursor = Cursors.Hand;
        b.MinimumSize = new Size(0, 28);
        b.FlatAppearance.BorderColor = Theme.Border;
        b.FlatAppearance.MouseOverBackColor = Theme.Hover;
        b.FlatAppearance.MouseDownBackColor = Theme.AccentDim;
        b.FlatAppearance.CheckedBackColor = Theme.AccentDim;
    }

    public static Label Rotulo(Color? cor = null, bool negrito = false)
    {
        var l = new Label { AutoSize = true, ForeColor = cor ?? Theme.Text, Margin = new Padding(2, 3, 2, 3) };
        if (negrito)
            l.Font = new Font(l.Font, FontStyle.Bold);
        return l;
    }

    public static Label Titulo(string texto)
    {
        var l = Rotulo(negrito: true);
        l.Text = texto;
        l.Margin = new Padding(2, 10, 2, 3);
        return l;
    }

    public static void Definir(Label l, string? texto)
    {
        l.Visible = !string.IsNullOrEmpty(texto);
        if (l.Text != (texto ?? ""))
            l.Text = texto ?? "";
    }

    public static void Encaixar(Control c, int largura)
    {
        if (c is Label l)
        {
            if (l.MaximumSize.Width != largura)
                l.MaximumSize = new Size(largura, 0);
        }
        else if (c is ListView lv)
        {
            if (lv.Width != largura)
                lv.Width = largura;
            if (lv.Columns.Count == 0)
                return;
            var resto = Math.Max(80, lv.ClientSize.Width - lv.Columns.Cast<ColumnHeader>().Skip(1).Sum(h => h.Width));
            if (lv.Columns[0].Width != resto)
                lv.Columns[0].Width = resto;
        }
        else if (c is IEncaixavel e)
            e.Encaixar(largura);
    }
}

internal interface IEncaixavel
{
    void Encaixar(int largura);
}

internal class Pilha : Panel
{
    private readonly List<Control> _ordem = new();

    public IReadOnlyList<Control> Ordem => _ordem;

    public int? LarguraFixa { get; set; }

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
        var y = Padding.Top;
        foreach (var c in _ordem)
        {
            if (!c.Visible)
                continue;
            c.Location = new Point(Padding.Left + c.Margin.Left, y + c.Margin.Top);
            y += c.Margin.Top + c.Height + c.Margin.Bottom;
        }
        y += Padding.Bottom;
        var largura = LarguraFixa ?? _ordem.Where(c => c.Visible).Select(c => c.Right + c.Margin.Right).DefaultIfEmpty(0).Max() + Padding.Right;
        if (Height != y || Width != largura)
            Size = new Size(largura, y);
    }
}
