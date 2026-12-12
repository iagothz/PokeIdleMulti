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
    private readonly ListView _oportunidades = Tabela(("Espécie", 130, HorizontalAlignment.Left), ("Preço", 55, HorizontalAlignment.Right), ("Justo", 55, HorizontalAlignment.Right), ("Margem", 60, HorizontalAlignment.Right), ("%", 45, HorizontalAlignment.Right));
    private readonly Label _semOportunidades = Rotulo(Theme.Muted);
    private readonly Label _tituloSumidos = Titulo(VistaMercado.TituloSumidos);
    private readonly Label _sumidos = Rotulo();
    private ModeloConta? _modelo;
    private VistaMercado? _vista;
    private string? _nickDaEdicao;

    public AbaMercado()
    {
        _controles.Controls.Add(_botao);
        _controles.Controls.Add(_progresso);
        _progresso.Margin = new Padding(4, 8, 2, 2);
        for (var i = 0; i < VistaMercado.Campos.Count; i++)
        {
            var (campo, rotulo) = VistaMercado.Campos[i];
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
            _campos.Controls.Add(new Label { Text = rotulo, AutoSize = true, ForeColor = Theme.Muted, Margin = new Padding(0, 6, 12, 0) }, 0, i);
            _campos.Controls.Add(caixa, 1, i);
        }
        foreach (var c in new Control[] { _vazio, _controles, _avisoRmt, _aviso, _tituloPreferencias, _campos, _tituloOportunidades, _instrucao, _totais, _oportunidades, _semOportunidades, _tituloSumidos, _sumidos })
            Fluxo.Empilhado(c);
        _oportunidades.ShowItemToolTips = true;
        _botao.Click += (_, _) =>
        {
            if (_vista?.Varrendo == true)
                PararPedido?.Invoke(_modelo?.Nick);
            else
                VarrerPedido?.Invoke(_modelo?.Nick);
        };
        Redesenhar(() => PreencherVista(VistaMercado.Montar(null, TimeZoneInfo.Local)));
    }

    public event Action<string?>? VarrerPedido;

    public event Action<string?>? PararPedido;

    public event Action<Func<PreferenciasMercado, PreferenciasMercado>, string?>? PreferenciasAlteradas;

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
        Definir(_instrucao, v.Instrucao);
        Definir(_totais, v.Totais);
        Preencher(_oportunidades, v.Oportunidades.Select(o => new ListViewItem(
        [
            $"{o.Celulas[0]} · nv {o.Celulas[1]}",
            o.Celulas[5],
            o.Celulas[6],
            o.Celulas[8],
            o.Celulas[9],
        ])
        {
            ForeColor = o.MargemPct >= 50 ? Theme.Destaque : Theme.Text,
            ToolTipText = string.Join("\n", VistaMercado.Colunas.Zip(o.Celulas, (c, t) => $"{c}: {t}")),
        }).ToList());
        Definir(_semOportunidades, v.SemOportunidades);
        _tituloSumidos.Visible = v.Sumidos.Count > 0;
        Definir(_sumidos, v.Sumidos.Count > 0 ? string.Join("\n", v.Sumidos) : null);
    }
}
