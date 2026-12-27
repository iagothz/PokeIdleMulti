using PokeIdleDeck.Painel.Apresentacao;
using PokeIdleDeck.Painel.Dominio;
using static PokeIdleMulti.ControlesPainel;

namespace PokeIdleMulti;

internal interface IAcoesLives
{
    void LigarLives(int conta, bool ligar);

    void MudarBonusLive(int conta, SiteLive site, BonusLive? bonus);

    void MudarGuarda(int conta, bool ligar);

    void MudarBau(bool ligar);

    void ResgatarAgora(int conta, SiteLive site, string canal);

    void FecharCanal(int conta, SiteLive site, string canal);

    void AbrirCanal(int conta, SiteLive site, string canal);

    void MostrarPontos(int conta, SiteLive site);

    void AbrirNoNavegador(SiteLive site, string canal);

    void AbrirRegistro();

    void AbrirLote();

    void AbrirConfigLives();
}

internal sealed class AbaLives : AbaRolavel
{
    private static readonly SiteLive[] Sites = [SiteLive.Twitch, SiteLive.Kick];
    private static readonly BonusLive[] Tipos = [BonusLive.Xp, BonusLive.Captura, BonusLive.Shiny];
    private readonly UiSwitch _ligar = new(VistaLives.TextoLigar) { Margin = new Padding(2, 6, 2, 2) };
    private readonly Label _aviso = Rotulo(Theme.Muted);
    private readonly Label _mensagem = Rotulo(Theme.Destaque);
    private readonly Label _avisoBonus = Rotulo(Theme.Muted);
    private readonly TableLayoutPanel _bonus = Grade(3);
    private readonly Label[,] _celulas = new Label[Tipos.Length, Sites.Length];
    private readonly TableLayoutPanel _resgate = Grade(2);
    private readonly Dictionary<SiteLive, ComboBox> _escolhas = new();
    private readonly UiSwitch _guarda = new(VistaLives.TextoGuarda) { Margin = new Padding(2, 4, 2, 2) };
    private readonly UiSwitch _bau = new(VistaLives.TextoBau) { Margin = new Padding(2, 4, 2, 2) };
    private readonly Label _dicaPacote = Rotulo(Theme.Muted);
    private readonly UiSwitch _soNoAr = new(VistaLives.TextoSoNoAr) { Margin = new Padding(2, 10, 2, 2) };
    private readonly Dictionary<SiteLive, PartesDoSite> _sites = new();
    private readonly Label _resgates = Rotulo(Theme.Muted);
    private readonly LinhaQueQuebra _botoes = new();
    private readonly ContextMenuStrip _menu = new();
    private MomentoLives? _momento;
    private VistaLives? _vista;
    private bool _preenchendo;

    private sealed record PartesDoSite(Label Titulo, Label Problema, Label Vazio, ListaCanais Lista);

    public AbaLives()
    {
        Theme.Style(_menu);
        _menu.ShowImageMargin = false;
        MontarBonus();
        MontarEscolhas();
        _dicaPacote.Text = VistaLives.DicaPacote;
        Empilhar(_ligar, _aviso, _mensagem, Titulo(VistaLives.TituloBonus), _avisoBonus, _bonus, Titulo(VistaLives.TituloResgate), _resgate, _dicaPacote, _guarda, _bau, _soNoAr);
        foreach (var site in Sites)
        {
            var partes = new PartesDoSite(Titulo(site.ToString()), Rotulo(Theme.Warn), Rotulo(Theme.Muted), new ListaCanais { AccessibleName = $"Canais da {site}" });
            partes.Lista.MenuPedido += (linha, onde) => AbrirMenu(site, linha, partes.Lista, onde);
            _sites[site] = partes;
            Empilhar(partes.Titulo, partes.Problema, partes.Vazio, partes.Lista);
        }
        var registro = Botao(VistaLives.TextoRegistro);
        var lote = Botao(VistaLives.TextoLote);
        var config = Botao(VistaLives.TextoConfig);
        _botoes.Controls.AddRange([registro, lote, config]);
        Empilhar(Titulo(VistaLives.TituloResgates), _resgates, _botoes);
        registro.Click += (_, _) => Acoes?.AbrirRegistro();
        lote.Click += (_, _) => Acoes?.AbrirLote();
        config.Click += (_, _) => Acoes?.AbrirConfigLives();
        _ligar.CheckedChanged += (_, _) => Mudou(m => Acoes?.LigarLives(m.Conta, _ligar.Checked));
        _guarda.CheckedChanged += (_, _) => Mudou(m => Acoes?.MudarGuarda(m.Conta, _guarda.Checked));
        _bau.CheckedChanged += (_, _) => Mudou(_ => Acoes?.MudarBau(_bau.Checked));
        _soNoAr.CheckedChanged += (_, _) => Mudou(Desenhar);
    }

