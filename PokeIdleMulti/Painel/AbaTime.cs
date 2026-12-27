using System.Globalization;
using PokeIdleDeck.Painel.Analise;
using PokeIdleDeck.Painel.Apresentacao;
using PokeIdleDeck.Painel.Conta;
using PokeIdleDeck.Painel.Registro;
using static PokeIdleMulti.ControlesPainel;

namespace PokeIdleMulti;

internal sealed class AbaTime : AbaRolavel
{
    private const long IntervaloConsultaMs = 5_000;
    private readonly Label _vazio = Rotulo(Theme.Muted);
    private readonly Label _titulo = Rotulo(negrito: true);
    private readonly Label _calibracao = Rotulo(Theme.Muted);
    private readonly ListView _linhas = Tabela(("Pokémon", 220, HorizontalAlignment.Left), ("XP/h", 80, HorizontalAlignment.Right), ("Abates/h", 80, HorizontalAlignment.Right));
    private readonly Label _semEspecies = Rotulo(Theme.Muted);
    private readonly Label _notaGolpes = Rotulo(Theme.Muted);
    private readonly Label _tituloSimular = Titulo("Simular outras hunts");
    private readonly FlowLayoutPanel _controlesSimular = Linha();
    private readonly ComboBox _pokemon = Combo(200);
    private readonly RadioButton _porXp = new() { Text = "XP/h", AutoSize = true, Checked = true, ForeColor = Theme.Text, Margin = new Padding(8, 4, 2, 0) };
    private readonly RadioButton _porGold = new() { Text = "Gold/h", AutoSize = true, ForeColor = Theme.Text, Margin = new Padding(2, 4, 2, 0) };
    private readonly Label _melhoresPara = Rotulo(Theme.Muted);
    private readonly ListView _simulacao = Tabela(("Hunt", 220, HorizontalAlignment.Left), ("XP/h", 80, HorizontalAlignment.Right), ("s/abate", 70, HorizontalAlignment.Right));
    private readonly Label _tituloElementos = Titulo("Time por elementos");
    private readonly FlowLayoutPanel _controlesElementos = Linha();
    private readonly TextBox _nivelMinimo = Campo(60);
    private readonly FlowLayoutPanel _controlesPotencial = Linha();
    private readonly UiSwitch _potencial = new("Considerar potencial") { Checked = true, Margin = new Padding(0, 4, 8, 2) };
    private readonly Label _rotuloAlvo = new() { Text = "treinar até o nv", AutoSize = true, ForeColor = Theme.Muted, Margin = new Padding(0, 6, 4, 0) };
    private readonly TextBox _nivelAlvo = Campo(60);
    private readonly Label _treinar = Rotulo(Theme.Muted);
    private readonly Label _notaElementos = Rotulo(Theme.Muted);
    private readonly Label _tituloSugerido = Titulo("");
    private readonly ListView _sugerido = Tabela(("Pokémon", 100, HorizontalAlignment.Left), ("Nível", 76, HorizontalAlignment.Left), ("Força", 58, HorizontalAlignment.Left), ("Cobre", 96, HorizontalAlignment.Left));
    private readonly Label _foraDaEquipe = Rotulo(Theme.Muted);
    private readonly Label _nenhumSugerido = Rotulo(Theme.Muted);
    private readonly Label _semCobertura = Rotulo(Theme.Warn);
    private readonly Label _todosCobertos = Rotulo(Theme.Destaque);
    private readonly Label _tituloCobertura = Titulo("Cobertura por elemento");
    private readonly ListView _cobertura = Tabela(("Elemento", 90, HorizontalAlignment.Left), ("Seu melhor contra ele", 240, HorizontalAlignment.Left), ("Opções", 60, HorizontalAlignment.Right));
    private readonly Label _tituloCapturas = Titulo("Bom pra capturar");
    private readonly Label _notaCapturas = Rotulo(Theme.Muted);
    private readonly ListView _capturas = Tabela(("Para cobrir", 90, HorizontalAlignment.Left), ("Capture", 320, HorizontalAlignment.Left));
    private readonly List<(string Id, string Texto)> _opcoes = new();
    private IConsultaConta? _consulta;
    private ModeloConta? _modelo;
    private long _ultimaConsulta;
    private string _chaveConsulta = "";
    private readonly ConsultaDaAba<(IReadOnlyList<AnaliseDeHunt>? Hunts, string Criterio, VistaElementos? Elementos)> _pedidos = new();
    private bool _preenchendo;
    private string _textoTime = "";
    private string _textoSimulacao = "";
    private string _textoElementos = "";

