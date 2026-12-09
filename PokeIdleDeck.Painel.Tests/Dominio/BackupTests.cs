using System.Text.Json.Nodes;
using PokeIdleDeck.Painel.Dominio;
using PokeIdleDeck.Painel.Dominio.Sessao;
using SessaoJogo = PokeIdleDeck.Painel.Dominio.Sessao.Sessao;

namespace PokeIdleDeck.Painel.Tests.Dominio;

public sealed class BackupTests
{
    private static SessaoJogo Nova(string id, long msAtivo = 600_000)
    {
        var s = SessaoJogo.NovaSessao("bellsprout", "Bellsprout", 0);
        s.Id = id;
        s.MsAtivo = msAtivo;
        s.Abates = 10;
        s.Aberta = false;
        return s;
    }

    private static JsonNode No(SessaoJogo s) => JsonNode.Parse(JsonSessao.Serializar(s))!;

    [Fact]
    public void Partes_embalam_as_sessoes_com_formato_versao_data_e_numero_da_parte()
    {
        var partes = Backup.Partes([Nova("a"), Nova("b")], "0.8.0", 123);
        var p = JsonNode.Parse(Assert.Single(partes))!;
        Assert.Equal(("pokeidle-helper-backup", "0.8.0", 123L, 1, 1), ((string)p["formato"]!, (string)p["versao"]!, (long)p["geradoEm"]!, (int)p["parte"]!, (int)p["partes"]!));
        Assert.Equal(["a", "b"], p["sessoes"]!.AsArray().Select(s => (string)s!["id"]!));
    }

    [Fact]
    public void Ler_aceita_o_backup_a_exportacao_manual_e_uma_lista_direta()
    {
        var lista = new JsonArray(No(Nova("a")), No(Nova("b")));
        Assert.Equal(2, Backup.Ler(JsonNode.Parse(Backup.Partes([Nova("a"), Nova("b")], "x", 1)[0])).Sessoes.Count);
        Assert.Equal(2, Backup.Ler(new JsonObject { ["versao"] = "0.5.0", ["exportadoEm"] = 1, ["sessoes"] = lista.DeepClone() }).Sessoes.Count);
        Assert.Equal(2, Backup.Ler(lista).Sessoes.Count);
    }

    [Fact]
    public void Ler_normaliza_antigas_fecha_as_abertas_e_descarta_as_invalidas()
    {
        var antiga = No(Nova("a")).AsObject();
        antiga["schemaVersion"] = 1;
        antiga["aberta"] = true;
        antiga.Remove("fases");
        var negativa = No(Nova("neg")).AsObject();
        negativa["msAtivo"] = -5;
        var r = Backup.Ler(new JsonObject
        {
            ["sessoes"] = new JsonArray(antiga, new JsonObject { ["id"] = "", ["huntSlug"] = "x" }, new JsonObject { ["id"] = "sem-hunt", ["msAtivo"] = 1 }, negativa, "lixo"),
        });
        Assert.Equal(4, r.Invalidas);
        var s = Assert.Single(r.Sessoes);
        Assert.Equal(("a", SessaoJogo.VersaoSessao, false), (s.Id, s.SchemaVersion, s.Aberta));
        Assert.Equal(Fases.Zeradas, s.Fases);
    }

    [Fact]
    public void Arquivo_sem_sessoes_e_invalido()
    {
        Assert.Equal((0, 0, false), (Backup.Ler(JsonValue.Create("lixo")).Sessoes.Count, Backup.Ler(JsonValue.Create("lixo")).Invalidas, Backup.Ler(JsonValue.Create("lixo")).FormatoValido));
        Assert.False(Backup.Ler(new JsonObject { ["outra"] = 1 }).FormatoValido);
        Assert.False(Backup.Ler(null).FormatoValido);
    }