    public IAcoesLives? Acoes { get; set; }

    public Func<Uri, Image?>? Foto
    {
        set
        {
            foreach (var site in _sites.Values)
                site.Lista.Foto = value;
        }
    }

    internal bool MenuAberto => _menu.Visible;

    internal IReadOnlyList<string> AbrirMenuDe(SiteLive site, string canal)
    {
        var linha = _vista!.Sites.First(s => s.Site == site).Linhas.First(l => l.Canal == canal);
        AbrirMenu(site, linha, _sites[site].Lista, Point.Empty);
        return _menu.Items.Cast<ToolStripItem>().Select(i => i.Text + (i.Enabled ? "" : " [off]")).ToList();
    }

    internal void EscolherNoMenu(int item) => _menu.Items[item].PerformClick();

    internal void EscolherBonus(SiteLive site, int indice)
    {
        _escolhas[site].SelectedIndex = indice;
        MudarBonus(site);
    }

    internal void RolarAteCanais() => AutoScrollPosition = new Point(0, Math.Max(0, Fluxo.Top - AutoScrollPosition.Y + _soNoAr.Top - 8));

    internal void FotoChegou()
    {
        foreach (var site in _sites.Values)
            site.Lista.Invalidate();
    }

    public void Mostrar(MomentoLives momento)
    {
        if (_momento is { } antes && antes.Conta != momento.Conta)
            _menu.Close();
        Desenhar(momento);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
            _menu.Dispose();
        base.Dispose(disposing);
    }

    private static TableLayoutPanel Grade(int colunas) => new() { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, ColumnCount = colunas, Margin = new Padding(2, 2, 2, 4) };

    private static Label Celula(string texto = "") => new() { AutoSize = true, Text = texto, ForeColor = Theme.Muted, Margin = new Padding(0, 3, 18, 3) };

    private void Empilhar(params Control[] controles)
    {
        foreach (var c in controles)
            Fluxo.Empilhado(c);
    }

    private void MontarBonus()
    {
        for (var b = 0; b < Tipos.Length; b++)
            _bonus.Controls.Add(Celula(ResgateManual.Nome(Tipos[b])), 0, b + 1);
        for (var s = 0; s < Sites.Length; s++)
        {
            _bonus.Controls.Add(Celula(Sites[s].ToString()), s + 1, 0);
            for (var b = 0; b < Tipos.Length; b++)
                _bonus.Controls.Add(_celulas[b, s] = Celula(), s + 1, b + 1);
        }
    }

    private void MontarEscolhas()
    {
        for (var i = 0; i < Sites.Length; i++)
        {
            var site = Sites[i];
            var escolha = Combo(130);
            escolha.AccessibleName = $"Bônus da {site}";
            foreach (var (_, texto) in VistaLives.OpcoesBonus)
                escolha.Items.Add(texto);
            escolha.SelectionChangeCommitted += (_, _) => MudarBonus(site);
            escolha.MouseWheel += (_, e) =>
            {
                if (!escolha.DroppedDown && e is HandledMouseEventArgs roda)
                    roda.Handled = true;
            };
            _escolhas[site] = escolha;
            _resgate.Controls.Add(new Label { AutoSize = true, Text = $"Bônus da {site}", ForeColor = Theme.Muted, Margin = new Padding(0, 8, 14, 0) }, 0, i);
            _resgate.Controls.Add(escolha, 1, i);
        }
    }

    private void MudarBonus(SiteLive site)
    {
        var indice = _escolhas[site].SelectedIndex;
        if (indice >= 0)
            Mudou(m => Acoes?.MudarBonusLive(m.Conta, site, VistaLives.OpcoesBonus[indice].Bonus));
    }

