using PokeIdleDeck.Painel.Dominio;
using PokeIdleDeck.Painel.Protocolo;

namespace PokeIdleDeck.Painel.Automacao;

public sealed record OpcoesPrey(
    Func<PreyDoDia?> Prey,
    Func<Hunt?> HuntAtual,
    Func<IReadOnlyList<Hunt>> MelhoresHunts,
    Func<bool> Viajando,
    Func<ModoAutomacao> Modo);

public sealed record StatusPrey(PreyDoDia Dia, IReadOnlyList<string?> Nomes, IReadOnlyList<string?> Motivos);

public sealed class PreyAutomatico(IContextoAutomacao ctx, OpcoesPrey o)
{
    public const int MaximoHunts = 10;
    public const long RepetirMs = 10 * 60_000;
    public const long SeguradoMs = 60_000;
    public const long EntreEnviosMs = 15_000;
    public const string MotivoNenhumServe = "nenhum dos sorteados aparece na hunt atual nem nas 10 melhores; escolha no jogo";
    public const string MotivoSemRanking = "esperando o ranking das hunts";
    public const string MotivoViajando = "esperando a viagem terminar";
    public const string MotivoDoJogador = "lista roletada por você; escolha no jogo";

    private readonly EsperaPedidos _espera = new(RepetirMs, SeguradoMs);
    private readonly string?[] _motivos = new string?[PreyDoDia.TotalCartelas];
    private long? _ultimoEnvio;

    public string? Motivo(int cartela) => _motivos[cartela];

    public void Reiniciar() => Array.Clear(_motivos);

    public void AoRecusar() => _espera.Encurtar(ctx.Agora());

    public void Tique()
    {
        Reiniciar();
        if (o.Prey() is not { } prey)
            return;
        for (var i = 0; i < prey.Liberadas; i++)
            if (Pedido(prey, i) is { } pedido && Enviar(prey, i, pedido))
                return;
    }

    private Comando? Pedido(PreyDoDia prey, int i)
    {
        if (prey.Cartelas[i] is not { } c)
            return Comando.PreyRoletarGratis(i, prey.Dia);
        if (c.Pk is not null)
            return null;
        var (pk, motivo) = Escolher(c);
        _motivos[i] = motivo;
        return pk is int id ? Comando.PreyEscolher(i, prey.Dia, id) : null;
    }

    private (int? Pk, string? Motivo) Escolher(CartelaPrey c)
    {
        if (c.RoletadasDeLista > 0)
            return (null, MotivoDoJogador);
        if (o.Viajando())
            return (null, MotivoViajando);
        if (o.HuntAtual() is { } atual && MaisComum(atual, c.Lista) is int daAtual)
            return (daAtual, null);
        var melhores = o.MelhoresHunts();
        if (melhores.Count == 0)
            return (null, MotivoSemRanking);
        foreach (var hunt in melhores.Take(MaximoHunts))
            if (MaisComum(hunt, c.Lista) is int doRanking)
                return (doRanking, null);
        return (null, MotivoNenhumServe);
    }

    private static int? MaisComum(Hunt hunt, IReadOnlyList<int> lista) => hunt.Especies
        .Where(e => e.Pontos > 0 && lista.Contains(e.PokeId))
        .GroupBy(e => e.PokeId)
        .OrderByDescending(g => g.Sum(e => e.Pontos))
        .Select(g => (int?)g.Key)
        .FirstOrDefault();

    private bool Enviar(PreyDoDia prey, int cartela, Comando pedido)
    {
        var chave = $"{o.Modo()}:{prey.Dia}:{cartela}:{pedido.T}";
        var agora = ctx.Agora();
        var entreEnvios = o.Modo() == ModoAutomacao.Automatico && _ultimoEnvio is long u && agora - u is >= 0 and < EntreEnviosMs;
        if (entreEnvios || !_espera.Pode(chave, agora))
            return false;
        var enviado = ctx.Enviar(pedido, OrigensAutomacao.Prey);
        _espera.Registrar(chave, agora, enviado);
        if (enviado && o.Modo() == ModoAutomacao.Automatico)
            _ultimoEnvio = agora;
        return true;
    }
}
