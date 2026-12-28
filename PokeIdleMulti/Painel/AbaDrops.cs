using PokeIdleDeck.Painel.Apresentacao;
using PokeIdleDeck.Painel.Automacao;
using PokeIdleDeck.Painel.Conta;
using PokeIdleDeck.Painel.Dominio;
using PokeIdleDeck.Painel.Registro;
using static PokeIdleMulti.ControlesPainel;

namespace PokeIdleMulti;

internal sealed class AbaDrops : AbaRolavel
{
    private const long IntervaloConsultaMs = 5_000;
    private readonly Label _vazio = Rotulo(Theme.Muted);
    private readonly FlowLayoutPanel _controles = Linha();
    private readonly FlowLayoutPanel _linhaTier = Linha();
    private readonly RadioButton _porItem = new() { Text = "Por item", AutoSize = true, Checked = true, ForeColor = Theme.Text, Margin = new Padding(2, 4, 2, 0) };
    private readonly RadioButton _porHunt = new() { Text = "Por hunt", AutoSize = true, ForeColor = Theme.Text, Margin = new Padding(2, 4, 8, 0) };
    private readonly ComboBox _tier = Combo(225);
    private readonly Label _dica = Rotulo(Theme.Muted);
    private readonly FlowLayoutPanel _controlesItem = Linha();
    private readonly ComboBox _item = Combo(200);
    private readonly Button _farmar = Botao(VistaDrops.TextoFarmar);
    private readonly Label _avisoFarm = Rotulo(Theme.Warn);
    private readonly Label _avisoDesligada = Rotulo(Theme.Muted);
    private readonly Label _notaLimite = Rotulo(Theme.Muted);
    private readonly ListView _onde = Tabela(("Onde cai", 240, HorizontalAlignment.Left), ("Chance/abate", 90, HorizontalAlignment.Right), ("1 a cada", 90, HorizontalAlignment.Right), ("Por hora", 80, HorizontalAlignment.Right));
    private readonly ComboBox _hunt = Combo(240);
    private readonly Label _resumoHunt = Rotulo(Theme.Muted);
    private readonly ListView _dropsHunt = Tabela(("Item", 220, HorizontalAlignment.Left), ("Chance/abate", 90, HorizontalAlignment.Right), ("Qtd/abate", 80, HorizontalAlignment.Right), ("Por hora", 80, HorizontalAlignment.Right));
    private readonly ToolTip _dicas = new();
    private IConsultaConta? _consulta;
    private ModeloConta? _modelo;
    private (ModeloDrops Drops, TierOutland? Maximo)? _dados;
    private string? _itemEscolhido;
    private string? _huntEscolhida;
    private long _ultimaConsulta;
    private string _chaveConsulta = "";
    private readonly ConsultaDaAba<(ModeloDrops Drops, TierOutland? Maximo)> _pedidos = new();
    private bool _preenchendo;
    private bool _outlandAberta;

    public AbaDrops()
    {
        foreach (var c in new Control[] { _vazio, _controles, _linhaTier, _dica, _controlesItem, _avisoFarm, _avisoDesligada, _notaLimite, _onde, _hunt, _resumoHunt, _dropsHunt })
            Fluxo.Empilhado(c);
        _tier.AccessibleName = "Tier da Outland";
        _item.AccessibleName = "Item";
        _hunt.AccessibleName = "Hunt";
        _hunt.Margin = new Padding(2, 4, 2, 2);
        _controles.Controls.AddRange([_porItem, _porHunt]);
        _linhaTier.Controls.AddRange([new Label { Text = "Tier da Outland", AutoSize = true, ForeColor = Theme.Muted, Margin = new Padding(2, 8, 6, 0) }, _tier]);
        _controlesItem.Controls.AddRange([_item, _farmar]);
        _porItem.CheckedChanged += (_, _) =>
        {
            if (!_preenchendo)
                Redesenhar(PreencherVista);
        };
        _tier.SelectedIndexChanged += (_, _) => AoEscolherTier();
        _item.SelectedIndexChanged += (_, _) =>
        {
            if (_preenchendo || _item.SelectedIndex < 0)
                return;
            _itemEscolhido = _vista?.Itens[_item.SelectedIndex].Valor;
            Redesenhar(PreencherVista);
        };
        _hunt.SelectedIndexChanged += (_, _) =>
        {
            if (_preenchendo || _hunt.SelectedIndex < 0)
                return;
            _huntEscolhida = _vista?.Hunts[_hunt.SelectedIndex].Valor;
            Redesenhar(PreencherVista);
        };
        _farmar.Click += (_, _) => AoFarmar();
        _onde.MouseClick += (_, e) =>
        {
            if (_onde.GetItemAt(e.X, e.Y) is not { } item || _vista is null || item.Index >= _vista.Onde.Count || !_vista.Onde[item.Index].Grupo)
                return;
            _outlandAberta = !_outlandAberta;
            Redesenhar(PreencherVista);
        };
        Mostrar(null, null);
    }

    private VistaDrops? _vista;

    public event Action<Func<PreferenciasAutomacao, PreferenciasAutomacao>, string?>? PreferenciasAlteradas;

    private PreferenciasAutomacao Prefs => _modelo?.PreferenciasAutomacao ?? PreferenciasAutomacao.Padrao;

