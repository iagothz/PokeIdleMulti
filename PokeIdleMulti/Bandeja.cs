using System.Runtime.InteropServices;
using PokeIdleDeck.Painel.Apresentacao;
using PokeIdleDeck.Painel.Registro;

namespace PokeIdleMulti;

internal sealed class Bandeja : IDisposable
{
    private const int DuracaoAvisoMs = 8_000;
    private const int RestaurarJanela = 9;
    private readonly Form _janela;
    private readonly ILogPainel _log;
    private readonly NotifyIcon _icone;
    private readonly ContextMenuStrip _menu = new();
    private readonly ITaskbarList? _barra;
    private bool _escondida;

    public Bandeja(Form janela, ILogPainel log)
    {
        _janela = janela;
        _log = log;
        _menu.Items.Add(VistaOpcoes.TextoAbrirDeck, null, (_, _) => Restaurar());
        _menu.Items.Add(VistaOpcoes.TextoFecharDeck, null, (_, _) => janela.Close());
        _icone = new NotifyIcon { Icon = Theme.AppIcon, Text = "PokeIdle Deck", ContextMenuStrip = _menu };
        _icone.MouseDoubleClick += (_, e) =>
        {
            if (e.Button == MouseButtons.Left)
                Restaurar();
        };
        _icone.BalloonTipClicked += (_, _) => Restaurar();
        try
        {
            _barra = (ITaskbarList)new TaskbarList();
            Marshal.ThrowExceptionForHR(_barra.HrInit());
        }
        catch (Exception erro) when (erro is COMException or InvalidCastException)
        {
            _barra = null;
            _log.Error("Falha ao acessar a barra de tarefas; minimizar para a bandeja fica indisponível", null, erro);
        }
        janela.Resize += AoRedimensionar;
    }

    public bool Minimizar { get; private set; }

    public bool Avisos { get; private set; }

    public bool Visivel => _icone.Visible;

    public bool Escondida => _escondida;

    public void Aplicar(bool minimizar, bool avisos)
    {
        Minimizar = minimizar;
        Avisos = avisos;
        _icone.Visible = minimizar || avisos;
        Ajustar();
    }

    public void Avisar(string titulo, string texto)
    {
        if (Avisos)
            _icone.ShowBalloonTip(DuracaoAvisoMs, titulo, texto, ToolTipIcon.Info);
    }

    public void Restaurar()
    {
        if (_janela.WindowState == FormWindowState.Minimized)
            ShowWindow(_janela.Handle, RestaurarJanela);
        _janela.Activate();
        Ajustar();
    }

    public void Dispose()
    {
        _janela.Resize -= AoRedimensionar;
        _icone.Visible = false;
        _icone.Dispose();
        _menu.Dispose();
    }

    private void AoRedimensionar(object? origem, EventArgs e) => Ajustar();

    private void Ajustar()
    {
        var esconder = Minimizar && _janela.WindowState == FormWindowState.Minimized;
        if (_barra is null || esconder == _escondida || !_janela.IsHandleCreated)
            return;
        var codigo = esconder ? _barra.DeleteTab(_janela.Handle) : _barra.AddTab(_janela.Handle);
        if (codigo < 0)
        {
            _log.Warn("Falha ao mudar o botão da barra de tarefas", new Dictionary<string, object?> { ["hresult"] = codigo });
            return;
        }
        _escondida = esconder;
    }

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr janela, int comando);

    [ComImport, Guid("56FDF344-FD6D-11d0-958A-006097C9A090")]
    private class TaskbarList
    {
    }

    [ComImport, Guid("56FDF342-FD6D-11d0-958A-006097C9A090"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface ITaskbarList
    {
        [PreserveSig]
        int HrInit();

        [PreserveSig]
        int AddTab(IntPtr janela);

        [PreserveSig]
        int DeleteTab(IntPtr janela);
    }
}
