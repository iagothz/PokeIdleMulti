using PokeIdleDeck.Painel.Protocolo;
using PokeIdleDeck.Painel.Registro;

namespace PokeIdleDeck.Painel.Automacao;

public sealed class PostadorJogo
{
    private readonly Func<Comando, Task<ResultadoComando>> _enviar;
    private readonly Action<Action> _noLaco;
    private readonly ILogPainel _log;

    public PostadorJogo(Func<Comando, Task<ResultadoComando>> enviar, Action<Action> noLaco, ILogPainel log)
    {
        _enviar = enviar;
        _noLaco = noLaco;
        _log = log;
    }

    public event Action<int, bool, MotivoRecusa?>? Resultado;

    public event Action<string, bool, MotivoRecusa?>? ResultadoPorTipo;

    public SituacaoComando Postar(int id, Comando comando)
    {
        _ = Task.Run(async () =>
        {
            bool enviado;
            MotivoRecusa? recusa;
            try
            {
                var r = await _enviar(comando).ConfigureAwait(false);
                enviado = r.Enviado;
                recusa = r.Motivo;
            }
            catch (Exception erro)
            {
                _log.Error("Falha ao enviar comando", Ctx.De(("id", id), ("t", comando.T)), erro);
                enviado = false;
                recusa = MotivoRecusa.Erro;
            }
            _noLaco(() =>
            {
                Resultado?.Invoke(id, enviado, recusa);
                ResultadoPorTipo?.Invoke(comando.T, enviado, recusa);
            });
        });
        return SituacaoComando.Enviado;
    }
}
