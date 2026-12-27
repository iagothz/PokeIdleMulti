namespace PokeIdleDeck.Painel.Dominio.Sessao;

public sealed class MedidorFases(long pausaMaximaMs)
{
    private enum Fase
    {
        Luta,
        Deslocamento,
        Espera,
    }

    private Fases _fases = Fases.Zeradas;
    private Fase? _fase;
    private long _desde;
    private int _vivos;

    public void Registrar(EventoDeFase ev, long em)
    {
        if (ev.K == "spawn")
        {
            if (_vivos == 0)
                _fases = _fases with { Ondas = _fases.Ondas + 1 };
            _vivos++;
            if (_fase != Fase.Luta)
                Mudar(Fase.Deslocamento, em);
            return;
        }

        if (ev.K == "ataque" && ev.Por == "jogador")
        {
            if (_fase != Fase.Luta)
                Mudar(Fase.Luta, em);
            return;
        }

        if (ev.K == "morte" && ev.Quem == "selvagem")
        {
            _vivos = Math.Max(0, _vivos - 1);
            Mudar(_vivos > 0 ? Fase.Deslocamento : Fase.Espera, em);
        }
    }

    public Fases Resultado() => _fases;

    public Fases Previa(long agora)
    {
        if (_fase is not Fase f)
            return _fases;
        var duracao = agora - _desde;
        return duracao > 0 ? Somar(_fases, f, Math.Min(duracao, pausaMaximaMs)) : _fases;
    }

    public void Fechar(long em)
    {
        if (_fase is not Fase f)
            return;
        Mudar(f, em);
        _fase = null;
    }

    public void Reiniciar()
    {
        _fases = Fases.Zeradas;
        _fase = null;
        _desde = 0;
        _vivos = 0;
    }

    private void Mudar(Fase nova, long em)
    {
        if (_fase is Fase f)
        {
            var duracao = em - _desde;
            if (duracao > 0 && duracao <= pausaMaximaMs)
                _fases = Somar(_fases, f, duracao);
        }

        _fase = nova;
        _desde = em;
    }

    private static Fases Somar(Fases b, Fase f, long ms) => f switch
    {
        Fase.Luta => b with { LutaMs = b.LutaMs + ms },
        Fase.Deslocamento => b with { DeslocamentoMs = b.DeslocamentoMs + ms },
        _ => b with { EsperaMs = b.EsperaMs + ms },
    };
}
