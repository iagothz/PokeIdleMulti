using System.Globalization;
using PokeIdleDeck.Painel.Apresentacao;
using PokeIdleDeck.Painel.Automacao;
using PokeIdleDeck.Painel.Conta;
using static PokeIdleMulti.ControlesPainel;

namespace PokeIdleMulti;

internal sealed class AbaAutomacao : UserControl
{
    private readonly Pilha _fluxo = new() { Location = new Point(0, 0) };
    private readonly UiSegment _modo = new(VistaAutomacao.Modos.Select(m => m.Texto).ToArray()) { Margin = new Padding(2, 4, 2, 2) };
    private readonly Label _textoModo = Rotulo(Theme.Destaque, negrito: true);
    private readonly Label _pausa = Rotulo(Theme.Warn, negrito: true);
    private readonly Button _retomar = Botao(VistaAutomacao.TextoRetomar);
    private readonly Label _aviso = Rotulo(Theme.Warn);
    private readonly TextBox _limiarCura = Campo();
    private readonly Label _tituloCura = Titulo(VistaAutomacao.TituloCura);
    private readonly Label _tituloDiario = Titulo(VistaAutomacao.TituloDiario);
    private readonly Label _passe = Rotulo(Theme.Destaque);
    private readonly Label _prey = Rotulo(Theme.Destaque);
    private readonly Dictionary<string, CheckBox> _chaves = new();
    private readonly Label _viagem = Rotulo(Theme.Destaque);
    private readonly Button _cancelar = Botao("Cancelar viagem");
    private readonly Label _ultimaViagem = Rotulo(Theme.Muted);
    private readonly Label _captura = Rotulo(Theme.Muted);
    private readonly ComboBox _bolaCaidos = Combo(240);
    private readonly Label _avisoFarm = Rotulo(Theme.Warn);
    private readonly Button _pararFarm = Botao("Parar de farmar");
    private readonly ComboBox _criterio = Combo(140);
    private readonly TextBox _reavaliar = Campo();
    private readonly TextBox _margem = Campo();
    private readonly Label _textoRotacao = Rotulo(Theme.Muted);
    private readonly TextBox _tier = Campo();
    private readonly TextBox _reserva = Campo(80);
    private readonly Label _semItens = Rotulo(Theme.Muted);
    private readonly TableLayoutPanel _regras = new() { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, ColumnCount = 5, BackColor = Theme.Bar, Margin = new Padding(2, 4, 2, 4) };
    private readonly Label _tituloComandos = Titulo("Últimas ações");
    private readonly ListView _comandos = new()
    {
        View = View.Details,
        HeaderStyle = ColumnHeaderStyle.Nonclickable,
        BackColor = Theme.Bar,
        ForeColor = Theme.Text,
        BorderStyle = BorderStyle.None,
        Scrollable = false,
        FullRowSelect = true,
        Margin = new Padding(2, 4, 2, 4),
    };
    private IReadOnlyList<OpcaoBola> _opcoesBola = [];
    private string _chaveRegras = "";
    private ModeloConta? _modelo;
    private readonly List<Label> _estoques = new();
    private bool _emEdicao;
    private string? _nickDaEdicao;
    private bool _preenchendo;

