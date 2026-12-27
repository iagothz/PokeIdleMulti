using PokeIdleDeck.Painel.Dominio;
using PokeIdleDeck.Painel.Protocolo;

namespace PokeIdleDeck.Painel.Automacao;

public sealed class ColetaPasse(IContextoAutomacao ctx, Func<EstadoPasse?> passe, Func<ModoAutomacao> modo)
{
    public const long RepetirMs = 10 * 60_000;
    public const long SeguradoMs = 60_000;

    private readonly EsperaPedidos _espera = new(RepetirMs, SeguradoMs);

    public void AoRecusar() => _espera.Encurtar(ctx.Agora());

    public void Tique()
    {
        if (ctx.Jogador()?.Level is not double nivel || nivel < PasseBatalha.NivelMinimo || passe() is not { Pendente: true } p)
            return;
        var chave = $"{modo()}:{p.Dia}:{p.VipPendente}";
        var agora = ctx.Agora();
        if (!_espera.Pode(chave, agora))
            return;
        _espera.Registrar(chave, agora, ctx.Enviar(Comando.PasseResgatar(), OrigensAutomacao.Passe));
    }
}
