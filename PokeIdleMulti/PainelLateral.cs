using PokeIdleDeck.Painel.Dominio;
using PokeIdleDeck.Painel.Analise;
using PokeIdleDeck.Painel.Apresentacao;
using PokeIdleDeck.Painel.Automacao;
using PokeIdleDeck.Painel.Conta;
using PokeIdleDeck.Painel.Registro;

namespace PokeIdleMulti;

internal sealed class PainelLateral : UserControl
{
    public const string AbaPadrao = "sessao";
    public const int LarguraMinima = 260;
    public const int LarguraMaxima = 900;

    public static readonly IReadOnlyList<(string Chave, string Titulo)> Abas = new[]
    {
        ("sessao", "Sessão"),
        ("hunts", "Hunts"),
        ("topcatch", "Top Catch"),
        ("progresso", "Progresso"),
        ("time", "Time"),
        ("economia", "Economia"),
        ("drops", "Drops"),
        ("bestiario", "Bestiário"),
        ("historico", "Histórico"),
        ("automacao", "Automação"),
        ("mercado", "Mercado"),
        ("lives", "Lives"),
        ("opcoes", "Opções"),
    };

    private readonly UiSelect _contas = new() { Dock = DockStyle.Top };
    private readonly Label _status = new() { Dock = DockStyle.Top, Height = 26, TextAlign = ContentAlignment.MiddleLeft, Padding = new Padding(2, 0, 4, 0), AutoEllipsis = true };
    private readonly AbasSemCabecalho _abas = new() { Dock = DockStyle.Fill };
    private readonly Label _teto = new() { Dock = DockStyle.Top, TextAlign = ContentAlignment.MiddleLeft, Padding = new Padding(2, 0, 4, 4), AutoEllipsis = true, Visible = false };
    private readonly BarraAbas _barraAbas = new() { Dock = DockStyle.Top };
    private readonly FaixaResumo _faixa = new() { Dock = DockStyle.Top };
    private readonly AbaSessao _abaSessao = new() { Dock = DockStyle.Fill };
    private readonly AbaHunts _abaHunts = new() { Dock = DockStyle.Fill };
    private readonly AbaTopCatch _abaTopCatch = new() { Dock = DockStyle.Fill };
    private readonly AbaAutomacao _abaAutomacao = new() { Dock = DockStyle.Fill };
    private readonly AbaProgresso _abaProgresso = new() { Dock = DockStyle.Fill };
    private readonly AbaTime _abaTime = new() { Dock = DockStyle.Fill };
    private readonly AbaDrops _abaDrops = new() { Dock = DockStyle.Fill };
    private readonly AbaBestiario _abaBestiario = new() { Dock = DockStyle.Fill };
    private readonly AbaHistorico _abaHistorico = new() { Dock = DockStyle.Fill };
    private readonly AbaEconomia _abaEconomia = new() { Dock = DockStyle.Fill };
    private readonly AbaMercado _abaMercado = new() { Dock = DockStyle.Fill };
    private readonly AbaLives _abaLives = new() { Dock = DockStyle.Fill };
    private readonly AbaOpcoes _abaOpcoes = new() { Dock = DockStyle.Fill };
    private readonly Panel _aviso = new() { Dock = DockStyle.Top, BackColor = Theme.Bar, Padding = new Padding(10, 8, 8, 8), Visible = false };
    private readonly Label _textoAviso = new() { Dock = DockStyle.Fill, ForeColor = Theme.Warn, Padding = new Padding(0, 2, 8, 0) };
    private readonly Panel _ladoAviso = new() { Dock = DockStyle.Right, Width = 92 };
    private readonly UiButton _entendi = new("Entendi", UiLook.Primary) { Location = new Point(8, 0) };
    private long? _avisoDesde;
    private ModeloConta? _ultimoModelo;

    public IConsultaConta? Consulta { get; set; }

    public ILogPainel? Log
    {
        get => _abaTime.Log;
        set
        {
            foreach (var aba in new AbaRolavel[] { _abaProgresso, _abaTime, _abaDrops, _abaBestiario, _abaHistorico, _abaEconomia, _abaMercado, _abaLives, _abaOpcoes })
                aba.Log = value;
        }
    }
    private bool _preenchendo;

