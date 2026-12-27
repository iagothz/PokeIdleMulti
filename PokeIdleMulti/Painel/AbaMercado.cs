using PokeIdleDeck.Painel.Apresentacao;
using PokeIdleDeck.Painel.Conta;
using PokeIdleDeck.Painel.Dominio;
using static PokeIdleMulti.ControlesPainel;

namespace PokeIdleMulti;

internal sealed class AbaMercado : AbaRolavel
{
    private readonly Label _vazio = Rotulo(Theme.Muted);
    private readonly FlowLayoutPanel _controles = Linha();
    private readonly Button _botao = Botao(VistaMercado.TextoVarrer);
    private readonly Label _progresso = Rotulo(Theme.Muted);
    private readonly Label _avisoRmt = Rotulo(Theme.Warn);
    private readonly Label _aviso = Rotulo(Theme.Warn);
    private readonly TableLayoutPanel _campos = new() { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, ColumnCount = 2, Margin = new Padding(2, 6, 2, 4) };
    private readonly Dictionary<CampoMercado, TextBox> _caixas = new();
    private readonly Label _tituloPreferencias = Titulo("Preferências da varredura");
    private readonly Label _tituloOportunidades = Titulo("Oportunidades");
    private readonly Label _instrucao = Rotulo(Theme.Muted);
    private readonly Label _totais = Rotulo(Theme.Muted);
    private readonly ListView _oportunidades = Tabela(("Espécie", 130, HorizontalAlignment.Left), ("Preço", 50, HorizontalAlignment.Right), ("Justo", 54, HorizontalAlignment.Right), ("Fonte", 110, HorizontalAlignment.Left), ("Margem", 62, HorizontalAlignment.Right), ("%", 44, HorizontalAlignment.Right), ("", 64, HorizontalAlignment.Left));
    private readonly Label _tituloCompra = Titulo(VistaMercado.TituloCompra);
    private readonly UiSwitch _comprarSozinho = new(VistaMercado.TextoChaveCompra) { Margin = new Padding(2, 4, 2, 2) };
    private readonly TableLayoutPanel _camposCompra = new() { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, ColumnCount = 2, Margin = new Padding(2, 2, 2, 4) };
    private readonly Label _textoCompra = Rotulo(Theme.Destaque);
    private readonly Label _mensagemCompra = Rotulo(Theme.Warn);
    private readonly Label _ajudaCompra = Rotulo(Theme.Muted);
    private readonly Label _tituloCompras = Titulo(VistaMercado.TituloCompras);
    private readonly Label _compras = Rotulo();
    private readonly Label _semOportunidades = Rotulo(Theme.Muted);
    private readonly Label _tituloSumidos = Titulo(VistaMercado.TituloSumidos);
    private readonly Label _sumidos = Rotulo();
    private const int ColunaComprar = 6;
    private const int LarguraComJusto = 500;
    private static readonly (int Coluna, int Largura)[] ColunasDoJusto = [(2, 54), (3, 110)];
    private bool _preenchendo;
    private bool _podiaComprar;
    private ModeloConta? _modelo;
    private VistaMercado? _vista;
    private string? _nickDaEdicao;

    public AbaMercado()
    {
        _controles.Controls.Add(_botao);
        _controles.Controls.Add(_progresso);
        _progresso.Margin = new Padding(4, 8, 2, 2);
        MontarCampos(_campos, VistaMercado.Campos);
        MontarCampos(_camposCompra, VistaMercado.CamposCompra);
        foreach (var c in new Control[] { _vazio, _controles, _avisoRmt, _aviso, _mensagemCompra, _tituloOportunidades, _instrucao, _totais, _oportunidades, _semOportunidades, _tituloCompra, _comprarSozinho, _camposCompra, _textoCompra, _ajudaCompra, _tituloCompras, _compras, _tituloPreferencias, _campos, _tituloSumidos, _sumidos })
            Fluxo.Empilhado(c);
        _ajudaCompra.Text = VistaMercado.TextoAjudaCompra;
        _oportunidades.ShowItemToolTips = true;
        _oportunidades.Resize += (_, _) => MostrarJustoSeCouber();
        _oportunidades.DrawItem += (_, e) => e.DrawDefault = false;
        _oportunidades.DrawSubItem += PintarBotaoComprar;
        _oportunidades.MouseMove += (_, e) => _oportunidades.Cursor = LinhaDoBotao(e.Location) is not null && _vista?.PodeComprar == true ? Cursors.Hand : Cursors.Default;
        _oportunidades.MouseClick += (_, e) =>
        {
            if (e.Button == MouseButtons.Left && LinhaDoBotao(e.Location) is { } linha)
                Comprar(linha);
        };
        _oportunidades.KeyDown += (_, e) =>
        {
            if (e.KeyCode != Keys.Enter || _oportunidades.SelectedItems.Count == 0 || _oportunidades.SelectedItems[0].Tag is not LinhaOportunidadeVista linha)
                return;
            e.Handled = true;
            Comprar(linha);
        };
        _comprarSozinho.CheckedChanged += (_, _) => MudarCompraAutomatica();
        _botao.Click += (_, _) =>
        {
            if (_vista?.Varrendo == true)
                PararPedido?.Invoke(_modelo?.Nick);
            else
                VarrerPedido?.Invoke(_modelo?.Nick);
        };
        Redesenhar(() => PreencherVista(VistaMercado.Montar(null, TimeZoneInfo.Local)));
    }

