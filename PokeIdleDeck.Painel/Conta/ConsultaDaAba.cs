namespace PokeIdleDeck.Painel.Conta;

public sealed class ConsultaDaAba<T>
{
    private IConsultaConta? _alvo;
    private int _geracao;
    private bool _pendente;
    private Func<AplicacaoConta, T>? _ultimo;
    private Action<T>? _aplicar;
    private Action<Exception>? _falha;

    public bool EmAndamento { get; private set; }

    public bool Respondeu { get; private set; }

    public bool Falhou { get; private set; }

    public IConsultaConta? Alvo => _alvo;

    public void Trocar(IConsultaConta? alvo)
    {
        if (ReferenceEquals(alvo, _alvo))
            return;
        _alvo = alvo;
        _geracao++;
        Respondeu = false;
        Falhou = false;
    }

    public async Task Pedir(Func<AplicacaoConta, T> consulta, Action<T> aplicar, Action<Exception> falha)
    {
        _ultimo = consulta;
        _aplicar = aplicar;
        _falha = falha;
        if (EmAndamento)
        {
            _pendente = true;
            return;
        }
        EmAndamento = true;
        try
        {
            do
            {
                _pendente = false;
                if (_alvo is not { } alvo || _ultimo is not { } funcao)
                    break;
                var geracao = _geracao;
                var aplicarAgora = _aplicar!;
                var falhaAgora = _falha!;
                try
                {
                    var resultado = await alvo.Consultar(funcao);
                    if (geracao == _geracao && ReferenceEquals(alvo, _alvo))
                    {
                        Respondeu = true;
                        Falhou = false;
                        aplicarAgora(resultado);
                    }
                    else
                        _pendente = true;
                }
                catch (OperationCanceledException)
                {
                }
                catch (Exception erro) when (erro is not OutOfMemoryException)
                {
                    if (geracao == _geracao)
                        Falhou = true;
                    falhaAgora(erro);
                }
            }
            while (_pendente);
        }
        finally
        {
            EmAndamento = false;
        }
    }
}
