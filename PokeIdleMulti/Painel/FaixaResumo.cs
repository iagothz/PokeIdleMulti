using PokeIdleDeck.Painel.Apresentacao;
using PokeIdleDeck.Painel.Conta;

namespace PokeIdleMulti;

internal sealed class FaixaResumo : UserControl
{
    private readonly Label[] _rotulos = new Label[4];
    private readonly Label[] _valores = new Label[4];

    public FaixaResumo()
    {
        Height = 40;
        BackColor = Theme.Bar;
        Cursor = Cursors.Hand;
        var grade = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 4, RowCount = 2, BackColor = Theme.Bar };
        for (var i = 0; i < 4; i++)
        {
            grade.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25));
            _rotulos[i] = new Label { Dock = DockStyle.Fill, ForeColor = Theme.Muted, Font = new Font(Font.FontFamily, 7.5f), TextAlign = ContentAlignment.BottomCenter, AutoEllipsis = true };
            _valores[i] = new Label { Dock = DockStyle.Fill, ForeColor = Theme.Text, Font = new Font(Font.FontFamily, 8.5f, FontStyle.Bold), TextAlign = ContentAlignment.TopCenter, AutoEllipsis = true };
            grade.Controls.Add(_rotulos[i], i, 0);
            grade.Controls.Add(_valores[i], i, 1);
            _rotulos[i].Click += (_, _) => Clicada?.Invoke();
            _valores[i].Click += (_, _) => Clicada?.Invoke();
        }
        grade.RowStyles.Add(new RowStyle(SizeType.Percent, 45));
        grade.RowStyles.Add(new RowStyle(SizeType.Percent, 55));
        grade.Click += (_, _) => Clicada?.Invoke();
        Controls.Add(grade);
        Mostrar(null);
    }

    public event Action? Clicada;

    internal string TextoDaFaixa => string.Join(" | ", _rotulos.Zip(_valores, (r, v) => $"{r.Text}: {v.Text}"));

    public void Mostrar(ModeloConta? modelo)
    {
        var itens = VistaSessao.Faixa(modelo);
        for (var i = 0; i < itens.Count && i < 4; i++)
        {
            if (_rotulos[i].Text != itens[i].Rotulo)
                _rotulos[i].Text = itens[i].Rotulo;
            if (_valores[i].Text != itens[i].Valor)
                _valores[i].Text = itens[i].Valor;
        }
    }
}