    public PainelLateral()
    {
        BackColor = Theme.Back;
        ForeColor = Theme.Text;
        Padding = new Padding(4);
        _contas.BackColor = Theme.Bar;
        _contas.ForeColor = Theme.Text;
        _status.ForeColor = Theme.Muted;
        foreach (var (chave, titulo) in Abas)
            _abas.TabPages.Add(new TabPage(titulo) { Name = chave, BackColor = Theme.Back, ForeColor = Theme.Text, Padding = new Padding(0, 4, 0, 0) });
        _barraAbas.Definir(Abas.Select(a => a.Titulo));
        _barraAbas.Selecionada += i => _abas.SelectedIndex = i;
        _contas.SelectedIndexChanged += (_, _) =>
        {
            if (!_preenchendo && _contas.SelectedIndex >= 0)
                ContaEscolhida?.Invoke(_contas.SelectedIndex);
        };
        _abas.SelectedIndexChanged += (_, _) =>
        {
            _barraAbas.Indice = _abas.SelectedIndex;
            MostrarAbaSobDemanda();
            if (!_preenchendo && _abas.SelectedTab is { } aba)
                AbaEscolhida?.Invoke(aba.Name);
        };
        foreach (var aba in new Control[] { _abaSessao, _abaHunts, _abaTopCatch, _abaAutomacao, _abaProgresso, _abaTime, _abaDrops, _abaBestiario, _abaHistorico, _abaEconomia, _abaMercado, _abaLives, _abaOpcoes })
            Ui.DarkScroll(aba);
        _abas.TabPages[AbaPadrao]!.Controls.Add(_abaSessao);
        _abas.TabPages["hunts"]!.Controls.Add(_abaHunts);
        _abas.TabPages["topcatch"]!.Controls.Add(_abaTopCatch);
        _abaTopCatch.AtualizarPedido += () => TopCatchPedido?.Invoke();
        _abaTopCatch.PularHunt += slug => PularHuntTopCatch?.Invoke(slug);
        _abaTopCatch.PreferenciasAlteradas += (mudar, nick) => PreferenciasAutomacaoAlteradas?.Invoke(mudar, nick);
        _abas.TabPages["automacao"]!.Controls.Add(_abaAutomacao);
        _abas.TabPages["progresso"]!.Controls.Add(_abaProgresso);
        _abas.TabPages["time"]!.Controls.Add(_abaTime);
        _abas.TabPages["drops"]!.Controls.Add(_abaDrops);
        _abas.TabPages["bestiario"]!.Controls.Add(_abaBestiario);
        _abas.TabPages["historico"]!.Controls.Add(_abaHistorico);
        _abas.TabPages["economia"]!.Controls.Add(_abaEconomia);
        _abas.TabPages["mercado"]!.Controls.Add(_abaMercado);
        _abas.TabPages["lives"]!.Controls.Add(_abaLives);
        _abas.TabPages["opcoes"]!.Controls.Add(_abaOpcoes);
        _abaMercado.ComprarPedido += (id, preco, nick) => ComprarAnuncioPedido?.Invoke(id, preco, nick);
        _abaAutomacao.AutoVendaPedida += (ativo, nick) => AutoVendaPedida?.Invoke(ativo, nick);
        _abaMercado.VarrerPedido += nick => VarrerMercadoPedido?.Invoke(nick);
        _abaMercado.PararPedido += nick => PararMercadoPedido?.Invoke(nick);
        _abaMercado.PreferenciasAlteradas += (mudar, nick) => PreferenciasMercadoAlteradas?.Invoke(mudar, nick);
        _abaDrops.PreferenciasAlteradas += (mudar, nick) => PreferenciasAutomacaoAlteradas?.Invoke(mudar, nick);
        _abaProgresso.MetaAlterada += nivel => MetaAlterada?.Invoke(nivel);
        _abaAutomacao.PreferenciasAlteradas += (mudar, nick) => PreferenciasAutomacaoAlteradas?.Invoke(mudar, nick);
        _abaAutomacao.CancelarViagem += () => CancelarViagem?.Invoke();
        _abaAutomacao.RetomarPedido += () => RetomarAutomacaoPedido?.Invoke();
        _abaHunts.FiltrosAlterados += f => FiltrosHuntsAlterados?.Invoke(f);
        _abaHunts.ViajarPedido += slug => ViajarPedido?.Invoke(slug);
        _ladoAviso.Controls.Add(_entendi);
        _ladoAviso.Width = _entendi.Width + 8;
        _aviso.Controls.Add(_textoAviso);
        _aviso.Controls.Add(_ladoAviso);
        _entendi.Click += (_, _) =>
        {
            if (_avisoDesde is long desde)
            {
                _aviso.Visible = false;
                AvisoSazonalConfirmado?.Invoke(desde);
            }
        };
        _faixa.Clicada += () =>
        {
            Aba = AbaPadrao;
            AbaEscolhida?.Invoke(AbaPadrao);
        };
        _abaSessao.MetaAlterada += nivel => MetaAlterada?.Invoke(nivel);
        _abaSessao.DetalhesAlternados += aberto => DetalhesAlternados?.Invoke(aberto);
        Controls.Add(_abas);
        Controls.Add(_barraAbas);
        Controls.Add(_faixa);
        Controls.Add(_aviso);
        Controls.Add(_teto);
        Controls.Add(_status);
        Controls.Add(_contas);
        _barraAbas.Indice = _abas.SelectedIndex;
        Mostrar(null);
    }