    public AbaTime()
    {
        foreach (var c in new Control[] { _vazio, _titulo, _calibracao, _linhas, _semEspecies, _notaGolpes, _tituloSimular, _controlesSimular, _melhoresPara, _simulacao, _tituloElementos, _controlesElementos, _controlesPotencial, _notaElementos, _tituloSugerido, _sugerido, _foraDaEquipe, _treinar, _nenhumSugerido, _semCobertura, _todosCobertos, _tituloCobertura, _cobertura, _tituloCapturas, _notaCapturas, _capturas })
            Fluxo.Empilhado(c);
        _pokemon.AccessibleName = "Pokémon";
        _controlesSimular.Controls.Add(_pokemon);
        _controlesSimular.Controls.Add(_porXp);
        _controlesSimular.Controls.Add(_porGold);
        _nivelMinimo.AccessibleName = "Nível mínimo para o time por elementos";
        _nivelMinimo.PlaceholderText = "0";
        _controlesElementos.Controls.Add(new Label { Text = "Só pokémon a partir do nv", AutoSize = true, ForeColor = Theme.Muted, Margin = new Padding(0, 6, 4, 0) });
        _controlesElementos.Controls.Add(_nivelMinimo);
        _nivelAlvo.AccessibleName = "Nível-alvo do potencial";
        _controlesPotencial.Controls.Add(_potencial);
        _controlesPotencial.Controls.Add(_rotuloAlvo);
        _controlesPotencial.Controls.Add(_nivelAlvo);
        _notaGolpes.Text = VistaTime.NotaGolpes;
        _notaElementos.Text = VistaTime.NotaElementos;
        _pokemon.SelectedIndexChanged += (_, _) => AoMudarFiltro();
        _porXp.CheckedChanged += (_, _) => AoMudarFiltro();
        _nivelMinimo.TextChanged += (_, _) => AoMudarFiltro();
        _nivelAlvo.TextChanged += (_, _) => AoMudarFiltro();
        _potencial.CheckedChanged += (_, _) =>
        {
            _rotuloAlvo.Visible = _nivelAlvo.Visible = _potencial.Checked;
            AoMudarFiltro();
        };
        Mostrar(null, null);
    }

    public void Mostrar(ModeloConta? modelo, IConsultaConta? consulta)
    {
        var trocouConta = !ReferenceEquals(consulta, _consulta) || !string.Equals(modelo?.Nick, _modelo?.Nick, StringComparison.OrdinalIgnoreCase);
        _modelo = modelo;
        _consulta = consulta;
        _pedidos.Trocar(consulta);
        var v = VistaTime.Montar(modelo ?? Vazio);
        _textoTime = string.Join("\n", v.Textos());
        _preenchendo = true;
        try
        {
            Redesenhar(() => PreencherTime(v, modelo, trocouConta));
        }
        finally
        {
            _preenchendo = false;
        }
        AtualizarTexto();
        Consultar(trocouConta);
    }

    internal void RolarAteElementos() => AutoScrollPosition = new Point(0, Math.Max(0, Fluxo.Top - AutoScrollPosition.Y + _tituloElementos.Top - 8));

