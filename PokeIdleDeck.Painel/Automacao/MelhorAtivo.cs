using PokeIdleDeck.Painel.Protocolo;
using PokeIdleDeck.Painel.Registro;

namespace PokeIdleDeck.Painel.Automacao;

public sealed class MelhorAtivo
{
    public const long EsperaTrocaAtivoMs = 3_500;
    public const int TentativasTroca = 3;

    private readonly IContextoAutomacao _ctx;
    private readonly Func<string, string?> _melhorDaHunt;
    private bool _tratou;
    private string? _slugTratado;
    private int _tentativas;
    private long _ultimaTroca = long.MinValue / 2;

    public MelhorAtivo(IContextoAutomacao ctx, Func<string, string?> melhorDaHunt)
    {
        _ctx = ctx;
        _melhorDaHunt = melhorDaHunt;
    }

    public string? Tique()
    {
        var j = _ctx.Jogador();
        if (j is null)
            return null;
        var slug = j.NoCentro ? null : j.HuntSlug;
        if (!_tratou || slug != _slugTratado)
        {
            _tratou = true;
            _slugTratado = slug;
            _tentativas = 0;
        }
        if (string.IsNullOrEmpty(slug) || _tentativas >= TentativasTroca)
            return null;
        var alvo = _melhorDaHunt(slug);
        if (string.IsNullOrEmpty(alvo) || alvo == j.ActiveId)
        {
            _tentativas = TentativasTroca;
            return null;
        }
        var agora = _ctx.Agora();
        if (agora - _ultimaTroca < EsperaTrocaAtivoMs)
            return null;
        if (!_ctx.Enviar(Comando.TeamActive(alvo), "melhor-ativo"))
            return null;
        _ultimaTroca = agora;
        _tentativas++;
        _ctx.Log.Info("Ativo trocado pelo melhor da hunt", Ctx.De(("slug", slug), ("pokemonId", alvo)));
        return alvo;
    }
}
