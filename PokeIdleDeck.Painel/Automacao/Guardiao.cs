using System.Globalization;
using PokeIdleDeck.Painel.Protocolo;

namespace PokeIdleDeck.Painel.Automacao;

public enum RazaoBloqueio
{
    Simulado,
    Pausado,
    SemConexao,
    NaTorre,
    AcaoDesligada,
}

public sealed record DecisaoGuardiao(bool Liberado, RazaoBloqueio? Razao, string? Motivo = null)
{
    public static DecisaoGuardiao Livre { get; } = new(true, null);
}

public static class OrigensAutomacao
{
    public const string Usuario = "usuario";
    public const string Viagem = "viagem";
    public const string Rotacao = "rotacao";
    public const string Farm = "farm";
    public const string TopCatch = "top-catch";
    public const string Caidos = "caidos";
    public const string AutoBallDex = "auto-ball-dex";
    public const string Reposicao = "reposicao";
    public const string MelhorAtivo = "melhor-ativo";
    public const string Cura = "cura";
    public const string Passe = "passe";
    public const string Prey = "prey";

    public static bool AcaoLigada(PreferenciasAutomacao p, string origem) => origem switch
    {
        Viagem => p.Viagem,
        Rotacao => p.Rotacao.Ligada,
        Farm => p.Farm.Ligado,
        TopCatch => p.TopCatch.Ligado,
        Caidos => p.AutoBallDex || p.BolaSemParar,
        AutoBallDex => p.AutoBallDex,
        Reposicao => p.Reposicao.Ligada,
        MelhorAtivo => p.MelhorAtivo,
        Cura => p.Cura.Ligada,
        Passe => p.Passe,
        Prey => p.Prey,
        _ => false,
    };
}

public sealed class Guardiao
{
    public const int FalhasParaRecuar = 5;

    private readonly Func<PreferenciasAutomacao> _preferencias;
    private readonly Func<bool> _conectado;
    private readonly Func<bool> _naTorre;
    private readonly Func<long?> _pausaAte;
    private readonly Func<long> _agora;
    private int _falhas;

    public Guardiao(Func<PreferenciasAutomacao> preferencias, Func<bool> conectado, Func<bool> naTorre, Func<long?> pausaAte, Func<long> agora)
    {
        _preferencias = preferencias;
        _conectado = conectado;
        _naTorre = naTorre;
        _pausaAte = pausaAte;
        _agora = agora;
    }

    public bool Manual => _preferencias().Modo == ModoAutomacao.Manual;

    public DecisaoGuardiao Avaliar(Comando comando, string origem)
    {
        if (Comandos.DeLeitura.Contains(comando.T))
            return DecisaoGuardiao.Livre;
        if (origem == OrigensAutomacao.Usuario)
            return Conexao() ?? Torre(origem) ?? DecisaoGuardiao.Livre;
        var p = _preferencias();
        if (p.Modo != ModoAutomacao.Automatico)
            return new(false, RazaoBloqueio.Simulado, "simulado");
        if (_pausaAte() is long ate && ate > _agora())
            return new(false, RazaoBloqueio.Pausado, "pausado até " + DateTimeOffset.FromUnixTimeMilliseconds(ate).ToLocalTime().ToString("HH:mm", CultureInfo.InvariantCulture));
        if (Conexao() is { } semConexao)
            return semConexao;
        if (Torre(origem) is { } torre)
            return torre;
        if (!OrigensAutomacao.AcaoLigada(p, origem))
            return new(false, RazaoBloqueio.AcaoDesligada, "ação desligada");
        return DecisaoGuardiao.Livre;
    }

    public bool RegistrarResultado(bool enviado, MotivoRecusa? recusa)
    {
        if (enviado)
        {
            _falhas = 0;
            return false;
        }
        if (recusa is not (MotivoRecusa.Invalido or MotivoRecusa.Erro or MotivoRecusa.Timeout))
            return false;
        if (++_falhas < FalhasParaRecuar)
            return false;
        _falhas = 0;
        return true;
    }

    private DecisaoGuardiao? Conexao() => _conectado() ? null : new(false, RazaoBloqueio.SemConexao, "sem conexão");

    private DecisaoGuardiao? Torre(string origem) =>
        _naTorre() && origem is not (OrigensAutomacao.Caidos or OrigensAutomacao.AutoBallDex or OrigensAutomacao.Passe) ? new(false, RazaoBloqueio.NaTorre, "na Torre") : null;
}