    internal bool Potencial
    {
        get => _potencial.Checked;
        set => _potencial.Checked = value;
    }

    private static readonly ModeloConta Vazio = new(null, null, null, null, new ResumoFaixa(false, null, null, null, null), 0, 0, []);

    private string Criterio => _porGold.Checked ? "gold" : "xp";

    private double NivelMinimo => VistaTime.LerNivelMinimo(_nivelMinimo.Text);

    private double? NivelAlvo => VistaTime.LerNivelAlvo(_nivelAlvo.Text);

    private string? PokemonEscolhido => _pokemon.SelectedIndex > 0 && _pokemon.SelectedIndex <= _opcoes.Count ? _opcoes[_pokemon.SelectedIndex - 1].Id : null;

    private void AoMudarFiltro()
    {
        if (_preenchendo)
            return;
        Consultar(true);
    }

    private void PreencherTime(VistaTime v, ModeloConta? modelo, bool trocouConta)
    {
        Definir(_vazio, v.Vazio ?? (_pedidos.Falhou ? PokeIdleDeck.Painel.Apresentacao.TextosConsulta.Falha : null));
        Definir(_titulo, v.Titulo);
        Definir(_calibracao, v.Calibracao);
        Preencher(_linhas, v.Linhas.Select(l => new ListViewItem([$"{l.Nome} nv {l.Nivel} · {l.Detalhes}", l.Valor, l.Coluna3])
        {
            ForeColor = l.Ativo ? Theme.Destaque : CoresNota.De(l.Nota) ?? Theme.Text,
            ToolTipText = l.ValorCompleto,
        }).ToList());
        Definir(_semEspecies, v.SemEspecies);
        _notaGolpes.Visible = v.Linhas.Count > 0;
        var comTime = modelo?.Time is not null;
        _tituloSimular.Visible = _controlesSimular.Visible = comTime;
        var opcoes = (modelo?.Time?.Linhas ?? []).Select(a => (Id: a.Pokemon.Id.Texto, Texto: $"{VistaTime.NomeDe(a.Pokemon)} (nv {Formatar.Numero(a.Pokemon.Level)})")).ToList();
        if (trocouConta || !opcoes.SequenceEqual(_opcoes))
        {
            var antes = trocouConta ? null : PokemonEscolhido;
            _opcoes.Clear();
            _opcoes.AddRange(opcoes);
            _pokemon.BeginUpdate();
            _pokemon.Items.Clear();
            _pokemon.Items.Add("Escolha um pokémon");
            foreach (var (_, texto) in opcoes)
                _pokemon.Items.Add(texto);
            var indice = antes is null ? -1 : opcoes.FindIndex(o => o.Id == antes);
            _pokemon.SelectedIndex = indice + 1;
            _pokemon.EndUpdate();
        }
        if (trocouConta)
        {
            _nivelMinimo.Text = "";
            _nivelAlvo.Text = "";
            MostrarSimulacao(null, null);
            MostrarElementos(null);
        }
        var temDados = modelo?.Progresso is not null;
        _tituloElementos.Visible = _controlesElementos.Visible = _controlesPotencial.Visible = _notaElementos.Visible = temDados;
    }

