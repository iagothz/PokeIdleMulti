using PokeIdleDeck.Painel.Dominio;
using PokeIdleDeck.Painel.Dominio.Sessao;

namespace PokeIdleDeck.Painel.Analise;

public static class Bicicleta
{
    public static double FatorBike(Raridade? raridade) => raridade is Raridade r ? CasasBikes.FatorPassoBike[r] : 1;

    public static Sessao AjustarSessaoABike(Sessao s, double fatorAtual)
    {
        if (!s.Bicicleta.Definido)
            return s;
        var fatorSessao = FatorBike(s.Bicicleta.Valor);
        var deslocamento = s.Fases?.DeslocamentoMs ?? 0;
        if (fatorSessao == fatorAtual || deslocamento <= 0 || fatorAtual <= 0)
            return s;
        var novo = (long)Js.Round(deslocamento * fatorSessao / fatorAtual);
        var copia = s.CopiaRasa();
        copia.MsAtivo = Math.Max(0, s.MsAtivo - deslocamento + novo);
        copia.Fases = s.Fases! with { DeslocamentoMs = novo };
        return copia;
    }
}
