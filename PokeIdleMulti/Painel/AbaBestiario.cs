using PokeIdleDeck.Painel.Analise;
using PokeIdleDeck.Painel.Apresentacao;
using PokeIdleDeck.Painel.Conta;
using PokeIdleDeck.Painel.Registro;
using static PokeIdleMulti.ControlesPainel;

namespace PokeIdleMulti;

internal sealed class AbaBestiario : AbaRolavel
{
    private const long IntervaloConsultaMs = 10_000;
    private readonly Label _titulo = Titulo("Bestiário");
    private readonly Label _vazio = Rotulo(Theme.Muted);
    private readonly Label _explicacao = Rotulo(Theme.Muted);
    private readonly Label _tituloTipos = Titulo("Bônus por elemento");
    private readonly ListView _tipos = Tabela(("Elemento", 100, HorizontalAlignment.Left), ("Bônus", 80, HorizontalAlignment.Right), ("Espécies com bônus", 130, HorizontalAlignment.Right));
    private readonly Label _tituloProximos = Titulo("Mais perto do próximo degrau");
    private readonly FlowLayoutPanel _controles = Linha();
    private readonly ComboBox _filtro = Combo(140);
    private readonly Label _notaRitmo = Rotulo(Theme.Muted);
    private readonly ListView _proximos = Tabela(("Espécie", 150, HorizontalAlignment.Left), ("Abates", 70, HorizontalAlignment.Right), ("Próximo degrau", 110, HorizontalAlignment.Right), ("Faltam", 70, HorizontalAlignment.Right), ("Ritmo", 150, HorizontalAlignment.Left), ("Tempo", 80, HorizontalAlignment.Right));
    private readonly Label _semProximos = Rotulo(Theme.Muted);
    private IConsultaConta? _consulta;
    private string? _nick;
    private (ResultadoBestiario? Resultado, Dictionary<int, string> Nomes)? _dados;
    private long _ultimaConsulta;
    private readonly ConsultaDaAba<(ResultadoBestiario? Resultado, Dictionary<int, string> Nomes)> _pedidos = new();

    public AbaBestiario()
    {
        foreach (var c in new Control[] { _titulo, _vazio, _explicacao, _tituloTipos, _tipos, _tituloProximos, _controles, _notaRitmo, _proximos, _semProximos })
            Fluxo.Empilhado(c);
        _filtro.AccessibleName = "Filtrar o Bestiário por elemento";
        _filtro.Items.Add("Todos");
        foreach (var t in Bestiario.TiposBestiario)
            _filtro.Items.Add(t);
        _filtro.SelectedIndex = 0;
        _controles.Controls.Add(new Label { Text = "Elemento", AutoSize = true, ForeColor = Theme.Muted, Margin = new Padding(0, 6, 4, 0) });
        _controles.Controls.Add(_filtro);
        _notaRitmo.Text = VistaBestiario.NotaRitmo;
        _filtro.SelectedIndexChanged += (_, _) => Redesenhar(PreencherVista);
        Redesenhar(PreencherVista);
    }

    private string Filtro => _filtro.SelectedIndex <= 0 ? VistaBestiario.Todos : Bestiario.TiposBestiario[_filtro.SelectedIndex - 1];

    public void Mostrar(ModeloConta? modelo, IConsultaConta? consulta)
    {
        var trocou = !ReferenceEquals(consulta, _consulta) || !string.Equals(modelo?.Nick, _nick, StringComparison.OrdinalIgnoreCase);
        _consulta = consulta;
        _nick = modelo?.Nick;
        _pedidos.Trocar(consulta);
        if (trocou)
        {
            _dados = null;
            Redesenhar(PreencherVista);
        }
        Consultar(trocou);
    }

    private void PreencherVista()
    {
        var nomes = _dados?.Nomes ?? new Dictionary<int, string>();
        var v = VistaBestiario.Montar(_dados?.Resultado, Filtro, id => id is int n && nomes.TryGetValue(n, out var t) ? t : $"#{id}");
        TextoDaAba = string.Join("\n", v.Textos());
        var temDados = v.Vazio is null;
        Definir(_vazio, AvisoConsulta(_pedidos, _nick is not null) ?? v.Vazio);
        Definir(_explicacao, temDados ? v.Explicacao : null);
        _tituloTipos.Visible = _tituloProximos.Visible = _controles.Visible = _notaRitmo.Visible = temDados;
        Preencher(_tipos, v.Tipos.Select(t => new ListViewItem([t.Tipo, t.Bonus, t.Especies]) { ForeColor = t.ComBonus ? Theme.Destaque : Theme.Text }).ToList());
        Preencher(_proximos, v.Proximos.Select(p => new[] { $"{p.Especie} · {p.Tipos}", p.Abates, p.Proximo, p.Faltam, p.Ritmo, p.Tempo }));
        Definir(_semProximos, temDados ? v.SemProximos : null);
    }

    private void Consultar(bool agora)
    {
        if (_pedidos.Alvo is null || !Visible)
            return;
        var momento = Environment.TickCount64;
        if (!agora && momento - _ultimaConsulta < IntervaloConsultaMs)
            return;
        _ultimaConsulta = momento;
        _ = _pedidos.Pedir(
            a =>
            {
                var b = a.Bestiario();
                var nomes = (b?.Especies ?? []).ToDictionary(e => e.SpeciesId, e => a.NomeEspecie(e.SpeciesId));
                return (b, nomes);
            },
            r =>
            {
                if (IsDisposed)
                    return;
                _dados = r;
                Redesenhar(PreencherVista);
            },
            erro =>
            {
                Log?.Error("Falha ao consultar a aba Bestiário", null, erro);
                if (!IsDisposed)
                    Redesenhar(PreencherVista);
            });
    }
}
