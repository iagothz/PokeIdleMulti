using PokeIdleDeck.Painel.Protocolo;
using PokeIdleDeck.Painel.Registro;

namespace PokeIdleDeck.Painel.Automacao;

public enum FimViagem
{
    Chegou,
    TempoEsgotado,
    Cancelada,
    TrocaManual,
    NaoEnviada,
}

public sealed record StatusViagem(string Alvo, long Desde);

public sealed record ResultadoViagem(string Alvo, FimViagem Fim, long Em);

public sealed class Viagem(IContextoAutomacao ctx, long limiteMs = Viagem.LimiteViagemMs)
{
    public const long LimiteViagemMs = 60_000;
    public const long CliqueRepetidoMs = 1_000;

    private string? _slugVisto;

    public StatusViagem? Status { get; private set; }

    public ResultadoViagem? Ultimo { get; private set; }

    public void Iniciar(string alvo)
    {
        var agora = ctx.Agora();
        if (Status is { } atual)
        {
            if (atual.Alvo == alvo && agora - atual.Desde < CliqueRepetidoMs)
                return;
            Terminar(FimViagem.Cancelada);
        }
        _slugVisto = ctx.Jogador()?.HuntSlug;
        Status = new StatusViagem(alvo, agora);
        ctx.Log.Info("Viagem iniciada", Ctx.De(("alvo", alvo)));
        if (Chegou())
            Terminar(FimViagem.Chegou);
        else if (!ctx.Enviar(Comando.HuntSelect(alvo), OrigensAutomacao.Usuario))
            Terminar(FimViagem.NaoEnviada);
    }

    public void Cancelar() => Terminar(FimViagem.Cancelada);

    public void AoRecusar(string alvo)
    {
        if (Status?.Alvo == alvo)
            Terminar(FimViagem.NaoEnviada);
    }

    public void Tique()
    {
        if (Status is not { } s)
            return;
        var slug = ctx.Jogador()?.HuntSlug;
        if (Chegou())
        {
            Terminar(FimViagem.Chegou);
            return;
        }
        if (slug != _slugVisto && slug is not null && slug != s.Alvo)
        {
            Terminar(FimViagem.TrocaManual);
            return;
        }
        _slugVisto = slug;
        if (ctx.Agora() - s.Desde >= limiteMs)
            Terminar(FimViagem.TempoEsgotado);
    }

    private bool Chegou() => ctx.Jogador() is { NoCentro: false } j && j.HuntSlug == Status?.Alvo;

    private void Terminar(FimViagem fim)
    {
        if (Status is not { } s)
            return;
        Status = null;
        Ultimo = new ResultadoViagem(s.Alvo, fim, ctx.Agora());
        var contexto = Ctx.De(("alvo", s.Alvo), ("fim", fim.ToString()));
        if (fim is FimViagem.Chegou or FimViagem.Cancelada)
            ctx.Log.Info("Viagem encerrada", contexto);
        else
            ctx.Log.Warn("Viagem interrompida", contexto);
    }
}