    public AbaAutomacao()
    {
        AutoScroll = true;
        BackColor = Theme.Back;
        ForeColor = Theme.Text;
        _fluxo.Empilhado(_modo);
        _fluxo.Empilhado(_textoModo);
        _fluxo.Empilhado(_pausa);
        _fluxo.Empilhado(_retomar);
        _fluxo.Empilhado(_aviso);
        _fluxo.Empilhado(Texto(VistaAutomacao.TextoChave));
        _fluxo.Empilhado(Titulo("Viagem"));
        _fluxo.Empilhado(Chave("viagem", "Viajar ao clicar numa hunt (aba Hunts)"));
        _fluxo.Empilhado(_viagem);
        _fluxo.Empilhado(_cancelar);
        _fluxo.Empilhado(_ultimaViagem);
        _fluxo.Empilhado(Titulo("Captura"));
        _fluxo.Empilhado(Chave("autoBallDex", "Capturar espécies que faltam na pokédex"));
        _fluxo.Empilhado(_captura);
        _fluxo.Empilhado(Chave("bolaSemParar", "Arremessar sem parar"));
        _fluxo.Empilhado(Linha("Bola dos caídos", _bolaCaidos));
        _fluxo.Empilhado(Texto(VistaAutomacao.TextoCaidos));
        _fluxo.Empilhado(Titulo("Time"));
        _fluxo.Empilhado(Chave("melhorAtivo", "Trocar o ativo pelo melhor da hunt ao chegar"));
        _fluxo.Empilhado(Titulo("Rotação de hunts"));
        _fluxo.Empilhado(_avisoFarm);
        _fluxo.Empilhado(_pararFarm);
        _fluxo.Empilhado(Chave("rotacao", "Ir para a melhor hunt liberada"));
        _fluxo.Empilhado(Linha("Escolher por", _criterio));
        _fluxo.Empilhado(Linha("Reavaliar a cada (min)", _reavaliar));
        _fluxo.Empilhado(Linha("Empate até (%)", _margem));
        _fluxo.Empilhado(_textoRotacao);
        _fluxo.Empilhado(Linha("Tier da Outland no farm (vazio = máximo)", _tier));
        _fluxo.Empilhado(Titulo("Reposição"));
        _fluxo.Empilhado(Chave("reposicao", "Comprar balls, poções e revives automaticamente"));
        _fluxo.Empilhado(Linha("Reserva de gold", _reserva));
        _fluxo.Empilhado(_semItens);
        _fluxo.Empilhado(_regras);
        _fluxo.Empilhado(_tituloCura);
        _fluxo.Empilhado(Chave("cura", VistaAutomacao.TextoCuraLigada));
        _fluxo.Empilhado(Linha(VistaAutomacao.TextoLimiarCura, _limiarCura));
        _fluxo.Empilhado(Chave("curaRevive", VistaAutomacao.TextoReviveCura));
        _fluxo.Empilhado(Texto(VistaAutomacao.TextoCura));
        _fluxo.Empilhado(_tituloDiario);
        _fluxo.Empilhado(Chave("passe", VistaAutomacao.TextoChavePasse));
        _fluxo.Empilhado(_passe);
        _fluxo.Empilhado(Texto(VistaAutomacao.TextoAjudaPasse));
        _fluxo.Empilhado(Chave("prey", VistaAutomacao.TextoChavePrey));
        _fluxo.Empilhado(_prey);
        _fluxo.Empilhado(Texto(VistaAutomacao.TextoAjudaPrey));
        _fluxo.Empilhado(_tituloComandos);
        _fluxo.Empilhado(_comandos);
        Controls.Add(_fluxo);
        foreach (var o in VistaAutomacao.Criterios)
            _criterio.Items.Add(o.Texto);
        _comandos.Columns.Add("Ação", 200);
        _comandos.Columns.Add("Hora", 70);
        _comandos.Columns.Add("Origem", 80);
        _comandos.Columns.Add("Situação", 90);
        _cancelar.Click += (_, _) => CancelarViagem?.Invoke();
        _retomar.Click += (_, _) => RetomarPedido?.Invoke();
        _modo.SelectedIndexChanged += (_, _) => EscolherModo();
        AoConfirmar(_limiarCura, t => Salvar(p => VistaAutomacao.DefinirLimiarCura(p, t)));
        _pararFarm.Click += (_, _) => Salvar(p => VistaAutomacao.Alternar(p, "farm", false));
        _bolaCaidos.SelectedIndexChanged += (_, _) =>
        {
            if (!_preenchendo && _bolaCaidos.SelectedIndex >= 0 && _bolaCaidos.SelectedIndex < _opcoesBola.Count)
                Salvar(p => p with { BolaCaidos = _opcoesBola[_bolaCaidos.SelectedIndex].Id });
        };
        _criterio.SelectedIndexChanged += (_, _) =>
        {
            if (!_preenchendo && _criterio.SelectedIndex >= 0)
                Salvar(p => p with { Rotacao = p.Rotacao with { Criterio = VistaAutomacao.Criterios[_criterio.SelectedIndex].Criterio } });
        };
        AoConfirmar(_reavaliar, t => Salvar(p => p with { Rotacao = p.Rotacao with { ReavaliarMin = Math.Min(VistaAutomacao.ReavaliarMaximoMin, VistaAutomacao.Inteiro(t, p.Rotacao.ReavaliarMin)) } }));
        AoConfirmar(_margem, t => Salvar(p => p with { Rotacao = p.Rotacao with { MargemPct = Math.Min(VistaAutomacao.MargemMaximaPct, VistaAutomacao.Decimal(t, p.Rotacao.MargemPct)) } }));
        AoConfirmar(_tier, t => Salvar(p => VistaAutomacao.DefinirTier(p, t)));
        AoConfirmar(_reserva, t => Salvar(p => p with { Reposicao = p.Reposicao with { ReservaGold = VistaAutomacao.Inteiro(t, (int)Math.Min(int.MaxValue, p.Reposicao.ReservaGold)) } }));
        Resize += (_, _) => AjustarLargura();
        Mostrar(null, 0);
    }

