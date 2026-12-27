namespace PokeIdleDeck.Painel.Automacao;

internal sealed class EsperaPedidos(long repetirMs, long seguradoMs)
{
    private readonly Dictionary<string, long> _ate = new();

    public bool Pode(string chave, long agora) =>
        !_ate.TryGetValue(chave, out var ate) || agora >= ate || ate - agora > repetirMs;

    public void Encurtar(long agora)
    {
        foreach (var chave in _ate.Where(e => e.Value > agora + seguradoMs).Select(e => e.Key).ToList())
            _ate[chave] = agora + seguradoMs;
    }

    public void Registrar(string chave, long agora, bool enviado)
    {
        foreach (var vencida in _ate.Where(e => e.Value <= agora).Select(e => e.Key).ToList())
            _ate.Remove(vencida);
        _ate[chave] = agora + (enviado ? repetirMs : seguradoMs);
    }
}
