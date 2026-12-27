using System.Drawing.Drawing2D;
using PokeIdleDeck.Painel.Apresentacao;

namespace PokeIdleMulti;

internal sealed class ListaCanais : Control, IEncaixavel
{
    private const TextFormatFlags Base = TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding;
    private const TextFormatFlags Medida = TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding;
    private const TextFormatFlags Esquerda = Base | TextFormatFlags.Left;
    private const TextFormatFlags Direita = Base | TextFormatFlags.Right;
    private const TextFormatFlags Centro = Base | TextFormatFlags.HorizontalCenter;
    private readonly Font _negrito;
    private readonly Font _pequena;
    private readonly List<Rectangle> _areas = new();
    private IReadOnlyList<LinhaCanalLive> _linhas = [];
    private string? _selecionado;
    private int _sobre = -1;
    private bool _sobreBotao;

    public ListaCanais()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
        Font = Ui.Font;
        BackColor = Theme.Back;
        ForeColor = Theme.Text;
        Margin = new Padding(2, 2, 2, 6);
        TabStop = true;
        _negrito = new Font(Font, FontStyle.Bold);
        _pequena = new Font(Font.FontFamily, Math.Max(7f, Font.SizeInPoints - 1));
    }

    public Func<Uri, Image?>? Foto { get; set; }

    public event Action<LinhaCanalLive, Point>? MenuPedido;

    public void Definir(IReadOnlyList<LinhaCanalLive> linhas)
    {
        _linhas = linhas;
        if (Selecionada() < 0)
            _selecionado = null;
        AccessibleDescription = string.Join("; ", linhas.Select(l => $"{l.Nome}, {l.Estado}, {l.Saldo}"));
        Visible = linhas.Count > 0;
        Medir();
        Invalidate();
    }

    public void Encaixar(int largura)
    {
        if (Width != largura)
            Width = largura;
        Medir();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _negrito.Dispose();
            _pequena.Dispose();
        }
        base.Dispose(disposing);
    }

    protected override bool IsInputKey(Keys keyData) => keyData is Keys.Up or Keys.Down or Keys.Enter || base.IsInputKey(keyData);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (_linhas.Count == 0)
            return;
        var atual = Selecionada();
        if (e.KeyCode is Keys.Up or Keys.Down)
        {
            _selecionado = _linhas[Math.Clamp(atual + (e.KeyCode == Keys.Down ? 1 : -1), 0, _linhas.Count - 1)].Canal;
            e.Handled = true;
            Invalidate();
        }
        else if (e.KeyCode is Keys.Enter or Keys.Apps && atual >= 0)
        {
            e.Handled = true;
            PedirMenu(atual);
        }
    }

    protected override void OnGotFocus(EventArgs e)
    {
        base.OnGotFocus(e);
        if (Selecionada() < 0 && _linhas.Count > 0)
            _selecionado = _linhas[0].Canal;
        Invalidate();
    }

    protected override void OnLostFocus(EventArgs e)
    {
        base.OnLostFocus(e);
        Invalidate();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var linha = _areas.FindIndex(a => a.Contains(e.Location));
        var botao = linha >= 0 && Botao(_areas[linha]).Contains(e.Location);
        if (linha == _sobre && botao == _sobreBotao)
            return;
        (_sobre, _sobreBotao) = (linha, botao);
        Cursor = botao ? Cursors.Hand : Cursors.Default;
        Invalidate();
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        (_sobre, _sobreBotao) = (-1, false);
        Invalidate();
    }

    protected override void OnMouseClick(MouseEventArgs e)
    {
        base.OnMouseClick(e);
        var linha = _areas.FindIndex(a => a.Contains(e.Location));
        if (linha < 0)
            return;
        _selecionado = _linhas[linha].Canal;
        Invalidate();
        if (e.Button == MouseButtons.Right)
            MenuPedido?.Invoke(_linhas[linha], e.Location);
        else if (e.Button == MouseButtons.Left && Botao(_areas[linha]).Contains(e.Location))
            PedirMenu(linha);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.Clear(BackColor);
        for (var i = 0; i < _linhas.Count && i < _areas.Count; i++)
            if (e.ClipRectangle.IntersectsWith(_areas[i]))
                Pintar(e.Graphics, _linhas[i], _areas[i], i);
    }

    internal static Color Cor(TomLive tom) => tom switch
    {
        TomLive.Apagado => Theme.Muted,
        TomLive.Bom => Theme.Ok,
        TomLive.Aviso => Theme.Warn,
        TomLive.Ruim => Theme.Bad,
        _ => Theme.Text,
    };

    private void PedirMenu(int linha)
    {
        var botao = Botao(_areas[linha]);
        MenuPedido?.Invoke(_linhas[linha], new Point(botao.Left, botao.Bottom));
    }

    private int E(int valor) => LogicalToDeviceUnits(valor);

    private int Selecionada()
    {
        for (var i = 0; i < _linhas.Count; i++)
            if (_linhas[i].Canal == _selecionado)
                return i;
        return -1;
    }

    private Rectangle Botao(Rectangle area) => new(area.Right - E(32), area.Y + E(4), E(28), E(22));

    private void Medir()
    {
        _areas.Clear();
        var y = 0;
        foreach (var linha in _linhas)
        {
            var altura = E(14) + Font.Height * 2 + E(4) + (linha.Progresso is null ? 0 : E(9)) + (linha.Etiquetas.Count == 0 ? 0 : _pequena.Height + E(8));
            altura = Math.Max(altura, E(46));
            _areas.Add(new Rectangle(0, y, Width, altura));
            y += altura + E(4);
        }
        y = Math.Max(1, y);
        if (Height != y)
            Height = y;
    }

    private void Pintar(Graphics g, LinhaCanalLive linha, Rectangle area, int indice)
    {
        using (var fundo = new SolidBrush(indice == _sobre ? Theme.Hover : Theme.Bar))
            g.FillRectangle(fundo, area);
        if (Focused && linha.Canal == _selecionado)
        {
            using var foco = new Pen(Theme.Accent);
            g.DrawRectangle(foco, area.X, area.Y, area.Width - 1, area.Height - 1);
        }
        var foto = new Rectangle(area.X + E(8), area.Y + E(7), E(32), E(32));
        PintarFoto(g, linha, foto);
        var botao = Botao(area);
        if (indice == _sobre && _sobreBotao)
        {
            using var fundo = new SolidBrush(Theme.AccentDim);
            g.FillRectangle(fundo, botao);
        }
        PintarPontos(g, botao);

        var x = foto.Right + E(10);
        var fim = area.Right - E(10);
        var topo = new Rectangle(x, area.Y + E(6), Math.Max(1, botao.Left - E(6) - x), Font.Height);
        var larguraEstado = Math.Min(Largura(g, linha.Estado, Font), topo.Width * 3 / 5);
        TextRenderer.DrawText(g, linha.Estado, Font, new Rectangle(topo.Right - larguraEstado, topo.Y, larguraEstado, topo.Height), Cor(linha.TomEstado), Direita);
        TextRenderer.DrawText(g, linha.Nome, _negrito, new Rectangle(topo.X, topo.Y, Math.Max(1, topo.Width - larguraEstado - E(8)), topo.Height), linha.Aberta ? Theme.Text : Theme.Muted, Esquerda);

        var y = topo.Bottom + E(4);
        var larguraGanho = linha.Ganho is null ? 0 : Largura(g, linha.Ganho, Font);
        if (linha.Ganho is not null)
            TextRenderer.DrawText(g, linha.Ganho, Font, new Rectangle(fim - larguraGanho, y, larguraGanho, Font.Height), Theme.Ok, Direita);
        TextRenderer.DrawText(g, linha.Saldo, Font, new Rectangle(x, y, Math.Max(1, fim - x - larguraGanho - E(8)), Font.Height), Cor(linha.TomSaldo), Esquerda);
        y += Font.Height;
        if (linha.Progresso is double progresso)
        {
            PintarBarra(g, new Rectangle(x, y + E(4), Math.Max(1, fim - x), E(4)), progresso);
            y += E(9);
        }
        PintarEtiquetas(g, linha.Etiquetas, x, y + E(4), fim);
    }

    private void PintarPontos(Graphics g, Rectangle botao)
    {
        var estado = g.Save();
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using var tinta = new SolidBrush(Theme.Text);
        var lado = E(3);
        var passo = E(6);
        var x = botao.X + (botao.Width - lado) / 2 - passo;
        for (var i = 0; i < 3; i++)
            g.FillEllipse(tinta, x + i * passo, botao.Y + (botao.Height - lado) / 2, lado, lado);
        g.Restore(estado);
    }

    private int Largura(Graphics g, string texto, Font fonte) => TextRenderer.MeasureText(g, texto, fonte, new Size(int.MaxValue, int.MaxValue), Medida).Width + E(2);

    private static void PintarBarra(Graphics g, Rectangle trilho, double progresso)
    {
        using (var fundo = new SolidBrush(Theme.Border))
            g.FillRectangle(fundo, trilho);
        using var cheio = new SolidBrush(progresso >= 1 ? Theme.Ok : Theme.Accent);
        g.FillRectangle(cheio, trilho.X, trilho.Y, (int)(trilho.Width * progresso), trilho.Height);
    }

    private void PintarEtiquetas(Graphics g, IReadOnlyList<EtiquetaLive> etiquetas, int x, int y, int fim)
    {
        foreach (var etiqueta in etiquetas)
        {
            if (x >= fim)
                return;
            var caixa = new Rectangle(x, y, Math.Min(Largura(g, etiqueta.Texto, _pequena) + E(12), fim - x), _pequena.Height + E(2));
            using (var borda = new Pen(Cor(etiqueta.Tom)))
                g.DrawRectangle(borda, caixa.X, caixa.Y, caixa.Width - 1, caixa.Height - 1);
            TextRenderer.DrawText(g, etiqueta.Texto, _pequena, new Rectangle(caixa.X + E(6), caixa.Y, Math.Max(1, caixa.Width - E(8)), caixa.Height), Cor(etiqueta.Tom), Esquerda);
            x += caixa.Width + E(6);
        }
    }

    private void PintarFoto(Graphics g, LinhaCanalLive linha, Rectangle area)
    {
        var estado = g.Save();
        g.SmoothingMode = SmoothingMode.AntiAlias;
        if (linha.Foto is { } endereco && Foto?.Invoke(endereco) is { } imagem)
        {
            using var textura = new TextureBrush(imagem);
            textura.TranslateTransform(area.X, area.Y);
            textura.ScaleTransform((float)area.Width / imagem.Width, (float)area.Height / imagem.Height);
            g.InterpolationMode = InterpolationMode.HighQualityBilinear;
            g.FillEllipse(textura, area);
        }
        else
        {
            using (var fundo = new SolidBrush(Theme.AccentDim))
                g.FillEllipse(fundo, area);
            TextRenderer.DrawText(g, linha.Nome.EnumerateRunes().First().ToString().ToUpperInvariant(), _negrito, area, Theme.Text, Centro);
        }
        if (linha.Aberta)
        {
            using var anel = new Pen(Theme.Ok, E(2));
            g.DrawEllipse(anel, area);
        }
        g.Restore(estado);
    }
}
