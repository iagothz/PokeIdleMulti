using System.Text.Json.Nodes;
using PokeIdleDeck.Painel.Dominio;
using PokeIdleDeck.Painel.Dominio.Sessao;
using static PokeIdleDeck.Painel.Tests.Fixture;
using Modelo = PokeIdleDeck.Painel.Dominio.Sessao.Sessao;

namespace PokeIdleDeck.Painel.Tests.Dominio.Sessao;

public class JsonSessaoTests
{
    private static JsonObject ExecutarRoteiro()
    {
        var roteiro = Json("sessao-roteiro.json");
        var batalhas = Json("batalha-bellsprout.json").AsArray();
        var t0 = (long)roteiro["t0"]!;
        var salvas = new List<Modelo>();
        var aoVivo = new JsonArray();
        var r = new RastreadorSessao(new OpcoesRastreador(60_000, 0, () => t0 + 999_999, salvas.Add, _ => null), new LogMemoria());
        foreach (var p in roteiro["passos"]!.AsArray())
        {
            switch ((string)p!["op"]!)
            {
                case "hunt": r.DefinirHunt((string)p["slug"]!, (string?)p["nome"], t0 + (long)p["em"]!); break;
                case "sazonal": r.RegistrarSazonal(new SazonalDaSessao((string?)p["tipo"], (bool)p["escudo"]!)); break;
                case "bicicleta": r.RegistrarBicicleta(Enum.Parse<Raridade>((string)p["valor"]!, true)); break;
                case "bonus": r.RegistrarBonus(new BonusDaSessao((double)p["xpTreinador"]!, (double)p["xpPokemon"]!, (double)p["lootPct"]!, p["ativos"]!.AsArray().Select(a => (string)a!).ToList())); break;
                case "pokemon": r.RegistrarPokemon(new PokemonDaSessao((string)p["id"]!, (double?)p["speciesId"], (double?)p["level"])); break;
                case "ficha": r.RegistrarFicha(JsonSessao.LerFicha(p["ficha"]!.ToJsonString())!); break;
                case "fixture":
                    foreach (var i in p["indices"]!.AsArray())
                    {
                        var b = batalhas[(int)i!]!;
                        r.ProcessarEventos(b["ev"]!.AsArray().ToList(), t0 + (long)b["em"]!);
                    }
                    break;
                case "eventos": r.ProcessarEventos(p["ev"]!.AsArray().ToList(), t0 + (long)p["em"]!); break;
                case "aoVivo": aoVivo.Add(JsonNode.Parse(JsonSessao.Serializar(r.SessaoAoVivo(t0 + (long)p["em"]!)!))); break;
                case "checkpoint": r.Checkpoint(); break;
                case "encerrar": r.Encerrar((string)p["motivo"]!, t0 + (long)p["em"]!); break;
                default: throw new InvalidOperationException((string?)p["op"]);
            }
        }

        return new JsonObject
        {
            ["salvas"] = new JsonArray(salvas.Select(s => JsonNode.Parse(JsonSessao.Serializar(s))).ToArray()),
            ["aoVivo"] = aoVivo,
            ["eventosInvalidos"] = r.EventosInvalidos,
        };
    }

    [Fact]
    public void Mesma_entrada_da_fixture_gera_o_mesmo_json_da_extensao()
    {
        var esperado = Json("sessao-extensao.json");
        var real = ExecutarRoteiro();
        var esperadas = esperado["salvas"]!.AsArray();
        var reais = real["salvas"]!.AsArray();
        Assert.Equal(esperadas.Count, reais.Count);
        for (var i = 0; i < esperadas.Count; i++)
            Assert.True(JsonNode.DeepEquals(esperadas[i], reais[i]), $"sessão {i}\nesperado: {esperadas[i]!.ToJsonString()}\nreal:     {reais[i]!.ToJsonString()}");
        Assert.True(JsonNode.DeepEquals(esperado["aoVivo"], real["aoVivo"]), $"aoVivo\nesperado: {esperado["aoVivo"]!.ToJsonString()}\nreal:     {real["aoVivo"]!.ToJsonString()}");
        Assert.Equal((int)esperado["eventosInvalidos"]!, (int)real["eventosInvalidos"]!);
    }

    [Fact]
    public void Json_da_extensao_volta_igual_depois_de_ler_e_gravar()
    {
        foreach (var s in Json("sessao-extensao.json")["salvas"]!.AsArray())
        {
            var lida = JsonSessao.Desserializar(s!.ToJsonString())!;
            Assert.True(JsonNode.DeepEquals(s, JsonNode.Parse(JsonSessao.Serializar(lida))), JsonSessao.Serializar(lida));
        }
    }

    [Fact]
    public void Json_invalido_volta_nulo()
    {
        Assert.Null(JsonSessao.Desserializar("{"));
        Assert.Null(JsonSessao.Desserializar("[]"));
        Assert.Null(JsonSessao.Desserializar("""{"id":"x"}"""));
    }
}
