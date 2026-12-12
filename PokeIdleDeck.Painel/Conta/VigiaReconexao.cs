namespace PokeIdleDeck.Painel.Conta;

public enum AcaoVigia
{
    Nada,
    Recarregar,
}

public sealed record DecisaoVigia(AcaoVigia Acao, string? Status);

public sealed class VigiaReconexao
{
    public const string EstadoJogo = "jogo";
    public const string EstadoOutroAparelho = "aberta em outro lugar";
    public const string PrefixoAvisoJogo = "aviso do jogo";

    public static readonly TimeSpan QuedaMinima = TimeSpan.FromSeconds(90);
    public static readonly IReadOnlyList<TimeSpan> Esperas = [TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(2), TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(10)];
    public static readonly TimeSpan EsperaOutroAparelho = TimeSpan.FromMinutes(5);

    private static readonly DecisaoVigia Nada = new(AcaoVigia.Nada, null);
    private static readonly HashSet<string> EsperamAPessoa = ["login", "confirmar-email", "escolher-nick"];

    private bool _conectou;
    private DateTimeOffset? _quedaDesde;
    private DateTimeOffset? _proximaTentativa;
    private int _tentativas;
    private DateTimeOffset? _outroDesde;
    private bool _retomouOutro;

    public bool Ligado { get; set; } = true;

    public bool AguardandoClique { get; private set; }

    public DecisaoVigia Avaliar(string estado, DateTimeOffset agora)
    {
        if (estado == EstadoJogo)
        {
            _conectou = true;
            ZerarQueda();
            _outroDesde = null;
            return Nada;
        }
        if (!Ligado || estado.StartsWith(PrefixoAvisoJogo, StringComparison.Ordinal) || EsperamAPessoa.Contains(estado))
            return Nada;
        if (estado == EstadoOutroAparelho)
            return OutroAparelho(agora);
        return Queda(agora);
    }

    public void Retomar()
    {
        AguardandoClique = false;
        _retomouOutro = false;
        _outroDesde = null;
        ZerarQueda();
    }

    private DecisaoVigia OutroAparelho(DateTimeOffset agora)
    {
        if (_retomouOutro)
        {
            AguardandoClique = true;
            return new(AcaoVigia.Nada, "aberta em outro aparelho");
        }
        _outroDesde ??= agora;
        var hora = _outroDesde.Value + EsperaOutroAparelho;
        if (agora < hora)
            return new(AcaoVigia.Nada, $"aberta em outro aparelho · retomo em {Minutos(hora - agora)} min");
        _outroDesde = null;
        _retomouOutro = true;
        return new(AcaoVigia.Recarregar, "aberta em outro aparelho · retomando");
    }

    private DecisaoVigia Queda(DateTimeOffset agora)
    {
        if (!_conectou)
            return Nada;
        _quedaDesde ??= agora;
        var hora = _proximaTentativa ?? _quedaDesde.Value + QuedaMinima;
        if (agora < hora)
            return new(AcaoVigia.Nada, $"reconectando em {Minutos(hora - agora)} min");
        var espera = Esperas[Math.Min(_tentativas, Esperas.Count - 1)];
        _tentativas++;
        _proximaTentativa = agora + espera;
        return new(AcaoVigia.Recarregar, $"reconectando em {Minutos(espera)} min");
    }

    private void ZerarQueda()
    {
        _quedaDesde = null;
        _proximaTentativa = null;
        _tentativas = 0;
    }

    private static int Minutos(TimeSpan falta) => Math.Max(1, (int)Math.Ceiling(falta.TotalMinutes));
}