    public event Action<int>? ContaEscolhida;

    public event Action<string>? AbaEscolhida;

    public event Action<int?>? MetaAlterada;

    public event Action<bool>? DetalhesAlternados;

    public event Action<FiltrosHunts>? FiltrosHuntsAlterados;

    public event Action<long>? AvisoSazonalConfirmado;

    public event Action? TopCatchPedido;

    internal AbaOpcoes Opcoes => _abaOpcoes;

    internal AbaLives Lives => _abaLives;

    internal Func<MomentoLives>? FonteLives { get; set; }

    internal void AtualizarLives()
    {
        if (Aba == "lives" && FonteLives is { } fonte)
            _abaLives.Mostrar(fonte());
    }

    public event Action<string, double, string?>? ComprarAnuncioPedido;

    public event Action<bool, string?>? AutoVendaPedida;

    internal void RolarAutomacaoAteAutoVenda() => _abaAutomacao.RolarAteAutoVenda();

    internal AbaTime Time => _abaTime;

    internal AbaEconomia Economia => _abaEconomia;
    internal AbaDrops Drops => _abaDrops;

    internal bool MercadoMostraJusto => _abaMercado.MostraJusto;

    internal bool MercadoCabe => _abaMercado.ColunasCabem;

    internal void RolarMercadoAteCompra() => _abaMercado.RolarAteCompra();

    public event Action<string?>? VarrerMercadoPedido;

    public event Action<string?>? PararMercadoPedido;

    public event Action<Func<PreferenciasMercado, PreferenciasMercado>, string?>? PreferenciasMercadoAlteradas;

    public event Action<string>? PularHuntTopCatch;

    public event Action<Func<PreferenciasAutomacao, PreferenciasAutomacao>, string?>? PreferenciasAutomacaoAlteradas;

    internal string TextoDaAbaTopCatch => _abaTopCatch.TextoDaAba;

    internal string TextoDaAbaAutomacao => _abaAutomacao.TextoDaAba;

    internal void RolarAutomacaoAteDiario() => _abaAutomacao.RolarAteDiario();

    internal void RolarAutomacaoAoTopo() => _abaAutomacao.RolarAoTopo();

    internal string TextoDaAba(string chave) => chave switch
    {
        "progresso" => _abaProgresso.TextoDaAba,
        "time" => _abaTime.TextoDaAba,
        "drops" => _abaDrops.TextoDaAba,
        "bestiario" => _abaBestiario.TextoDaAba,
        "historico" => _abaHistorico.TextoDaAba,
        "economia" => _abaEconomia.TextoDaAba,
        "mercado" => _abaMercado.TextoDaAba,
        "lives" => _abaLives.TextoDaAba,
        "opcoes" => _abaOpcoes.TextoDaAba,
        _ => "",
    };

    public event Action? CancelarViagem;

    public event Action? RetomarAutomacaoPedido;

    public event Action<string>? ViajarPedido;

    internal string TextoDaAbaHunts => _abaHunts.TextoDaAbaHunts;

    internal string? TextoDoAvisoSazonal => _aviso.Visible ? _textoAviso.Text : null;

    public FiltrosHunts FiltrosHunts
    {
        get => _abaHunts.Filtros;
        set => _abaHunts.Filtros = value;
    }

    internal void ConfirmarAvisoSazonal() => _entendi.PerformClick();

    internal void EscolherCriterioHunts(Criterio criterio) => _abaHunts.EscolherCriterio(criterio);

    internal string TextoDaFaixa => _faixa.TextoDaFaixa;

    internal string TextoDaAbaSessao => _abaSessao.TextoDaAbaSessao;

    public bool DetalhesSessao
    {
        get => _abaSessao.Detalhes;
        set => _abaSessao.Detalhes = value;
    }

    public int ContaSelecionada => _contas.SelectedIndex;

    public string TextoStatus => _status.Text;

    internal string TextoDoTeto => _teto.Visible ? _teto.Text : "";

    public string Aba
    {
        get => _abas.SelectedTab?.Name ?? AbaPadrao;
        set
        {
            _preenchendo = true;
            try
            {
                var aba = _abas.TabPages[value] ?? _abas.TabPages[AbaPadrao];
                if (aba is not null)
                    _abas.SelectedTab = aba;
            }
            finally
            {
                _preenchendo = false;
            }
        }
    }

    public void SelecionarConta(int conta) => _contas.SelectedIndex = conta;

