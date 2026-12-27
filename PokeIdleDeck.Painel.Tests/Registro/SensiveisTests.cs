using System.Text.Json.Nodes;
using PokeIdleDeck.Painel.Registro;

namespace PokeIdleDeck.Painel.Tests.Registro;

public class SensiveisTests
{
    [Fact]
    public void Remove_chaves_sensiveis_em_qualquer_profundidade_e_mantem_o_resto()
    {
        var entrada = JsonNode.Parse("""
            {"t":"welcome","token":"x","a":[{"email":"e","b":1}],"c":{"CPF":"1","d":{"carteira":"w","ip":"1.2.3.4","e":null}}}
            """);
        var limpo = Sensiveis.Remover(entrada);
        Assert.Equal("""{"t":"welcome","a":[{"b":1}],"c":{"d":{"e":null}}}""", limpo!.ToJsonString());
        Assert.Equal("\"texto\"", Sensiveis.Remover(JsonValue.Create("texto"))!.ToJsonString());
    }

    [Fact]
    public void Reconhece_as_chaves_sem_diferenciar_maiusculas()
    {
        Assert.True(Sensiveis.EhSensivel("TokenSessao"));
        Assert.True(Sensiveis.EhSensivel("e-mail"));
        Assert.False(Sensiveis.EhSensivel("nick"));
        Assert.False(Sensiveis.EhSensivel("tokens"));
    }
}