    private void Mudou(Action<MomentoLives> agir)
    {
        if (!_preenchendo && _momento is { } momento)
            agir(momento);
    }

    private void Desenhar(MomentoLives momento)
    {
        var vista = VistaLives.Montar(momento, _soNoAr.Checked);
        var igual = _momento is { } antes && _vista is { } v && v.Textos() == vista.Textos() && Fotos(v).SequenceEqual(Fotos(vista)) && Campos(antes).SequenceEqual(Campos(momento));
        _momento = momento;
        _vista = vista;
        if (!igual)
            Redesenhar(() => Preencher(momento, vista));
    }

    private static IEnumerable<(Uri?, bool)> Fotos(VistaLives v) => v.Sites.SelectMany(s => s.Linhas).Select(l => (l.Foto, l.Aberta));

    private static IEnumerable<object?> Campos(MomentoLives m) => new object?[] { m.Conta, m.Ligada, m.Guarda, m.BauTwitch }.Concat(m.Sites.Select(s => (object?)s.Bonus));

    private void Preencher(MomentoLives m, VistaLives v)
    {
        _preenchendo = true;
        try
        {
            TextoDaAba = v.Textos();
            _ligar.Checked = m.Ligada;
            _guarda.Checked = m.Guarda;
            _bau.Checked = m.BauTwitch;
            Definir(_aviso, v.Aviso);
            Definir(_mensagem, v.Mensagem);
            Definir(_avisoBonus, v.AvisoBonus);
            _bonus.Visible = v.AvisoBonus is null;
            for (var b = 0; b < v.Bonus.Count; b++)
                for (var s = 0; s < v.Bonus[b].Celulas.Count; s++)
                {
                    _celulas[b, s].Text = v.Bonus[b].Celulas[s].Texto;
                    _celulas[b, s].ForeColor = ListaCanais.Cor(v.Bonus[b].Celulas[s].Tom);
                }
            foreach (var site in m.Sites)
            {
                var escolha = _escolhas[site.Site];
                var indice = Enumerable.Range(0, VistaLives.OpcoesBonus.Count).First(i => VistaLives.OpcoesBonus[i].Bonus == site.Bonus);
                if (!escolha.DroppedDown && escolha.SelectedIndex != indice)
                    escolha.SelectedIndex = indice;
            }
            foreach (var site in v.Sites)
            {
                var partes = _sites[site.Site];
                Definir(partes.Titulo, site.Titulo);
                Definir(partes.Problema, site.Problema);
                Definir(partes.Vazio, site.Vazio);
                partes.Lista.Definir(site.Linhas);
            }
            Definir(_resgates, string.Join("\n", v.Resgates));
        }
        finally
        {
            _preenchendo = false;
        }
    }

    private void AbrirMenu(SiteLive site, LinhaCanalLive linha, Control dono, Point onde)
    {
        if (_momento is not { } momento || Acoes is not { } acoes)
            return;
        var conta = momento.Conta;
        _menu.Items.Clear();
        void Item(string texto, bool pode, Action agir) =>
            _menu.Items.Add(new ToolStripMenuItem(texto, null, (_, _) =>
            {
                if (_momento?.Conta == conta)
                    agir();
            })
            { Enabled = pode });
        Item(linha.TextoResgatar, linha.PodeResgatar, () => acoes.ResgatarAgora(conta, site, linha.Canal));
        if (linha.Vaga == AcaoVaga.Fechar)
            Item("Fechar nesta conta", linha.PodeMudarVaga, () => acoes.FecharCanal(conta, site, linha.Canal));
        else
            Item("Abrir nesta conta", linha.PodeMudarVaga, () => acoes.AbrirCanal(conta, site, linha.Canal));
        Item("Mostrar pontos", linha.PodeMostrarPontos, () => acoes.MostrarPontos(conta, site));
        _menu.Items.Add(new ToolStripSeparator());
        Item("Abrir no navegador", true, () => acoes.AbrirNoNavegador(site, linha.Canal));
        _menu.Show(dono, onde);
    }
}

internal sealed class LinhaQueQuebra : FlowLayoutPanel, IEncaixavel
{
    public LinhaQueQuebra()
    {
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Margin = new Padding(2);
    }

    public void Encaixar(int largura)
    {
        if (MaximumSize.Width != largura)
            MaximumSize = new Size(largura, 0);
    }
}
