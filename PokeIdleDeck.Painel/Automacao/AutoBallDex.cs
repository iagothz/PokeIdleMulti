using PokeIdleDeck.Painel.Dominio;
using PokeIdleDeck.Painel.Protocolo;
using PokeIdleDeck.Painel.Registro;

namespace PokeIdleDeck.Painel.Automacao;

public enum DecisaoAutoBall
{
    Ligou,
    JaCapturada,
    JaLigado,
    SemVip,
    SemBola,
    Espera,
}

public sealed class AutoBallDex
{
    public const long EsperaReenvioMs = 5_000;

    private readonly IContextoAutomacao _ctx;
    private long _ultimoEnvio = long.MinValue / 2;
    private readonly HashSet<int> _simuladas = new();

    public AutoBallDex(IContextoAutomacao ctx) => _ctx = ctx;

    public static Comando? PacoteAutoSet(AutomacaoJogo a) => Comando.AutoSet(
        a.AutoBallAteCapturar, a.AutoBallSemParar, a.AutoBall, a.BallIds, a.AutoRevive, a.ReviveIds,
        a.AutoPotion, a.PotionIds, a.HpLimiar, a.AutoVoltarHunt, a.PvpAutoFila);

    public static IReadOnlyList<long> BolasComEstoque(Jogador j) => j.Bolas
        .Where(b => b.Value > 0 && long.TryParse(b.Key, out _))
        .Select(b => long.Parse(b.Key))
        .OrderBy(id => id)
        .ToList();

    public DecisaoAutoBall? AoSpawn(int speciesId)
    {
        var j = _ctx.Jogador();
        if (j is null)
            return null;
        if (j.EspeciesCapturadas.Contains(speciesId))
            return DecisaoAutoBall.JaCapturada;
        if (!j.Vip)
            return DecisaoAutoBall.SemVip;
        var a = j.Automacao;
        if (a.AutoBallAteCapturar || a.AutoBallSemParar || a.AutoBall || _simuladas.Contains(speciesId))
            return DecisaoAutoBall.JaLigado;
        var agora = _ctx.Agora();
        if (agora - _ultimoEnvio < EsperaReenvioMs)
            return DecisaoAutoBall.Espera;
        var ballIds = a.BallIds.Count > 0 ? a.BallIds : BolasComEstoque(j);
        if (ballIds.Count == 0)
        {
            _ctx.Log.Warn("Espécie nova sem bola para capturar", Ctx.De(("speciesId", speciesId)));
            return DecisaoAutoBall.SemBola;
        }
        var pacote = PacoteAutoSet(a with { AutoBallAteCapturar = true, AutoBallSemParar = false, BallIds = ballIds });
        if (!_ctx.Enviar(pacote, "auto-ball-dex"))
            return null;
        _ultimoEnvio = agora;
        if (_ctx.UltimoEnvioSimulado)
            _simuladas.Add(speciesId);
        _ctx.Log.Info("Bola até capturar ligada para espécie fora da pokédex", Ctx.De(("speciesId", speciesId)));
        return DecisaoAutoBall.Ligou;
    }
}