    [Fact]
    public void Mesclar_acrescenta_novas_e_em_conflito_fica_a_mais_completa()
    {
        var atuais = new Dictionary<string, SessaoJogo> { ["a"] = Nova("a", 100), ["b"] = Nova("b", 900) };
        var r = Backup.Mesclar(atuais, [Nova("a", 500), Nova("b", 200), Nova("c")]);
        Assert.Equal(new ResultadoMescla(1, 1, 1), r);
        Assert.Equal(500, atuais["a"].MsAtivo);
        Assert.Equal(900, atuais["b"].MsAtivo);
        Assert.True(atuais.ContainsKey("c"));
    }

    [Fact]
    public void Particionar_divide_no_limite_de_bytes_sem_perder_sessoes()
    {
        var lista = Enumerable.Range(0, 10).Select(i => Nova($"s{i}")).ToList();
        var uma = JsonSessao.Serializar(lista[0]).Length;
        var partes = Backup.Particionar(lista, uma * 3 + 10);
        Assert.True(partes.Count > 1);
        Assert.Equal(10, partes.Sum(p => p.Count));
        Assert.All(partes, p => Assert.NotEmpty(p));
        Assert.Single(Backup.Particionar([], 1000));
        Assert.Equal(10, Backup.Particionar(lista, 1).Count);
        var json = Backup.Partes(lista, "x", 1, uma * 3 + 10).Select(t => JsonNode.Parse(t)!).ToList();
        Assert.Equal(Enumerable.Range(1, json.Count), json.Select(j => (int)j["parte"]!));
        Assert.All(json, j => Assert.Equal(json.Count, (int)j["partes"]!));
    }

    [Fact]
    public void Pasta_da_conta_e_nomes_das_partes()
    {
        Assert.Null(Backup.PastaDaConta(null));
        Assert.Null(Backup.PastaDaConta(""));
        Assert.Equal("Iago_ths_x", Backup.PastaDaConta("Iago.ths x"));
        Assert.Equal(32, Backup.PastaDaConta(new string('a', 40))!.Length);
        Assert.Equal("pokeidle-helper-backup.json", Backup.NomeDaParte(0));
        Assert.Equal("pokeidle-helper-backup-parte-2.json", Backup.NomeDaParte(1));
    }

    [Fact]
    public void Ler_coage_numeros_e_zera_contadores_e_mapas_invalidos_como_o_zod()
    {
        var o = No(Nova("a")).AsObject();
        o["inicio"] = null;
        o["fim"] = "5000";
        o["msAtivo"] = "600000";
        o["abates"] = null;
        o["gold"] = "12";
        o["capturas"] = "x";
        o["huntNome"] = 7;
        o["bolas"] = JsonNode.Parse("""{"1":"dois"}""");
        o["drops"] = "nada";
        var r = Backup.Ler(new JsonArray(o));
        var s = Assert.Single(r.Sessoes);
        Assert.Equal(0, r.Invalidas);
        Assert.Equal(0, s.Inicio);
        Assert.Equal(5000, s.Fim);
        Assert.Equal(600_000, s.MsAtivo);
        Assert.Equal(0, s.Abates);
        Assert.Equal(12, s.Gold);
        Assert.Equal(0, s.Capturas);
        Assert.Equal("", s.HuntNome);
        Assert.Empty(s.Bolas);
        Assert.Empty(s.Drops);
    }

    [Fact]
    public void Ler_ainda_recusa_inicio_negativo_ou_nao_numerico()
    {
        var negativo = No(Nova("a")).AsObject();
        negativo["inicio"] = -1;
        var texto = No(Nova("b")).AsObject();
        texto["fim"] = "abc";
        Assert.Equal(2, Backup.Ler(new JsonArray(negativo, texto)).Invalidas);
    }

    [Fact]
    public void Partes_gravam_acentos_sem_escapar_como_o_json_do_navegador()
    {
        var s = Nova("a");
        s.HuntNome = "Caverna Ñandú";
        var texto = Assert.Single(Backup.Partes([s], "1.0.0-é", 1));
        Assert.Contains("\"huntNome\":\"Caverna Ñandú\"", texto);
        Assert.Contains("\"versao\":\"1.0.0-é\"", texto);
        Assert.Equal("Caverna Ñandú", Backup.Ler(JsonNode.Parse(texto)).Sessoes[0].HuntNome);
    }
}
