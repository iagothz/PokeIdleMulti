namespace PokeIdleMulti;

internal static class ControlesPainel
{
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