    public event Action<Func<PreferenciasAutomacao, PreferenciasAutomacao>, string?>? PreferenciasAlteradas;

    public event Action? CancelarViagem;

    public event Action? RetomarPedido;

    internal void RolarAteCura() => AutoScrollPosition = new Point(0, Math.Max(0, _fluxo.Top - AutoScrollPosition.Y + _tituloCura.Top - 8));

    internal void RolarAteDiario() => AutoScrollPosition = new Point(0, Math.Max(0, _fluxo.Top - AutoScrollPosition.Y + _tituloDiario.Top - 8));

    internal void RolarAoTopo() => AutoScrollPosition = Point.Empty;

    private void EscolherModo()
    {
        if (_preenchendo)
            return;
        var modo = VistaAutomacao.Modos[_modo.SelectedIndex].Modo;
        if (modo == ModoAutomacao.Automatico && !Atuais.AutomaticoConfirmado)
        {
            if (!DeckBox.Confirm(FindForm(), VistaAutomacao.TextoConfirmarAutomatico, VistaAutomacao.TituloConfirmarAutomatico, VistaAutomacao.VerboConfirmarAutomatico))
            {
                _preenchendo = true;
                _modo.SelectedIndex = IndiceModo(Atuais.Modo);
                _preenchendo = false;
                return;
            }
            Salvar(p => p with { Modo = ModoAutomacao.Automatico, AutomaticoConfirmado = true });
            return;
        }
        Salvar(p => VistaAutomacao.DefinirModo(p, modo));
    }

    private static int IndiceModo(ModoAutomacao modo) => VistaAutomacao.Modos.ToList().FindIndex(m => m.Modo == modo);

    internal string TextoDaAba { get; private set; } = "";

    private PreferenciasAutomacao Atuais => _modelo?.PreferenciasAutomacao ?? PreferenciasAutomacao.Padrao;

    private void Salvar(Func<PreferenciasAutomacao, PreferenciasAutomacao> mudar)
    {
        if (_preenchendo)
            return;
        var novo = mudar(Atuais);
        if (novo.ParaJson().ToJsonString() != Atuais.ParaJson().ToJsonString())
            PreferenciasAlteradas?.Invoke(mudar, _emEdicao ? _nickDaEdicao : _modelo?.Nick);
    }

