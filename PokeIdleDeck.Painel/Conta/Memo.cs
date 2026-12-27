namespace PokeIdleDeck.Painel.Conta;

internal sealed class Memo<T>
{
    private object?[]? _chave;
    private T _valor = default!;

    public T Obter(object?[] chave, Func<T> calcular)
    {
        if (_chave is not null && _chave.Length == chave.Length && _chave.Zip(chave).All(p => ReferenceEquals(p.First, p.Second) || Equals(p.First, p.Second)))
            return _valor;
        _valor = calcular();
        _chave = chave;
        return _valor;
    }
}
