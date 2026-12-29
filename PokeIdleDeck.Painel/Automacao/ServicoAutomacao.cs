using PokeIdleDeck.Painel.Dominio;
using PokeIdleDeck.Painel.Protocolo;
using PokeIdleDeck.Painel.Registro;

namespace PokeIdleDeck.Painel.Automacao;

public sealed record DependenciasAutomacao(
    Func<Jogador?> Jogador,
    Postar Postar,
    Func<long> Agora,
    ILogPainel Log,
    int PrimeiroIdComando = 1,
    Func<bool>? Conectado = null,
    Func<EstadoPasse?>? Passe = null,
    Func<PreyDoDia?>? Prey = null,
    Func<int, string?>? NomeEspecie = null);

public sealed record StatusPrey(PreyDoDia Dia, IReadOnlyList<string?> Nomes);

public sealed record ModeloAutomacao(
    StatusViagem? Viagem,
    ResultadoViagem? UltimaViagem,
    IReadOnlyList<RegistroComando> Comandos,
    bool NaTorre = false,
    EstadoPasse? Passe = null,
    StatusPrey? Prey = null,
    double? NivelTreinador = null,
    bool? AutoVenda = null);

public sealed class ServicoAutomacao
{
    private const string OrigemTopCatch = "top-catch";

    private readonly DependenciasAutomacao _d;
    private readonly Viagem _viagem;

    public ServicoAutomacao(DependenciasAutomacao d)
    {
        _d = d;
        Emissor = new Emissor(d.Postar, new Guardiao(d.Conectado ?? (() => true), NaTorre), d.Agora, d.Log, d.PrimeiroIdComando);
        _viagem = new Viagem(new Contexto(this));
    }

    public Emissor Emissor { get; }

    public void PedirTopCatch(bool ranking = false)
    {
        Emissor.Enviar(Comando.TopCatchPedir(), OrigemTopCatch);
        if (ranking)
            Emissor.Enviar(Comando.RankingPedir(), OrigemTopCatch);
    }

    public bool DefinirAutoVenda(bool ativo) => Emissor.Enviar(Comando.ShopAutoVendaDepot(ativo), OrigensAutomacao.Usuario);

    public bool Viajar(string slug)
    {
        if (NaTorre() || _d.Jogador() is null)
            return false;
        _viagem.Iniciar(slug);
        return true;
    }

    public void CancelarViagem() => _viagem.Cancelar();

    public void Tique()
    {
        if (_d.Jogador() is null || NaTorre())
            _viagem.Cancelar();
        else
            _viagem.Tique();
    }

    public void AoResultado(int id, bool enviado, MotivoRecusa? recusa)
    {
        Emissor.AoResultado(id, enviado, recusa);
        if (!enviado && recusa != MotivoRecusa.Timeout && Emissor.Historico().FirstOrDefault(r => r.Id == id) is { T: "hunt.select" } viagem)
            _viagem.AoRecusar(viagem.Resumo);
    }

    public ModeloAutomacao Modelo() => new(
        _viagem.Status,
        _viagem.Ultimo,
        Emissor.Historico(),
        NaTorre(),
        _d.Passe?.Invoke(),
        StatusDoPrey(),
        _d.Jogador()?.Level,
        _d.Jogador()?.Automacao.AutoVendaDepot);

    private bool NaTorre() => _d.Jogador()?.NaTorre == true;

    private StatusPrey? StatusDoPrey() => _d.Prey?.Invoke() is { } dia
        ? new StatusPrey(dia, dia.Cartelas.Select(c => c?.Pk is int pk ? _d.NomeEspecie?.Invoke(pk) ?? $"#{pk}" : null).ToList())
        : null;

    private sealed class Contexto(ServicoAutomacao s) : IContextoAutomacao
    {
        public ILogPainel Log => s._d.Log;

        public long Agora() => s._d.Agora();

        public Jogador? Jogador() => s._d.Jogador();

        public bool Enviar(Comando? comando, string origem) => s.Emissor.Enviar(comando, origem);
    }
}