    public void MostrarContas(IReadOnlyList<string> nomes, int selecionada)
    {
        var nomesFinais = nomes.Select((n, i) => string.IsNullOrWhiteSpace(n) ? $"Conta {i + 1}" : n).ToList();
        if (_contas.Items.Cast<string>().SequenceEqual(nomesFinais) && _contas.SelectedIndex == selecionada)
            return;
        _preenchendo = true;
        try
        {
            _contas.BeginUpdate();
            _contas.Items.Clear();
            foreach (var nome in nomesFinais)
                _contas.Items.Add(nome);
            _contas.SelectedIndex = Math.Clamp(selecionada, 0, Math.Max(0, nomesFinais.Count - 1));
            _contas.EndUpdate();
        }
        finally
        {
            _preenchendo = false;
        }
    }

    public void MostrarModelo(ModeloConta? modelo)
    {
        _faixa.Mostrar(modelo);
        MostrarAvisoSazonal(modelo);
        _abaSessao.Mostrar(modelo, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
        _abaHunts.Mostrar(modelo);
        _abaTopCatch.Mostrar(modelo, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
        _abaAutomacao.Mostrar(modelo, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
        _ultimoModelo = modelo;
        MostrarAbaSobDemanda();
    }

    private void MostrarAbaSobDemanda()
    {
        var agora = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        switch (Aba)
        {
            case "progresso":
                _abaProgresso.Mostrar(_ultimoModelo, agora);
                break;
            case "time":
                _abaTime.Mostrar(_ultimoModelo, Consulta);
                break;
            case "drops":
                _abaDrops.Mostrar(_ultimoModelo, Consulta);
                break;
            case "bestiario":
                _abaBestiario.Mostrar(_ultimoModelo, Consulta);
                break;
            case "historico":
                _abaHistorico.Mostrar(_ultimoModelo, Consulta);
                break;
            case "economia":
                _abaEconomia.Mostrar(_ultimoModelo, Consulta);
                break;
            case "mercado":
                _abaMercado.Mostrar(_ultimoModelo);
                break;
            case "lives":
                AtualizarLives();
                break;
            case "opcoes":
                _abaOpcoes.Mostrar(_ultimoModelo);
                break;
        }
    }

    private void MostrarAvisoSazonal(ModeloConta? modelo)
    {
        var m = modelo?.AvisoSazonal;
        _avisoDesde = m?.Desde;
        if (m is null)
        {
            _aviso.Visible = false;
            return;
        }
        var ativo = modelo!.Sessao?.Ativo;
        var texto = VistaSessao.TextoAvisoSazonal(m, modelo.Sazonal?.EfeitoAtivo, ativo?.Nome ?? ativo?.Nick);
        if (_textoAviso.Text != texto)
            _textoAviso.Text = texto;
        var larguraTexto = Math.Max(100, Width - Padding.Horizontal - _aviso.Padding.Horizontal - _ladoAviso.Width - _textoAviso.Padding.Horizontal - 4);
        var altura = Math.Max(_entendi.Height, TextRenderer.MeasureText(texto, _textoAviso.Font, new Size(larguraTexto, 0), TextFormatFlags.WordBreak).Height + _textoAviso.Padding.Vertical) + _aviso.Padding.Vertical + 2;
        if (_aviso.Height != altura)
            _aviso.Height = altura;
        _aviso.Visible = true;
    }

    private void MostrarTeto(TetoPokemon? teto)
    {
        var texto = VistaTeto.Aviso(teto);
        if (texto is not null && _teto.Text != texto)
        {
            _teto.Text = texto;
            _teto.Height = TextRenderer.MeasureText(texto, _teto.Font).Height + _teto.Padding.Vertical;
        }
        _teto.ForeColor = VistaTeto.Cheio(teto) ? Theme.Bad : Theme.Warn;
        _teto.Visible = texto is not null;
    }

    public void Mostrar(Instantaneo? i)
    {
        MostrarTeto(i?.Modelo?.Teto);
        MostrarModelo(i?.Modelo);
        if (i is null)
        {
            _status.Text = "○ sem conexão";
            _status.ForeColor = Theme.Muted;
            return;
        }
        var partes = new List<string> { i.Conectado ? "● conectado" : "○ sem conexão" };
        if (!string.IsNullOrEmpty(i.Nick))
            partes.Add(i.Nick);
        if (!string.IsNullOrEmpty(i.HuntNome ?? i.HuntSlug))
            partes.Add(i.HuntNome ?? i.HuntSlug!);
        if (i.Level is int nivel)
            partes.Add($"Nv {nivel}");
        _status.Text = string.Join(" · ", partes);
        _status.ForeColor = i.Conectado ? Theme.Ok : Theme.Muted;
    }
}
