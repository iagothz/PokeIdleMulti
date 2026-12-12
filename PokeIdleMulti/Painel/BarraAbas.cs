namespace PokeIdleMulti;

internal sealed class BarraAbas : Control
{
    private const int AlturaLinha = 26;
    private const int Folga = 10;
    private const int Espaco = 2;
    private readonly List<string> _titulos = new();
    private List<Rectangle> _areas = new();
    private int _selecionada;
    private int _sobre = -1;
    private int _larguraMedida = -1;

    public BarraAbas()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        BackColor = Theme.Back;
        ForeColor = Theme.Text;
        Cursor = Cursors.Hand;
        Padding = new Padding(0, 2, 0, 4);
    }

    public event Action<int>? Selecionada;

    public IReadOnlyList<string> Titulos => _titulos;

    public int Indice
    {
        get => _selecionada;
        set
        {
            if (_selecionada == value)
                return;
            _selecionada = value;
            Invalidate();
        }
    }

    public void Definir(IEnumerable<string> titulos)
    {
        _titulos.Clear();
        _titulos.AddRange(titulos);
        _larguraMedida = -1;
        Medir();
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        Medir();
    }

    protected override void OnFontChanged(EventArgs e)
    {
        base.OnFontChanged(e);
        _larguraMedida = -1;
        Medir();
    }

    private void Medir()
    {
        if (Width <= 0 || Width == _larguraMedida)
            return;
        _larguraMedida = Width;
        var larguras = _titulos.Select(t => TextRenderer.MeasureText(t, Font).Width + Folga * 2).ToList();
        var linhas = new List<List<int>> { new() };
        var x = 0;
        for (var i = 0; i < larguras.Count; i++)
        {
            if (x > 0 && x + larguras[i] > Width)
            {
                linhas.Add(new List<int>());
                x = 0;
            }
            linhas[^1].Add(i);
            x += larguras[i] + Espaco;
        }
        var areas = new Rectangle[_titulos.Count];
        var y = Padding.Top;
        foreach (var linha in linhas)
        {
            var natural = linha.Sum(i => larguras[i]) + Espaco * (linha.Count - 1);
            var sobra = linhas.Count > 1 ? Math.Max(0, Width - natural) : 0;
            var extra = linha.Count > 0 ? sobra / linha.Count : 0;
            var resto = linha.Count > 0 ? sobra % linha.Count : 0;
            x = 0;
            for (var k = 0; k < linha.Count; k++)
            {
                var i = linha[k];
                var w = larguras[i] + extra + (k < resto ? 1 : 0);
                areas[i] = new Rectangle(x, y, w, AlturaLinha);
                x += w + Espaco;
            }
            y += AlturaLinha + Espaco;
        }
        _areas = areas.ToList();
        var altura = y - Espaco + Padding.Bottom;
        if (Height != altura)
            Height = altura;
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.Clear(BackColor);
        using (var linha = new Pen(Theme.Border))
            e.Graphics.DrawLine(linha, 0, Height - 1, Width, Height - 1);
        for (var i = 0; i < _areas.Count; i++)
        {
            var r = _areas[i];
            var ativa = i == _selecionada;
            var fundo = ativa ? Theme.AccentDim : i == _sobre ? Theme.Hover : Theme.Bar;
            using (var pincel = new SolidBrush(fundo))
                e.Graphics.FillRectangle(pincel, r);
            if (ativa)
            {
                using var marca = new SolidBrush(Theme.Accent);
                e.Graphics.FillRectangle(marca, r.Left, r.Bottom - 2, r.Width, 2);
            }
            TextRenderer.DrawText(e.Graphics, _titulos[i], Font, r, ativa || i == _sobre ? Theme.Text : Theme.Muted, fundo,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var i = _areas.FindIndex(r => r.Contains(e.Location));
        if (i == _sobre)
            return;
        _sobre = i;
        Invalidate();
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        _sobre = -1;
        Invalidate();
    }

    protected override void OnMouseClick(MouseEventArgs e)
    {
        base.OnMouseClick(e);
        var i = _areas.FindIndex(r => r.Contains(e.Location));
        if (i < 0 || e.Button != MouseButtons.Left)
            return;
        Indice = i;
        Selecionada?.Invoke(i);
    }
}

internal sealed class AbasSemCabecalho : TabControl
{
    private const int TcmAdjustRect = 0x1328;

    public AbasSemCabecalho()
    {
        Multiline = true;
        SizeMode = TabSizeMode.Fixed;
        ItemSize = new Size(1, 1);
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == TcmAdjustRect && !DesignMode)
        {
            m.Result = 1;
            return;
        }
        base.WndProc(ref m);
    }
}