    public event Action<string, double, string?>? ComprarPedido;

    public event Action<string?>? VarrerPedido;

    public event Action<string?>? PararPedido;

    public event Action<Func<PreferenciasMercado, PreferenciasMercado>, string?>? PreferenciasAlteradas;

    internal bool MostraJusto => ColunasDoJusto.All(c => _oportunidades.Columns[c.Coluna].Width > 0);

    internal bool ColunasCabem => _oportunidades.Columns.Cast<ColumnHeader>().Sum(c => c.Width) <= _oportunidades.ClientSize.Width;

    internal void RolarAteCompra() => AutoScrollPosition = new Point(0, Math.Max(0, Fluxo.Top - AutoScrollPosition.Y + _tituloCompra.Top - 8));

    private void MostrarJustoSeCouber()
    {
        var cabe = _oportunidades.Width >= LarguraComJusto;
        foreach (var (coluna, largura) in ColunasDoJusto)
        {
            var alvo = cabe ? largura : 0;
            if (_oportunidades.Columns[coluna].Width != alvo)
                _oportunidades.Columns[coluna].Width = alvo;
        }
    }

    private LinhaOportunidadeVista? LinhaDoBotao(Point ponto)
    {
        var alvo = _oportunidades.HitTest(ponto);
        return alvo.Item is { Tag: LinhaOportunidadeVista linha } item && alvo.SubItem is { } celula && item.SubItems.IndexOf(celula) == ColunaComprar ? linha : null;
    }

    private void Comprar(LinhaOportunidadeVista linha)
    {
        if (_vista?.PodeComprar != true)
            return;
        var nick = _modelo?.Nick;
        if (DeckBox.Confirm(FindForm(), linha.Confirmacao, VistaMercado.TituloConfirmarCompra, VistaMercado.TextoComprar, danger: true))
            ComprarPedido?.Invoke(linha.Id, linha.Preco, nick);
    }

    private void MudarCompraAutomatica()
    {
        if (_preenchendo)
            return;
        var ligar = _comprarSozinho.Checked;
        var nick = _modelo?.Nick;
        if (ligar && !DeckBox.Confirm(FindForm(), VistaMercado.TextoConfirmarChave, VistaMercado.TituloConfirmarChave, VistaMercado.VerboConfirmarChave, danger: true))
        {
            _preenchendo = true;
            _comprarSozinho.Checked = false;
            _preenchendo = false;
            return;
        }
        PreferenciasAlteradas?.Invoke(p => p with { CompraAutomatica = ligar }, nick);
    }

