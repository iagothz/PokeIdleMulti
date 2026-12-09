using PokeIdleDeck.Painel.Apresentacao;
using PokeIdleDeck.Painel.Conta;
using static PokeIdleMulti.ControlesPainel;

namespace PokeIdleMulti;

internal sealed class AbaProgresso : AbaRolavel
{
    private const long IntervaloMetasMs = 5_000;
    private readonly Label _vazio = Rotulo(Theme.Muted);
    private readonly Label _tituloMetas = Titulo("Metas de nível");
    private readonly Label _ritmo = Rotulo(Theme.Muted);
    private readonly Label _bonus = Rotulo(Theme.Accent);
    private readonly LinhaMeta _treinador = new("Treinador");
    private readonly LinhaMeta _ativo = new("Ativo");
    private readonly Label _tituloCurva = Titulo("");
    private readonly Label _ajuste = Rotulo(Theme.Muted);
    private readonly Label _agoraCurva = Rotulo();
    private readonly ListView _projecao = Tabela(("Nível", 70, HorizontalAlignment.Left), ("Golpes", 60, HorizontalAlignment.Right), ("XP/h", 80, HorizontalAlignment.Right), ("Gold/h", 80, HorizontalAlignment.Right), ("Chega em", 90, HorizontalAlignment.Right));
    private readonly Label _limite = Rotulo(Theme.Muted);
    private readonly Label _avisoCurva = Rotulo(Theme.Warn);
    private readonly Label _evolucao = Rotulo(Theme.Accent);
    private readonly Label _tituloXpShare = Titulo("XP Share");
    private readonly ListView _xpShare = Tabela(("Pokémon", 200, HorizontalAlignment.Left), ("XP/h", 80, HorizontalAlignment.Right), ("Próximo nível", 120, HorizontalAlignment.Right));
    private readonly Label _notaXpShare = Rotulo(Theme.Muted);
    private readonly Label _tituloTravados = Titulo("Pokémons travados pelo nível do treinador");
    private readonly ListView _travados = Tabela(("Pokémon", 220, HorizontalAlignment.Left), ("Falta", 90, HorizontalAlignment.Right), ("Tempo", 90, HorizontalAlignment.Right));
    private readonly Label _semTravados = Rotulo(Theme.Muted);
    private readonly Label _tituloRefino = Titulo("");
    private readonly ListView _refino = Tabela(("Stat", 100, HorizontalAlignment.Left), ("Pontos", 70, HorizontalAlignment.Right), ("Próximo custa", 110, HorizontalAlignment.Right));
    private readonly Label _notaRefino = Rotulo(Theme.Muted);
    private readonly Dictionary<string, string> _alvoDoAtivo = new(StringComparer.OrdinalIgnoreCase);
    private ModeloConta? _modelo;
    private readonly CacheMeta _cacheMetas = new(() => Environment.TickCount64, IntervaloMetasMs);
    private bool _preenchendo;

    public AbaProgresso()
    {
        Fluxo.Empilhado(_vazio);
        Fluxo.Empilhado(_tituloMetas);
        Fluxo.Empilhado(_ritmo);
        Fluxo.Empilhado(_bonus);
        Fluxo.Empilhado(_treinador);
        Fluxo.Empilhado(_ativo);
        Fluxo.Empilhado(_tituloCurva);
        Fluxo.Empilhado(_ajuste);
        Fluxo.Empilhado(_agoraCurva);
        Fluxo.Empilhado(_projecao);
        Fluxo.Empilhado(_limite);
        Fluxo.Empilhado(_avisoCurva);
        Fluxo.Empilhado(_evolucao);
        Fluxo.Empilhado(_tituloXpShare);
        Fluxo.Empilhado(_xpShare);
        Fluxo.Empilhado(_notaXpShare);
        Fluxo.Empilhado(_tituloTravados);
        Fluxo.Empilhado(_travados);
        Fluxo.Empilhado(_semTravados);
        Fluxo.Empilhado(_tituloRefino);
        Fluxo.Empilhado(_refino);
        Fluxo.Empilhado(_notaRefino);
        _notaXpShare.Text = VistaProgresso.NotaXpShare;
        _notaRefino.Text = VistaProgresso.NotaRefino;
        _treinador.AlvoAlterado += texto =>
        {
            AtualizarMetas();
            if (!_preenchendo && _modelo?.NivelTreinador is double nivel)
                MetaAlterada?.Invoke(VistaProgresso.AlvoValido(texto, nivel));
        };
        _ativo.AlvoAlterado += texto =>
        {
            if (!_preenchendo && _modelo?.Nick is { } nick)
                _alvoDoAtivo[nick] = texto;
            AtualizarMetas();
        };
        Mostrar(null, 0);
    }

    public event Action<int?>? MetaAlterada;

    public void Mostrar(ModeloConta? modelo, long agora)
    {
        var trocouConta = !string.Equals(_modelo?.Nick, modelo?.Nick, StringComparison.OrdinalIgnoreCase);
        _modelo = modelo;
        var v = VistaProgresso.Montar(modelo ?? Vazio, agora);
        TextoDaAba = string.Join("\n", v.Textos());
        _preenchendo = true;
        try
        {
            Redesenhar(() => PreencherVista(v, modelo, trocouConta));
        }
        finally
        {
            _preenchendo = false;
        }
    }

