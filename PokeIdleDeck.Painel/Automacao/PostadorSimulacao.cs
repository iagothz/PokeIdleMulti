using PokeIdleDeck.Painel.Protocolo;
using PokeIdleDeck.Painel.Registro;

namespace PokeIdleDeck.Painel.Automacao;

public sealed class PostadorSimulacao
{
    private readonly Func<Comando, Task<ResultadoComando>> _enviarLeitura;
    private readonly Action<Action> _noLaco;
    private readonly ILogPainel _log;

    public PostadorSimulacao(Func<Comando, Task<ResultadoComando>> enviarLeitura, Action<Action> noLaco, ILogPainel log)
    {
        _enviarLeitura = enviarLeitura;
        _noLaco = noLaco;
        _log = log;
    }

    public event Action<int, bool, string?>? Resultado;

    public event Action<string, bool, MotivoRecusa?>? ResultadoPorTipo;

    public SituacaoComando Postar(int id, Comando comando)
    {
        if (!Comandos.DeLeitura.Contains(comando.T))
            return SituacaoComando.Simulado;
        _ = Task.Run(async () =>
        {
            bool enviado;
            string? motivo;
            MotivoRecusa? recusa;
            try
            {
                var r = await _enviarLeitura(comando).ConfigureAwait(false);
                enviado = r.Enviado;
                recusa = r.Motivo;
                motivo = r.Motivo?.ToString().ToLowerInvariant();
            }
            catch (Exception erro)
            {
                _log.Error("Falha ao enviar comando de leitura", Ctx.De(("id", id), ("t", comando.T)), erro);
                enviado = false;
                recusa = MotivoRecusa.Erro;
                motivo = "erro";
            }
            _noLaco(() =>
            {
                Resultado?.Invoke(id, enviado, motivo);
                ResultadoPorTipo?.Invoke(comando.T, enviado, recusa);
            });
        });
        return SituacaoComando.Enviado;
    }
}