    public void Mostrar(ModeloConta? modelo, long agora)
    {
        _modelo = modelo;
        var v = VistaAutomacao.Montar(modelo ?? Vazio, agora);
        var p = Atuais;
        TextoDaAba = string.Join("\n", v.Textos());
        SuspendLayout();
        _preenchendo = true;
        try
        {
            MostrarChaves(p);
            if (_modo.SelectedIndex != IndiceModo(p.Modo))
                _modo.SelectedIndex = IndiceModo(p.Modo);
            Definir(_textoModo, v.TextoModoAtual);
            Definir(_pausa, v.TextoPausa);
            _retomar.Visible = v.TextoPausa is not null;
            Definir(_aviso, v.Aviso);
            Preencher(_limiarCura, p.Cura.HpLimiarPct.ToString(CultureInfo.InvariantCulture));
            Definir(_viagem, v.TextoViagem);
            _cancelar.Visible = v.PodeCancelarViagem;
            Definir(_ultimaViagem, v.UltimaViagem);
            Definir(_captura, v.TextoCaptura);
            MostrarBolas(v, p);
            Definir(_avisoFarm, v.AvisoFarm);
            _pararFarm.Visible = v.AvisoFarm is not null;
            var criterio = VistaAutomacao.Criterios.ToList().FindIndex(o => o.Criterio == p.Rotacao.Criterio);
            if (_criterio.SelectedIndex != criterio)
                _criterio.SelectedIndex = criterio;
            Preencher(_reavaliar, p.Rotacao.ReavaliarMin.ToString(CultureInfo.InvariantCulture));
            Preencher(_margem, p.Rotacao.MargemPct.ToString("0.##", CultureInfo.InvariantCulture));
            Preencher(_tier, p.OutlandTier?.ToString(CultureInfo.InvariantCulture) ?? "");
            Preencher(_reserva, p.Reposicao.ReservaGold.ToString("0", CultureInfo.InvariantCulture));
            Definir(_textoRotacao, v.TextoRotacao);
            Definir(_semItens, v.SemItens);
            Definir(_passe, v.TextoPasse);
            Definir(_prey, v.TextoPrey);
            MostrarRegras(v.LinhasReposicao, p.Ligada);
            MostrarComandos(v.Comandos);
            foreach (var c in new Control[] { _bolaCaidos, _criterio, _reavaliar, _margem, _tier, _reserva, _limiarCura })
                c.Enabled = p.Ligada;
        }
        finally
        {
            _preenchendo = false;
            ResumeLayout(true);
            AjustarLargura();
            _fluxo.Empilhar();
        }
    }

    private static readonly ModeloConta Vazio = new(null, null, null, null, new ResumoFaixa(false, null, null, null, null), 0, 0, []);

    private void MostrarChaves(PreferenciasAutomacao p)
    {
        var valores = new Dictionary<string, bool>
        {
            ["viagem"] = p.Viagem,
            ["autoBallDex"] = p.AutoBallDex,
            ["bolaSemParar"] = p.BolaSemParar,
            ["melhorAtivo"] = p.MelhorAtivo,
            ["rotacao"] = p.Rotacao.Ligada,
            ["reposicao"] = p.Reposicao.Ligada,
            ["cura"] = p.Cura.Ligada,
            ["curaRevive"] = p.Cura.Revive,
            ["passe"] = p.Passe,
            ["prey"] = p.Prey,
        };
        foreach (var (chave, caixa) in _chaves)
        {
            if (caixa.Checked != valores[chave])
                caixa.Checked = valores[chave];
            caixa.Enabled = p.Ligada;
        }
    }

