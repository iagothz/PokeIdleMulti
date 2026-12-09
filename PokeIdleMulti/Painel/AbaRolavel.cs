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

    protected static Button Botao(string texto) => new() { Text = texto, AutoSize = true, FlatStyle = FlatStyle.Flat, ForeColor = Theme.Text, Margin = new Padding(2, 4, 2, 2) };

    protected static TextBox Campo(int largura = 60) => new() { Width = largura, BackColor = Theme.Bar, ForeColor = Theme.Text, BorderStyle = BorderStyle.FixedSingle };

    protected static ComboBox Combo(int largura) => new() { DropDownStyle = ComboBoxStyle.DropDownList, FlatStyle = FlatStyle.Flat, Width = largura, BackColor = Theme.Bar, ForeColor = Theme.Text };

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
            Margin = new Padding(2, 6, 2, 4),
        };
        foreach (var (titulo, largura, alinhamento) in colunas)
            lv.Columns.Add(titulo, largura, alinhamento);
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
        string.Join("\t", i.SubItems.Cast<ListViewItem.ListViewSubItem>().Select(s => s.Text)) + "\t" + i.ForeColor.ToArgb();
}