    private void PintarBotaoComprar(object? origem, DrawListViewSubItemEventArgs e)
    {
        if (e.ColumnIndex != ColunaComprar)
            return;
        e.DrawDefault = false;
        var ativo = _vista?.PodeComprar == true;
        using (var fundo = new SolidBrush(_oportunidades.BackColor))
            e.Graphics.FillRectangle(fundo, e.Bounds);
        var area = new Rectangle(e.Bounds.X + 6, e.Bounds.Y + 1, e.Bounds.Width - 8, e.Bounds.Height - 3);
        using (var pincel = new SolidBrush(ativo ? Theme.AccentDim : Ui.Control))
            e.Graphics.FillRectangle(pincel, area);
        using (var borda = new Pen(Theme.Border))
            e.Graphics.DrawRectangle(borda, area);
        TextRenderer.DrawText(e.Graphics, VistaMercado.TextoComprar, _oportunidades.Font, area, ativo ? Theme.Text : Theme.Muted, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
    }

    private void MontarCampos(TableLayoutPanel painel, IReadOnlyList<(CampoMercado Campo, string Rotulo)> campos)
    {
        for (var i = 0; i < campos.Count; i++)
        {
            var (campo, rotulo) = campos[i];
            var caixa = Campo(120);
            caixa.AccessibleName = rotulo;
            caixa.Enter += (_, _) => _nickDaEdicao = _modelo?.Nick;
            caixa.Leave += (_, _) => Confirmar(campo, caixa);
            caixa.KeyDown += (_, e) =>
            {
                if (e.KeyCode != Keys.Enter)
                    return;
                e.SuppressKeyPress = true;
                Confirmar(campo, caixa);
            };
            _caixas[campo] = caixa;
            painel.Controls.Add(new Label { Text = rotulo, AutoSize = true, ForeColor = Theme.Muted, Margin = new Padding(0, 6, 12, 0) }, 0, i);
            painel.Controls.Add(caixa, 1, i);
        }
    }

    public void Mostrar(ModeloConta? modelo)
    {
        _modelo = modelo;
        var v = VistaMercado.Montar(modelo?.Mercado, TimeZoneInfo.Local);
        Redesenhar(() => PreencherVista(v));
    }

    private void Confirmar(CampoMercado campo, TextBox caixa)
    {
        if (_modelo?.Mercado?.Prefs is not { } atual)
            return;
        var texto = caixa.Text;
        if (VistaMercado.ValorCampo(atual, campo) == VistaMercado.ValorCampo(VistaMercado.AplicarCampo(atual, campo, texto), campo))
        {
            caixa.Text = VistaMercado.ValorCampo(atual, campo);
            return;
        }
        PreferenciasAlteradas?.Invoke(p => VistaMercado.AplicarCampo(p, campo, texto), _nickDaEdicao ?? _modelo.Nick);
        caixa.Text = VistaMercado.ValorCampo(VistaMercado.AplicarCampo(atual, campo, texto), campo);
    }

    private void PreencherVista(VistaMercado v)
    {
        _vista = v;
        TextoDaAba = string.Join("\n", v.Textos());
        var tem = v.Vazio is null;
        Definir(_vazio, v.Vazio);
        _controles.Visible = tem;
        if (_botao.Text != v.Botao)
            _botao.Text = v.Botao;
        Definir(_progresso, v.Progresso);
        Definir(_avisoRmt, v.AvisoRmt);
        Definir(_aviso, v.Aviso);
        _campos.Visible = _tituloPreferencias.Visible = _tituloOportunidades.Visible = tem;
        if (_modelo?.Mercado?.Prefs is { } p)
            foreach (var (campo, caixa) in _caixas)
                if (!caixa.Focused && caixa.Text != VistaMercado.ValorCampo(p, campo))
                    caixa.Text = VistaMercado.ValorCampo(p, campo);
        _tituloCompra.Visible = _comprarSozinho.Visible = _camposCompra.Visible = _ajudaCompra.Visible = tem;
        Definir(_textoCompra, v.TextoCompra);
        Definir(_mensagemCompra, v.MensagemCompra);
        _tituloCompras.Visible = v.Compras.Count > 0;
        Definir(_compras, v.Compras.Count > 0 ? string.Join("\n", v.Compras) : null);
        _preenchendo = true;
        _comprarSozinho.Checked = _modelo?.Mercado?.Prefs.CompraAutomatica == true;
        _preenchendo = false;
        if (_podiaComprar != v.PodeComprar)
        {
            _podiaComprar = v.PodeComprar;
            _oportunidades.Invalidate();
        }
        Definir(_instrucao, v.Instrucao);
        Definir(_totais, v.Totais);
        Preencher(_oportunidades, v.Oportunidades.Select(o => new ListViewItem(
        [
            $"{o.Celulas[0]} · nv {o.Celulas[1]}",
            o.Celulas[5],
            o.Celulas[6],
            o.FonteCurta,
            o.Celulas[8],
            o.Celulas[9],
            "",
        ])
        {
            Tag = o,
            ForeColor = o.MargemPct >= 50 ? Theme.Destaque : Theme.Text,
            ToolTipText = string.Join("\n", VistaMercado.Colunas.Zip(o.Celulas, (c, t) => $"{c}: {t}")),
        }).ToList());
        Definir(_semOportunidades, v.SemOportunidades);
        _tituloSumidos.Visible = v.Sumidos.Count > 0;
        Definir(_sumidos, v.Sumidos.Count > 0 ? string.Join("\n", v.Sumidos) : null);
    }
}
