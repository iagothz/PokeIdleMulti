namespace PokeIdleDeck.Painel.Apresentacao;

public sealed class CacheMeta(Func<long> relogio, long validadeMs)
{
    private readonly Dictionary<string, (long Em, ResultadoMeta? Valor)> _valores = new();

    public ResultadoMeta? Obter(string chave, Func<ResultadoMeta?> calcular)
    {
        var agora = relogio();
        if (_valores.TryGetValue(chave, out var guardado) && agora - guardado.Em <= validadeMs)
            return guardado.Valor;
        if (_valores.Count > 16)
            _valores.Clear();
        var valor = calcular();
        _valores[chave] = (agora, valor);
        return valor;
    }
}
