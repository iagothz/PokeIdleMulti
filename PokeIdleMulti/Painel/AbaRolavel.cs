using PokeIdleDeck.Painel.Registro;
using static PokeIdleMulti.ControlesPainel;

namespace PokeIdleMulti;

internal abstract class AbaRolavel : UserControl
{
    protected AbaRolavel()
    {
        AutoScroll = true;
        BackColor = Theme.Back;
        ForeColor = Theme.Text;
        Controls.Add(Fluxo);
        Resize += (_, _) => AjustarLargura();
    }

    protected Pilha Fluxo { get; } = new() { Location = new Point(0, 0) };

    internal string TextoDaAba { get; private protected set; } = "";

    internal ILogPainel? Log { get; set; }

    protected static string? AvisoConsulta<T>(PokeIdleDeck.Painel.Conta.ConsultaDaAba<T> pedidos, bool logado) =>
        PokeIdleDeck.Painel.Apresentacao.TextosConsulta.Aviso(logado, pedidos.Respondeu, pedidos.Falhou);

    protected void Redesenhar(Action preencher)
    {
        SuspendLayout();
        try
        {
            preencher();
        }
        finally
        {
            ResumeLayout(true);
            LegivelQuandoDesligado(this);
            AjustarLargura();
            Fluxo.Empilhar();
        }
    }

    protected void AjustarLargura()
    {
        var largura = Math.Max(160, ClientSize.Width - SystemInformation.VerticalScrollBarWidth - 8);
        foreach (var c in Fluxo.Ordem)
            Encaixar(c, largura);
    }

    protected static Button Botao(string texto) => ControlesPainel.Botao(texto);

    protected static TextBox Campo(int largura = 60) => new() { Width = largura, BackColor = Theme.Bar, ForeColor = Theme.Text, BorderStyle = BorderStyle.FixedSingle };

    protected static ComboBox Combo(int largura) => new UiSelect { Width = largura, Margin = new Padding(2, 2, 2, 2) };

    protected static FlowLayoutPanel Linha() => new() { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = false, Margin = new Padding(2, 2, 2, 2) };

    protected static ListView Tabela(params (string Titulo, int Largura, HorizontalAlignment Alinhamento)[] colunas)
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

    protected static void Preencher(ListView lv, IReadOnlyList<ListViewItem> itens)
    {
        var atual = lv.Items.Cast<ListViewItem>().Select(Chave);
        var novo = itens.Select(Chave);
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

    protected static void Preencher(ListView lv, IEnumerable<string[]> linhas) =>
        Preencher(lv, linhas.Select(l => new ListViewItem(l)).ToList());

    private static string Chave(ListViewItem i) =>
        string.Join("\t", i.SubItems.Cast<ListViewItem.ListViewSubItem>().Select(s => s.Text)) + "\t" + i.ForeColor.ToArgb() + "\t" + (i.Tag as PokeIdleDeck.Painel.Apresentacao.LinhaOportunidadeVista)?.Confirmacao + (i.Tag as PokeIdleDeck.Painel.Apresentacao.LinhaOportunidadeVista)?.Id;
}
