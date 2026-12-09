using PokeIdleDeck.Painel.Dominio;

namespace PokeIdleDeck.Painel.Analise;

public static class Bicicleta
{
    public static double FatorBike(Raridade? raridade) => raridade is Raridade r ? CasasBikes.FatorPassoBike[r] : 1;
}