    private void MostrarBolas(VistaAutomacao v, PreferenciasAutomacao p)
    {
        if (!_opcoesBola.SequenceEqual(v.OpcoesBolaCaidos))
        {
            _opcoesBola = v.OpcoesBolaCaidos;
            _bolaCaidos.Items.Clear();
            foreach (var o in _opcoesBola)
                _bolaCaidos.Items.Add(o.Texto);
        }
        var indice = Math.Max(0, _opcoesBola.ToList().FindIndex(o => o.Id == p.BolaCaidos));
        if (_bolaCaidos.Items.Count > 0 && _bolaCaidos.SelectedIndex != indice)
            _bolaCaidos.SelectedIndex = indice;
    }

    private void MostrarRegras(IReadOnlyList<LinhaReposicaoVista> linhas, bool ligada)
    {
        var chave = VistaAutomacao.AssinaturaRegras(linhas, ligada);
        _regras.Visible = linhas.Count > 0;
        if (chave == _chaveRegras)
        {
            for (var r = 0; r < linhas.Count && r < _estoques.Count; r++)
                if (_estoques[r].Text != linhas[r].Estoque)
                    _estoques[r].Text = linhas[r].Estoque;
            return;
        }
        _chaveRegras = chave;
        _regras.SuspendLayout();
        try
        {
            foreach (Control c in _regras.Controls.Cast<Control>().ToList())
                c.Dispose();
            _regras.Controls.Clear();
            _estoques.Clear();
            _regras.RowStyles.Clear();
            _regras.RowCount = linhas.Count + 1;
            string[] cabecalho = ["Item", "Preço", "Tem", "Mínimo", "Alvo"];
            for (var i = 0; i < cabecalho.Length; i++)
                _regras.Controls.Add(new Label { Text = cabecalho[i], AutoSize = true, ForeColor = Theme.Muted, Margin = new Padding(4, 4, 4, 2) }, i, 0);
            for (var r = 0; r < linhas.Count; r++)
                AdicionarRegra(linhas[r], r + 1, ligada);
        }
        finally
        {
            _regras.ResumeLayout(true);
        }
    }

    private void AdicionarRegra(LinhaReposicaoVista l, int linha, bool ligada)
    {
        var caixa = new UiSwitch(l.Nome) { Checked = l.Ligada, Enabled = ligada, Margin = new Padding(4, 2, 4, 2) };
        caixa.CheckedChanged += (_, _) => Salvar(p => VistaAutomacao.AlternarRegra(p, l.Kind, l.Id, caixa.Checked));
        _regras.Controls.Add(caixa, 0, linha);
        _regras.Controls.Add(new Label { Text = l.Preco, AutoSize = true, ForeColor = Theme.Muted, Margin = new Padding(4, 6, 4, 2) }, 1, linha);
        var estoque = new Label { Text = l.Estoque, AutoSize = true, ForeColor = Theme.Text, Margin = new Padding(4, 6, 4, 2) };
        _estoques.Add(estoque);
        _regras.Controls.Add(estoque, 2, linha);
        if (!l.Ligada)
        {
            _regras.Controls.Add(new Label { Text = "—", AutoSize = true, ForeColor = Theme.Muted, Margin = new Padding(4, 6, 4, 2) }, 3, linha);
            _regras.Controls.Add(new Label { Text = "—", AutoSize = true, ForeColor = Theme.Muted, Margin = new Padding(4, 6, 4, 2) }, 4, linha);
            return;
        }
        var minimo = Campo(70);
        var alvo = Campo(70);
        minimo.Text = l.Minimo;
        alvo.Text = l.Alvo;
        minimo.Enabled = alvo.Enabled = ligada;
        AoConfirmar(minimo, t => SalvarRegra(l, minimo, alvo, t, null));
        AoConfirmar(alvo, t => SalvarRegra(l, minimo, alvo, null, t));
        _regras.Controls.Add(minimo, 3, linha);
        _regras.Controls.Add(alvo, 4, linha);
    }

