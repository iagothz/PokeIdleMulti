using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace PokeIdleDeck.Painel.Registro;

public static partial class Sensiveis
{
    private const int ProfundidadeMaxima = 12;

    [GeneratedRegex("^(token|tokens?Sessao|email|e-?mail|senha|password|cpf|carteira|wallet|endereco|enderecoSolana|ip|dispositivo|idDispositivo|cookie|segredo|secret)$", RegexOptions.IgnoreCase)]
    private static partial Regex Chaves();

    public static bool EhSensivel(string chave) => Chaves().IsMatch(chave);

    public static JsonNode? Remover(JsonNode? no) => Remover(no, 0);

    private static JsonNode? Remover(JsonNode? no, int profundidade)
    {
        if (no is null)
            return null;
        if (profundidade > ProfundidadeMaxima)
            return no.DeepClone();
        switch (no)
        {
            case JsonArray lista:
                var novaLista = new JsonArray();
                foreach (var item in lista)
                    novaLista.Add(Remover(item, profundidade + 1));
                return novaLista;
            case JsonObject objeto:
                var novo = new JsonObject();
                foreach (var (chave, valor) in objeto)
                    if (!EhSensivel(chave))
                        novo[chave] = Remover(valor, profundidade + 1);
                return novo;
            default:
                return no.DeepClone();
        }
    }
}
