namespace PokeIdleDeck.Painel.Conta;

public interface IConsultaConta
{
    Task<T> Consultar<T>(Func<AplicacaoConta, T> consulta);
}