    private static readonly ModeloConta Vazio = new(null, null, null, null, new ResumoFaixa(false, null, null, null, null), 0, 0, []);

    private void PreencherVista(VistaProgresso v, ModeloConta? modelo, bool trocouConta)
    {
        Definir(_vazio, v.Vazio);
        var comDados = v.Vazio is null;
        _tituloMetas.Visible = comDados;
        Definir(_ritmo, v.TextoRitmo);
        Definir(_bonus, v.Bonus);
        var metaTreinador = v.Metas.FirstOrDefault(m => m.Rotulo == "Treinador");
        var metaAtivo = v.Metas.FirstOrDefault(m => m.Rotulo == "Ativo");
        _treinador.Visible = metaTreinador is not null;
        _ativo.Visible = metaAtivo is not null;
        if (metaTreinador is not null)
            _treinador.Definir(metaTreinador.Nivel, trocouConta ? (modelo?.Meta is { Definida: true } m ? m.Nivel.ToString(System.Globalization.CultureInfo.InvariantCulture) : "") : null);
        if (metaAtivo is not null)
            _ativo.Definir(metaAtivo.Nivel, trocouConta ? (modelo?.Nick is { } nick && _alvoDoAtivo.TryGetValue(nick, out var t) ? t : "") : null);
        AtualizarMetas();
        var c = v.Curva;
        Definir(_tituloCurva, c?.Titulo);
        Definir(_ajuste, c?.Ajuste);
        Definir(_agoraCurva, c?.Agora);
        Preencher(_projecao, (c?.Linhas ?? []).Select(l => new[] { l.Nivel, l.Golpes, l.XpH, l.GoldH, l.ChegaEm }));
        Definir(_limite, c?.Limite);
        Definir(_avisoCurva, c?.Aviso);
        Definir(_evolucao, v.Evolucao);
        _tituloXpShare.Visible = _notaXpShare.Visible = v.XpShare.Count > 0;
        Preencher(_xpShare, v.XpShare.Select(l => new[] { $"{l.Titulo} · {l.Detalhe}", l.Valor, l.Sub }));
        _tituloTravados.Visible = comDados;
        Preencher(_travados, v.Travados.Select(l => new[] { $"{l.Titulo} · {l.Detalhe}", l.Valor, l.Sub }));
        Definir(_semTravados, comDados && v.Travados.Count == 0 ? VistaProgresso.SemTravados : null);
        Definir(_tituloRefino, v.TituloRefino);
        Preencher(_refino, v.Refino.Select(r => new[] { r.Stat, r.Pontos, r.Proximo }));
        _notaRefino.Visible = v.Refino.Count > 0;
    }

    private void AtualizarMetas()
    {
        var p = _modelo?.Progresso;
        _treinador.Resultado(p is null ? null : MetaEmCache(p, "Treinador", _treinador.Alvo));
        _ativo.Resultado(p is null ? null : MetaEmCache(p, "Ativo", _ativo.Alvo));
    }

    private ResultadoMeta? MetaEmCache(ModeloProgresso p, string rotulo, string alvo) =>
        _cacheMetas.Obter(
            string.Join('|', _modelo?.Nick, rotulo, alvo, p.NivelTreinador, p.Ativo?.Pokemon.Id.Texto, p.Ativo?.Pokemon.Level, p.CurvaNivel is null, p.Ritmo),
            () => VistaProgresso.Meta(p, rotulo, alvo));

    private sealed class LinhaMeta : FlowLayoutPanel
    {
        private readonly Label _nome = new() { AutoSize = true, ForeColor = Theme.Text, Margin = new Padding(0, 6, 4, 0) };
        private readonly TextBox _alvo = new() { Width = 70, BackColor = Theme.Bar, ForeColor = Theme.Text, BorderStyle = BorderStyle.FixedSingle, PlaceholderText = "nível-alvo" };
        private readonly Label _resultado = new() { AutoSize = true, ForeColor = Theme.Text, Margin = new Padding(6, 6, 0, 0) };
        private readonly string _rotulo;

        public LinhaMeta(string rotulo)
        {
            _rotulo = rotulo;
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;
            WrapContents = false;
            Margin = new Padding(2, 2, 2, 2);
            _alvo.AccessibleName = $"Nível-alvo do {rotulo.ToLowerInvariant()}";
            Controls.Add(_nome);
            Controls.Add(_alvo);
            Controls.Add(_resultado);
            _alvo.TextChanged += (_, _) => AlvoAlterado?.Invoke(_alvo.Text);
        }

        public event Action<string>? AlvoAlterado;

        public string Alvo => _alvo.Text;

        public void Definir(string nivel, string? alvo)
        {
            _nome.Text = $"{_rotulo} nv {nivel}";
            if (alvo is not null && _alvo.Text != alvo)
                _alvo.Text = alvo;
        }

        public void Resultado(ResultadoMeta? r) => _resultado.Text = r is null ? "—" : $"{r.Faltam} · {r.Tempo}";
    }
}
