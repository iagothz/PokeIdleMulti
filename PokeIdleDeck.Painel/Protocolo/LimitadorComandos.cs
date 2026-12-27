namespace PokeIdleDeck.Painel.Protocolo;

public sealed record LimitesComando(int IntervaloPorTipoMs = 900, int MaximoPorMinuto = 90);

public sealed class LimitadorComandos(LimitesComando? limites = null)
{
    private readonly LimitesComando _limites = limites ?? new LimitesComando();
    private readonly Dictionary<string, long> _ultimoPorTipo = new();
    private readonly Queue<long> _janela = new();
    private readonly object _trava = new();

    public bool Permitir(string tipo, long agoraMs)
    {
        lock (_trava)
        {
            while (_janela.Count > 0 && agoraMs - _janela.Peek() >= 60_000)
                _janela.Dequeue();
            if (_janela.Count >= _limites.MaximoPorMinuto)
                return false;
            if (_ultimoPorTipo.TryGetValue(tipo, out var ultimo) && agoraMs - ultimo < _limites.IntervaloPorTipoMs)
                return false;
            _ultimoPorTipo[tipo] = agoraMs;
            _janela.Enqueue(agoraMs);
            return true;
        }
    }
}
