using PokeIdleDeck.Painel.Analise;
using PokeIdleDeck.Painel.Apresentacao;
using PokeIdleDeck.Painel.Conta;
using PokeIdleDeck.Painel.Registro;
using static PokeIdleMulti.ControlesPainel;

namespace PokeIdleMulti;

internal sealed class AbaEconomia : AbaRolavel
{
    private const long IntervaloConsultaMs = 10_000;
    private readonly Label _vazio = Rotulo(Theme.Muted);
    private readonly Label _titulo = Titulo("");
    private readonly Label _tituloAutocatch = Titulo(VistaEconomia.TituloAutocatch);
    private readonly Label _veredito = Rotulo();
    private readonly ListView _autocatch = Tabela(("Item", 130, HorizontalAlignment.Left), ("Valor", 200, HorizontalAlignment.Left));
    private readonly Label _pendencias = Rotulo(Theme.Muted);
    private readonly Label _tituloChances = Titulo(VistaEconomia.TituloChances);
    private readonly ListView _chances = Tabela(("Bola", 72, HorizontalAlignment.Left), ("Fórmula", 60, HorizontalAlignment.Right), ("Medida", 78, HorizontalAlignment.Right), ("Usada", 50, HorizontalAlignment.Right), ("Bolas/cap.", 70, HorizontalAlignment.Right));
    private readonly Label _notaChances = Rotulo(Theme.Muted);
    private readonly Label _tituloCaptura = Titulo(VistaEconomia.TituloCaptura);
    private readonly ListView _capturas = Tabela(("Espécie / bola", 160, HorizontalAlignment.Left), ("Chance", 60, HorizontalAlignment.Right), ("Bolas", 50, HorizontalAlignment.Right), ("Gold/cap.", 70, HorizontalAlignment.Right));
    private readonly Label _extras = Rotulo(Theme.Muted);
    private readonly Label _tituloPedras = Titulo(VistaEconomia.TituloPedras);
    private readonly ListView _pedras = Tabela(("Pedra", 130, HorizontalAlignment.Left), ("Ritmo", 200, HorizontalAlignment.Left));
    private readonly Label _notaPedras = Rotulo(Theme.Muted);
    private readonly Label _ovo = Rotulo(Theme.Muted);
    private readonly Label _tituloLimites = Titulo(VistaEconomia.TituloLimites);
    private readonly ListView _limites = Tabela(("Item", 160, HorizontalAlignment.Left), ("Caíram hoje", 170, HorizontalAlignment.Left));
    private readonly Label _notaLimites = Rotulo(Theme.Muted);
    private IConsultaConta? _consulta;
    private string? _nick;
    private VistaEconomia? _ultima;
    private long _ultimaConsulta;
    private readonly ConsultaDaAba<EconomiaHunt?> _pedidos = new();

    public AbaEconomia()
    {
        foreach (var c in new Control[] { _vazio, _titulo, _tituloAutocatch, _veredito, _autocatch, _pendencias, _tituloChances, _chances, _notaChances, _tituloCaptura, _capturas, _extras, _tituloPedras, _pedras, _notaPedras, _ovo, _tituloLimites, _limites, _notaLimites })
            Fluxo.Empilhado(c);
        foreach (var t in new[] { _autocatch, _chances, _capturas, _pedras, _limites })
            t.Scrollable = false;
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
            _ultima = null;
            Redesenhar(() => PreencherVista(null));
        }
        Consultar(trocou);
    }

    private void PreencherVista(VistaEconomia? v)
    {
        TextoDaAba = v is null ? "" : string.Join("\n", v.Textos());
        var tem = v is { Vazio: null };
        Definir(_vazio, AvisoConsulta(_pedidos, _nick is not null) ?? v?.Vazio);
        Definir(_titulo, tem ? v!.Titulo : null);
        var a = tem ? v!.Autocatch : null;
        _tituloAutocatch.Visible = a is not null;
        Definir(_veredito, a is null ? null : a.Veredito ?? "Ainda sem dados para o veredito.");
        _veredito.ForeColor = a?.NotaGold is double n ? CoresNota.De(n) ?? Theme.Text : Theme.Muted;
        _autocatch.Visible = a is not null;
        Preencher(_autocatch, (a?.Linhas ?? []).Select(l => new[] { l.Rotulo, l.Valor }));
        Definir(_pendencias, a is { Pendencias.Count: > 0 } ? string.Join("\n", a.Pendencias) : null);
        var chances = tem ? v!.Chances : [];
        _tituloChances.Visible = chances.Count > 0;
        _chances.Visible = chances.Count > 0;
        Preencher(_chances, chances.Select(c => new ListViewItem([c.Bola, c.Formula, c.Medida, c.Usada, c.BolasPorCaptura])
        {
            ForeColor = c.TemMedida ? Theme.Text : Theme.Muted,
        }).ToList());
        Definir(_notaChances, tem ? v!.NotaChances : null);
        _tituloCaptura.Visible = tem;
        _capturas.Visible = tem;
        Preencher(_capturas, (tem ? v!.Capturas : []).Select(c => new ListViewItem([c.Especie ? c.Nome : "   " + c.Nome, c.Chance, c.Bolas, c.GoldPorCaptura])
        {
            ForeColor = c.Especie ? Theme.Text : c.SemEstoque ? Theme.Muted : c.Melhor ? Theme.Destaque : Theme.Text,
        }).ToList());
        var extras = tem ? new[] { v!.TaxaReal, v.Shiny }.Where(x => x is not null) : [];
        Definir(_extras, extras.Any() ? string.Join("\n", extras) : null);
        _tituloPedras.Visible = tem;
        _pedras.Visible = tem;
        Preencher(_pedras, (tem ? v!.Pedras : []).Select(p => new[] { p.Rotulo, p.Valor }));
        Definir(_notaPedras, tem ? v!.NotaPedras : null);
        Definir(_ovo, tem ? v!.OvoShiny : null);
        var limites = tem ? v!.Limites ?? [] : [];
        _tituloLimites.Visible = tem;
        _limites.Visible = limites.Count > 0;
        Preencher(_limites, limites.Select(l => new ListViewItem([l.Item, l.Hoje]) { ForeColor = l.Esgotado ? Theme.Warn : Theme.Text }).ToList());
        Definir(_notaLimites, tem ? v!.NotaLimites : null);
    }

    internal void RolarAteLimites() => AutoScrollPosition = new Point(0, Math.Max(0, Fluxo.Top - AutoScrollPosition.Y + _tituloPedras.Top - 8));

    private void Consultar(bool agora)
    {
        if (_pedidos.Alvo is null || !Visible)
            return;
        var momento = Environment.TickCount64;
        if (!agora && momento - _ultimaConsulta < IntervaloConsultaMs)
            return;
        _ultimaConsulta = momento;
        _ = _pedidos.Pedir(
            a => a.Economia(),
            economia =>
            {
                if (IsDisposed)
                    return;
                var v = VistaEconomia.Montar(economia);
                _ultima = v;
                Redesenhar(() => PreencherVista(v));
            },
            erro =>
            {
                Log?.Error("Falha ao consultar a aba Economia", null, erro);
                if (!IsDisposed)
                    Redesenhar(() => PreencherVista(_ultima));
            });
    }
}