    public void Mostrar(ModeloConta? modelo, IConsultaConta? consulta)
    {
        var trocouConta = !ReferenceEquals(consulta, _consulta) || !string.Equals(modelo?.Nick, _modelo?.Nick, StringComparison.OrdinalIgnoreCase);
        _modelo = modelo;
        _consulta = consulta;
        _pedidos.Trocar(consulta);
        if (trocouConta)
        {
            _dados = null;
            _itemEscolhido = null;
            _huntEscolhida = null;
        }
        Redesenhar(PreencherVista);
        Consultar(trocouConta);
    }

    private void PreencherVista()
    {
        var visao = _porHunt.Checked ? VisaoDrops.Hunt : VisaoDrops.Item;
        var vazio = new ModeloDrops(null, [], null, [], [], []);
        var v = VistaDrops.Montar(_dados?.Drops ?? vazio, Prefs, _dados?.Maximo, visao, _itemEscolhido, _huntEscolhida, _modelo?.Sessao?.HuntSlug, _modelo?.Automacao?.Farm, _outlandAberta);
        _vista = v;
        TextoDaAba = string.Join("\n", v.Textos());
        _preenchendo = true;
        try
        {
            var temDados = v.Vazio is null;
            Definir(_vazio, AvisoConsulta(_pedidos, _modelo?.Progresso is not null) ?? v.Vazio);
            _controles.Visible = _linhaTier.Visible = temDados;
            Opcoes(_tier, v.Tiers, v.TierEscolhido);
            Definir(_dica, v.DicaTier);
            var porItem = temDados && visao == VisaoDrops.Item;
            _controlesItem.Visible = porItem;
            Opcoes(_item, v.Itens, v.Item);
            _farmar.Text = v.BotaoFarm ?? VistaDrops.TextoFarmar;
            _farmar.Enabled = v.FarmHabilitado;
            _dicas.SetToolTip(_farmar, v.FarmHabilitado ? null : VistaDrops.DicaLigar);
            Definir(_avisoFarm, v.AvisoFarm);
            Definir(_avisoDesligada, v.AvisoDesligada);
            _notaLimite.ForeColor = v.LimiteEsgotado ? Theme.Warn : Theme.Muted;
            Definir(_notaLimite, v.NotaLimite);
            Preencher(_onde, v.Onde.Select(o => new ListViewItem([o.Nome, o.Chance, o.ACada, o.PorHora]) { ForeColor = o.Grupo ? Theme.Destaque : o.Travada ? Theme.Muted : Theme.Text }).ToList());
            _hunt.Visible = temDados && visao == VisaoDrops.Hunt;
            Opcoes(_hunt, v.Hunts, v.Hunt);
            Definir(_resumoHunt, v.ResumoHunt);
            Preencher(_dropsHunt, v.DropsHunt.Select(d => new ListViewItem([d.Nome, d.Chance, d.Qtd, d.PorHora]) { ForeColor = d.Esgotado ? Theme.Warn : Theme.Text }).ToList());
        }
        finally
        {
            _preenchendo = false;
        }
    }

    internal void Ver(string? item, string? hunt)
    {
        _itemEscolhido = item;
        _huntEscolhida = hunt;
        _porHunt.Checked = hunt is not null;
        _porItem.Checked = hunt is null;
        Redesenhar(PreencherVista);
    }

    private static void Opcoes(ComboBox combo, IReadOnlyList<OpcaoVista> opcoes, string? escolhido)
    {
        var textos = opcoes.Select(o => o.Texto).ToList();
        if (!combo.Items.Cast<string>().SequenceEqual(textos))
        {
            combo.BeginUpdate();
            combo.Items.Clear();
            combo.Items.AddRange(textos.ToArray<object>());
            combo.EndUpdate();
        }
        var indice = opcoes.ToList().FindIndex(o => o.Valor == escolhido);
        if (combo.SelectedIndex != indice)
            combo.SelectedIndex = indice;
    }

    private void AoEscolherTier()
    {
        if (_preenchendo || _vista is null || _tier.SelectedIndex < 0)
            return;
        var tier = VistaDrops.TierDe(_vista.Tiers[_tier.SelectedIndex].Valor);
        PreferenciasAlteradas?.Invoke(p => p with { OutlandTier = tier }, _modelo?.Nick);
        Consultar(true, tier);
    }

    private void AoFarmar()
    {
        if (_vista?.Item is not { } item)
            return;
        var nome = _vista.Itens.FirstOrDefault(i => i.Valor == item)?.Texto ?? item;
        if (_vista.BotaoFarm == VistaDrops.Parar)
            PreferenciasAlteradas?.Invoke(VistaDrops.PararFarm, _modelo?.Nick);
        else
            PreferenciasAlteradas?.Invoke(p => VistaDrops.Farmar(p, item, nome), _modelo?.Nick);
    }

    private void Consultar(bool agora, int? tierForcado = null)
    {
        if (_pedidos.Alvo is null || !Visible)
            return;
        var tier = tierForcado ?? Prefs.OutlandTier;
        var chave = $"{_modelo?.Nick}|{tier}";
        var momento = Environment.TickCount64;
        if (!agora && chave == _chaveConsulta && momento - _ultimaConsulta < IntervaloConsultaMs)
            return;
        _chaveConsulta = chave;
        _ultimaConsulta = momento;
        _ = _pedidos.Pedir(
            a =>
            {
                var drops = a.Drops(tier);
                return (drops, tier is null ? drops.Tier : a.Drops(null).Tier);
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
                Log?.Error("Falha ao consultar a aba Drops", null, erro);
                if (!IsDisposed)
                    Redesenhar(PreencherVista);
            });
    }
}