    private void SalvarRegra(LinhaReposicaoVista l, TextBox minimo, TextBox alvo, string? textoMinimo, string? textoAlvo)
    {
        var atual = Atuais.Reposicao.Regras.FirstOrDefault(x => x.Kind == l.Kind && x.Id == l.Id);
        if (atual is null)
            return;
        long? min = textoMinimo is null ? null : VistaAutomacao.Inteiro(textoMinimo, (int)Math.Min(int.MaxValue, atual.Minimo));
        long? alv = textoAlvo is null ? null : VistaAutomacao.Inteiro(textoAlvo, (int)Math.Min(int.MaxValue, atual.Alvo));
        var novo = VistaAutomacao.DefinirRegra(Atuais, l.Kind, l.Id, min, alv);
        if (ReferenceEquals(novo, Atuais))
        {
            minimo.Text = atual.Minimo.ToString(CultureInfo.InvariantCulture);
            alvo.Text = atual.Alvo.ToString(CultureInfo.InvariantCulture);
            return;
        }
        Salvar(p => VistaAutomacao.DefinirRegra(p, l.Kind, l.Id, min, alv));
    }

    private void MostrarComandos(IReadOnlyList<LinhaComando> comandos)
    {
        _tituloComandos.Visible = _comandos.Visible = comandos.Count > 0;
        var atual = _comandos.Items.Cast<ListViewItem>().Select(i => i.Tag).OfType<LinhaComando>();
        if (atual.SequenceEqual(comandos))
            return;
        _comandos.BeginUpdate();
        try
        {
            _comandos.Items.Clear();
            foreach (var c in comandos.Reverse())
                _comandos.Items.Add(new ListViewItem([c.Acao, c.Hora, c.Origem, c.Situacao]) { Tag = c, ForeColor = c.Recusado ? Theme.Warn : Theme.Text });
            var altura = (comandos.Count + 1) * (_comandos.Font.Height + 6) + 4;
            if (_comandos.Height != altura)
                _comandos.Height = altura;
        }
        finally
        {
            _comandos.EndUpdate();
        }
    }

    private CheckBox Chave(string chave, string texto)
    {
        var c = new UiSwitch(texto) { Margin = new Padding(2, 4, 2, 2) };
        c.CheckedChanged += (_, _) => Salvar(p => VistaAutomacao.Alternar(p, chave, c.Checked));
        _chaves[chave] = c;
        return c;
    }

    private static Label Texto(string texto)
    {
        var l = Rotulo(Theme.Muted);
        l.Text = texto;
        return l;
    }

    private static FlowLayoutPanel Linha(string rotulo, Control controle)
    {
        var f = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = false, Margin = new Padding(2, 2, 2, 2) };
        f.Controls.Add(new Label { Text = rotulo, AutoSize = true, ForeColor = Theme.Text, Margin = new Padding(0, 5, 6, 0) });
        f.Controls.Add(controle);
        return f;
    }

    private static void Preencher(TextBox t, string texto)
    {
        if (!t.Focused && t.Text != texto)
            t.Text = texto;
    }

    private void AoConfirmar(TextBox t, Action<string> acao)
    {
        t.Enter += (_, _) =>
        {
            _emEdicao = true;
            _nickDaEdicao = _modelo?.Nick;
        };
        t.Leave += (_, _) =>
        {
            acao(t.Text);
            _emEdicao = false;
        };
        t.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;
                acao(t.Text);
            }
        };
    }

    private static TextBox Campo(int largura = 60) => new() { Width = largura, BackColor = Theme.Bar, ForeColor = Theme.Text, BorderStyle = BorderStyle.FixedSingle };

    private static ComboBox Combo(int largura) => new UiSelect { Width = largura, Margin = new Padding(2, 2, 2, 2) };

    private static Button Botao(string texto) => ControlesPainel.Botao(texto);

    private void AjustarLargura()
    {
        var largura = Math.Max(160, ClientSize.Width - SystemInformation.VerticalScrollBarWidth - 8);
        foreach (var c in _fluxo.Ordem)
            Encaixar(c, largura);
    }
}
