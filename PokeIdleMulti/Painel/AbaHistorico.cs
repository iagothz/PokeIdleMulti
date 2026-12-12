using PokeIdleDeck.Painel.Analise;
using PokeIdleDeck.Painel.Apresentacao;
using PokeIdleDeck.Painel.Conta;
using PokeIdleDeck.Painel.Registro;
using static PokeIdleMulti.ControlesPainel;

namespace PokeIdleMulti;

internal sealed class AbaHistorico : AbaRolavel
{
    private const long IntervaloConsultaMs = 10_000;
    private readonly Label _vazio = Rotulo(Theme.Muted);
    private readonly ComboBox _filtro = Combo(220);
    private readonly Label _resumo = Rotulo();
    private readonly ListView _linhas = Tabela(("Sessão", 300, HorizontalAlignment.Left), ("XP/h", 80, HorizontalAlignment.Right), ("Lucro/h", 80, HorizontalAlignment.Right));
    private readonly Button _mais = Botao("");
    private readonly Label _tituloDetalhe = Titulo("");
    private readonly Label _detalhe = Rotulo();
    private readonly List<string> _ids = new();
    private IConsultaConta? _consulta;
    private string? _nick;
    private VistaHistorico? _vista;
    private string? _filtroSlug;
    private string? _aberta;
    private int _limite = VistaHistorico.Pagina;
    private long _ultimaConsulta;
    private readonly ConsultaDaAba<VistaHistorico> _pedidos = new();
    private bool _preenchendo;

    public AbaHistorico()
    {
        foreach (var c in new Control[] { _vazio, _filtro, _resumo, _linhas, _mais, _tituloDetalhe, _detalhe })
            Fluxo.Empilhado(c);
        _filtro.AccessibleName = "Filtrar por hunt";
        _linhas.Scrollable = false;
        _linhas.ShowItemToolTips = true;
        _linhas.KeyDown += (_, e) =>
        {
            if (e.KeyCode is Keys.Enter or Keys.Space)
            {
                e.Handled = true;
                Alternar();
            }
        };
        _linhas.Click += (_, _) => Alternar();
        _filtro.SelectedIndexChanged += (_, _) =>
        {
            if (_preenchendo || _vista is null || _filtro.SelectedIndex < 0)
                return;
            var slug = _vista.Hunts[_filtro.SelectedIndex].Valor;
            _filtroSlug = slug.Length == 0 ? null : slug;
            _limite = VistaHistorico.Pagina;
            _aberta = null;
            Consultar(true);
        };
        _mais.Click += (_, _) =>
        {
            _limite += VistaHistorico.Pagina;
            Consultar(true);
        };
        Redesenhar(() => PreencherVista(null));
    }

    public void Mostrar(ModeloConta? modelo, IConsultaConta? consulta)
    {
        var trocou = !ReferenceEquals(consulta, _consulta) || !string.Equals(modelo?.Nick, _nick, StringComparison.OrdinalIgnoreCase);
        _consulta = consulta;
        _nick = modelo?.Nick;
        _pedidos.Trocar(consulta);
        if (trocou)
        {
            _filtroSlug = null;
            _aberta = null;
            _limite = VistaHistorico.Pagina;
            Redesenhar(() => PreencherVista(null));
        }
        Consultar(trocou);
    }

    private void Alternar()
    {
        if (_linhas.SelectedIndices.Count == 0)
            return;
        var id = _ids[_linhas.SelectedIndices[0]];
        _aberta = _aberta == id ? null : id;
        _linhas.SelectedIndices.Clear();
        Consultar(true);
    }

    private void PreencherVista(VistaHistorico? v)
    {
        _vista = v;
        TextoDaAba = v is null ? "" : string.Join("\n", v.Textos());
        _preenchendo = true;
        try
        {
            var temDados = v is { Vazio: null };
            Definir(_vazio, AvisoConsulta(_pedidos, _nick is not null) ?? v?.Vazio);
            _filtro.Visible = temDados;
            var textos = (v?.Hunts ?? []).Select(h => h.Texto).ToList();
            if (!_filtro.Items.Cast<string>().SequenceEqual(textos))
            {
                _filtro.BeginUpdate();
                _filtro.Items.Clear();
                _filtro.Items.AddRange(textos.ToArray<object>());
                _filtro.EndUpdate();
            }
            var indice = (v?.Hunts ?? []).ToList().FindIndex(h => h.Valor == (_filtroSlug ?? ""));
            if (_filtro.SelectedIndex != indice)
                _filtro.SelectedIndex = indice;
            Definir(_resumo, v?.Resumo is { } r ? string.Join("  ·  ", r.Select(m => $"{m.Rotulo}: {m.Valor}")) : null);
            _ids.Clear();
            _ids.AddRange((v?.Linhas ?? []).Select(l => l.Id));
            Preencher(_linhas, (v?.Linhas ?? []).Select(l => new ListViewItem(
            [
                string.Join(" · ", new[] { l.Hunt, l.Sub, l.Shiny, l.Bonus }.Where(x => !string.IsNullOrEmpty(x))),
                l.XpH + (l.XpExtra is null ? "" : "*"),
                l.LucroH,
            ])
            {
                ForeColor = l.Aberta ? Theme.Destaque : CoresNota.De(l.LucroNota) ?? Theme.Text,
                ToolTipText = l.XpExtra is null ? VistaHistorico.DicaLinha : $"{l.XpExtra} — {VistaHistorico.DicaLinha}",
            }).ToList());
            _mais.Visible = v?.MostrarMais is not null;
            _mais.Text = v?.MostrarMais ?? "";
            var d = v?.Detalhe;
            Definir(_tituloDetalhe, d is null ? null : $"Detalhes: {v!.Linhas.FirstOrDefault(l => l.Aberta)?.Hunt}");
            Definir(_detalhe, d is null ? null : string.Join("\n", d.Textos()));
        }
        finally
        {
            _preenchendo = false;
        }
    }

    private void Consultar(bool agora)
    {
        if (_pedidos.Alvo is null || !Visible)
            return;
        var momento = Environment.TickCount64;
        if (!agora && momento - _ultimaConsulta < IntervaloConsultaMs)
            return;
        _ultimaConsulta = momento;
        var filtro = _filtroSlug;
        var limite = _limite;
        var aberta = _aberta;
        var fuso = TimeZoneInfo.Local;
        _ = _pedidos.Pedir(
            a => VistaHistorico.Montar(a.Historico(filtro, limite), aberta is null ? null : a.DetalheSessao(aberta), fuso),
            v =>
            {
                if (IsDisposed)
                    return;
                Redesenhar(() => PreencherVista(v));
            },
            erro =>
            {
                Log?.Error("Falha ao consultar a aba Histórico", null, erro);
                if (!IsDisposed)
                    Redesenhar(() => PreencherVista(_vista));
            });
    }
}