    private void Consultar(bool agora)
    {
        if (_pedidos.Alvo is null || !Visible)
            return;
        var chave = $"{_modelo?.Nick}|{PokemonEscolhido}|{Criterio}|{NivelMinimo}|{_potencial.Checked}|{NivelAlvo}";
        var momento = Environment.TickCount64;
        if (!agora && chave == _chaveConsulta && momento - _ultimaConsulta < IntervaloConsultaMs)
            return;
        _chaveConsulta = chave;
        _ultimaConsulta = momento;
        var pokemon = PokemonEscolhido;
        var criterio = Criterio;
        var minimo = NivelMinimo;
        var potencial = _potencial.Checked;
        var alvo = NivelAlvo;
        _ = _pedidos.Pedir(
            a => (
                pokemon is null ? null : a.MelhoresHuntsPara(pokemon, criterio, 15),
                criterio,
                VistaTime.Elementos(a.TimeElementos(minimo, potencial, alvo), a.NomeEspecie)),
            r =>
            {
                if (IsDisposed)
                    return;
                Redesenhar(() =>
                {
                    MostrarSimulacao(r.Hunts, r.Criterio);
                    MostrarElementos(r.Elementos);
                });
                AtualizarTexto();
            },
            erro =>
            {
                Log?.Error("Falha ao consultar a aba Time", null, erro);
                if (!IsDisposed)
                    Redesenhar(() => Definir(_vazio, VistaTime.Montar(_modelo ?? Vazio).Vazio ?? PokeIdleDeck.Painel.Apresentacao.TextosConsulta.Falha));
            });
    }

    private void MostrarSimulacao(IReadOnlyList<AnaliseDeHunt>? hunts, string? criterio)
    {
        var pk = PokemonEscolhido is { } id ? _opcoes.FirstOrDefault(o => o.Id == id).Texto : null;
        Definir(_melhoresPara, hunts is null || pk is null ? null : $"Melhores hunts para {pk}, simuladas pela força dele:");
        var linhas = hunts is null ? [] : VistaTime.Simulacao(hunts, criterio ?? "xp");
        if (_simulacao.Columns[1].Text != VistaTime.TituloValor(criterio ?? "xp"))
            _simulacao.Columns[1].Text = VistaTime.TituloValor(criterio ?? "xp");
        Preencher(_simulacao, linhas.Select(l => new ListViewItem([$"{l.Nome} nv {l.Nivel} · {l.Detalhes}", l.Valor, l.Coluna3])
        {
            ForeColor = CoresNota.De(l.Nota) ?? Theme.Text,
            ToolTipText = l.ValorCompleto,
        }).ToList());
        _textoSimulacao = hunts is null ? "" : string.Join("\n", linhas.Select(l => $"{l.Nome} {l.Valor}").Prepend(_melhoresPara.Text));
    }

    private void MostrarElementos(VistaElementos? e)
    {
        Definir(_tituloSugerido, e?.TituloSugerido);
        Preencher(_sugerido, (e?.Sugerido ?? []).Select(l => new ListViewItem([l.Nome, l.Nivel, l.Forca, l.Cobre]) { ToolTipText = $"{l.Pokemon}\n{l.Cobre}" }).ToList());
        if (e?.NivelAlvo is { } alvo && NivelAlvo is null && _nivelAlvo.PlaceholderText != alvo)
            _nivelAlvo.PlaceholderText = alvo;
        else if (e is null)
            _nivelAlvo.PlaceholderText = "";
        Definir(_foraDaEquipe, e?.ForaDaEquipe);
        Definir(_treinar, e?.Treinar);
        Definir(_nenhumSugerido, e?.NenhumSugerido);
        Definir(_semCobertura, e?.SemCobertura);
        Definir(_todosCobertos, e?.TodosCobertos);
        _tituloCobertura.Visible = e is not null;
        Preencher(_cobertura, (e?.Cobertura ?? []).Select(c => new ListViewItem([c.Tipo, c.Melhor, c.Opcoes]) { ForeColor = c.Descoberto ? Theme.Warn : Theme.Text, ToolTipText = c.Melhor }).ToList());
        _tituloCapturas.Visible = e?.Capturas.Count > 0;
        Definir(_notaCapturas, e?.NotaCapturas);
        Preencher(_capturas, (e?.Capturas ?? []).Select(c => new[] { c.Tipo, c.Capturas }));
        _textoElementos = e is null ? "" : string.Join("\n", e.Textos());
    }

    private void AtualizarTexto() =>
        TextoDaAba = string.Join("\n", new[] { _textoTime, _textoSimulacao, _textoElementos }.Where(t => t.Length > 0));
}
