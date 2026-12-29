using PokeIdleDeck.Painel.Apresentacao;
using PokeIdleDeck.Painel.Conta;
using static PokeIdleMulti.ControlesPainel;

namespace PokeIdleMulti;

internal sealed class AbaTopCatch : UserControl
{
    private const int MaxLinhasPlacar = 4;
    private readonly Pilha _fluxo = new() { Location = new Point(0, 0) };
    private readonly Label[] _placar = Enumerable.Range(0, MaxLinhasPlacar).Select(i => Rotulo(i == 1 ? Theme.Muted : null, negrito: i == 0)).ToArray();
    private readonly Button _atualizar = Botao("Atualizar");
    private readonly Label _tituloOnde = Titulo("Onde pegar");
    private readonly Label _resumoOnde = Rotulo(Theme.Muted);
    private readonly ListView _alvos = Tabela(("Hunt", 140, HorizontalAlignment.Left), ("Nível", 50, HorizontalAlignment.Right), ("Falta pegar", 200, HorizontalAlignment.Left));
    private readonly Label _maisAlvos = Rotulo(Theme.Muted);
    private readonly ListView _shinies = Tabela(("Hunt", 140, HorizontalAlignment.Left), ("Quando", 90, HorizontalAlignment.Left), ("Bolas", 50, HorizontalAlignment.Right), ("Resultado", 100, HorizontalAlignment.Left));
    private readonly Label _semShinies = Rotulo(Theme.Muted);
    private readonly Label _tituloNunca = Titulo("Shiny visto e nunca capturado");
    private readonly Label _nunca = Rotulo();

    public AbaTopCatch()
    {
        AutoScroll = true;
        BackColor = Theme.Back;
        ForeColor = Theme.Text;
        _fluxo.Empilhado(Titulo("Top Catch da semana"));
        foreach (var l in _placar)
            _fluxo.Empilhado(l);
        _fluxo.Empilhado(_atualizar);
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
        Resize += (_, _) => AjustarLargura();
        Mostrar(null, 0);
    }

    public event Action? AtualizarPedido;

    internal string TextoDaAba { get; private set; } = "";

    public void Mostrar(ModeloConta? modelo, long agora)
    {
        var v = modelo is null ? null : VistaTopCatch.Montar(modelo, agora);
        SuspendLayout();
        try
        {
            var placar = v?.Placar ?? new[] { VistaTopCatch.TextoSemLogin };
            for (var i = 0; i < MaxLinhasPlacar; i++)
                Definir(_placar[i], i < placar.Count ? placar[i] : null);
            _atualizar.Visible = modelo?.TopCatch is not null;
            MostrarOndePegar(v?.OndePegar);
            MostrarShinies(v?.Shinies);
            TextoDaAba = v is null ? string.Join("\n", placar) : string.Join("\n", v.Placar.Append(v.OndePegar.Resumo).Concat(v.OndePegar.Linhas.Select(l => $"{l.Hunt} {l.Nivel} {l.Faltam}")));
        }
        finally
        {
            ResumeLayout(true);
            AjustarLargura();
            _fluxo.Empilhar();
        }
    }

    private void MostrarOndePegar(SecaoOndePegar? o)
    {
        var visivel = o is { Visivel: true };
        _tituloOnde.Visible = visivel;
        Definir(_resumoOnde, visivel ? o!.Resumo : null);
        Preencher(_alvos, visivel ? o!.Linhas.Select(l => new ListViewItem([l.Hunt, l.Nivel, l.Faltam]) { ForeColor = Theme.Text }).ToList() : []);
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

    private static Button Botao(string texto) => ControlesPainel.Botao(texto);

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
