using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Data.Sqlite;
using PokeIdleDeck.Painel.Analise;
using PokeIdleDeck.Painel.Dominio;
using PokeIdleDeck.Painel.Mercado;
using PokeIdleDeck.Painel.Persistencia;
using PokeIdleDeck.Painel.Protocolo;
using PokeIdleDeck.Painel.Registro;

namespace PokeIdleDeck.Painel.Tests.Mercado;

public sealed class ServicoMercadoTests : IDisposable
{
    private const long Dia = 86_400_000;

    private readonly string _pasta = Path.Combine(Path.GetTempPath(), "painel-servico-mercado-" + Guid.NewGuid().ToString("N"));
    private readonly List<BancoConta> _abertos = [];

    public void Dispose()
    {
        foreach (var b in _abertos)
            b.Dispose();
        SqliteConnection.ClearAllPools();
        if (Directory.Exists(_pasta))
            Directory.Delete(_pasta, true);
    }

    private sealed class RepositorioContado(BancoConta banco, ILogPainel log) : RepositorioMercado(banco, log)
    {
        public int Leituras { get; set; }

        public override IReadOnlyList<RegistroAnuncio> AnunciosAtivos(FiltroAtivos? filtro = null)
        {
            Leituras++;
            return base.AnunciosAtivos(filtro);
        }
    }

    private sealed class Montagem
    {
        public required BancoConta Banco { get; init; }

        public required LogMemoria Memoria { get; init; }

        public required List<Comando> Enviados { get; init; }

        public required RepositorioContado Repo { get; init; }

        public required ServicoMercado Servico { get; init; }

        public required VarreduraMercado Varredura { get; init; }

        public long Agora { get; set; } = 100 * Dia;

        public PreferenciasMercado Prefs { get; set; } = PreferenciasMercado.Padrao;

        public void Avancar(long ms)
        {
            Agora += ms;
            Servico.Tique();
        }

        public void Assentar() => Avancar(ServicoMercado.IntervaloRecalculoMs);
    }

    private Montagem Montar(string? nick = "jogadorX")
    {
        var banco = BancoConta.Abrir(_pasta, "conta" + _abertos.Count);
        _abertos.Add(banco);
        var memoria = new LogMemoria();
        var log = memoria.ComModulo("mercado");
        var enviados = new List<Comando>();
        Montagem? m = null;
        var varredura = new VarreduraMercado(new DepsVarredura(
            c =>
            {
                enviados.Add(c);
                return true;
            },
            () => m!.Agora,
            () => m!.Prefs,
            () => false,
            log));
        var repo = new RepositorioContado(banco, log);
        var servico = new ServicoMercado(new DepsServicoMercado(repo, varredura, () => nick, () => m!.Agora, () => m!.Prefs, log));
        m = new Montagem { Banco = banco, Memoria = memoria, Enviados = enviados, Repo = repo, Servico = servico, Varredura = varredura };
        servico.Carregar();
        return m;
    }

    private static JsonObject Ficha(Action<JsonObject>? mudar = null)
    {
        var f = new JsonObject
        {
            ["speciesId"] = 212,
            ["nome"] = "Scizor",
            ["level"] = 300,
            ["nota"] = 3.7,
            ["ivTotal"] = 120,
            ["quality"] = 1,
            ["shiny"] = false,
            ["potencia"] = 2,
            ["refinoTotal"] = 0,
            ["caughtBy"] = "jogadorX",
        };
        mudar?.Invoke(f);
        return f;
    }

    private static JsonObject LinhaAnuncio(long id, double preco) => new()
    {
        ["id"] = id,
        ["tipo"] = "pokemon",
        ["moeda"] = "gold",
        ["preco"] = preco,
        ["qtd"] = 1,
        ["compravelEm"] = 0,
        ["vendedor"] = "jogadorV",
        ["ficha"] = Ficha(),
    };

    private static JsonObject Vitrine(int pagina, params JsonObject[] linhas) => new()
    {
        ["t"] = "market",
        ["aba"] = "vitrine",
        ["total"] = linhas.Length,
        ["pagina"] = pagina,
        ["porPagina"] = 24,
        ["linhas"] = new JsonArray(linhas.Select(l => (JsonNode?)l).ToArray()),
    };

    private static JsonObject LinhaVenda(long id, double bruto, long em, JsonObject? ficha = null) => new()
    {
        ["id"] = id,
        ["tipo"] = "pokemon",
        ["moeda"] = "gold",
        ["bruto"] = bruto,
        ["em"] = em,
        ["vendedor"] = "jogadorY",
        ["comprador"] = "jogadorZ",
        ["ficha"] = ficha ?? Ficha(),
    };

    private static JsonObject Historico(long seq, IEnumerable<JsonObject> linhas) => new()
    {
        ["t"] = "market",
        ["aba"] = "historicoGlobal",
        ["pagina"] = 0,
        ["porPagina"] = 30,
        ["temMais"] = false,
        ["seq"] = seq,
        ["linhas"] = new JsonArray(linhas.Select(l => (JsonNode?)l).ToArray()),
    };

    private static long UltimoSeq(List<Comando> enviados)
    {
        if (enviados.Count == 0 || enviados[^1].T != "market.historicoGlobal")
            return -1;
        return long.Parse(enviados[^1].Corpo()["seq"]!.ToJsonString(), System.Globalization.CultureInfo.InvariantCulture);
    }

    [Fact]
    public void Respostas_que_o_jogo_pede_sozinho_tambem_sao_gravadas()
    {
        var m = Montar();
        m.Servico.Receber(Vitrine(3, LinhaAnuncio(1, 10e6), LinhaAnuncio(2, 11e6)));
        m.Servico.Receber(Historico(77, [LinhaVenda(9, 50e6, m.Agora - Dia)]));
        m.Assentar();
        Assert.Equal(["1", "2"], m.Repo.AnunciosAtivos().Select(a => a.Id).Order());
        Assert.Equal(["9"], m.Repo.VendasDesde(0).Select(v => v.Chave));
        Assert.Equal(new TotaisMercado(2, 1), m.Servico.Modelo.Totais);
    }

    [Fact]
    public void Varredura_completa_grava_fecha_a_varredura_e_recalcula_as_oportunidades()
    {
        var m = Montar();
        var avisos = 0;
        m.Servico.Mudou += () => avisos++;
        Assert.True(m.Servico.Varrer());
        Assert.Single(m.Enviados);
        m.Servico.Receber(Vitrine(0, LinhaAnuncio(1, 40e6), LinhaAnuncio(2, 120e6)));
        m.Avancar(VarreduraMercado.IntervaloMinMs);
        var ultimo = m.Enviados[^1].Corpo();
        Assert.Equal("market.historicoGlobal", ultimo["t"]!.GetValue<string>());
        Assert.Equal("Scizor", ultimo["busca"]!.GetValue<string>());
        var vendas = new[] { 1, 2, 3, 4, 5 }.Select(i => LinhaVenda(100 + i, 100e6, m.Agora - i * 1000));
        m.Servico.Receber(Historico(UltimoSeq(m.Enviados), vendas));
        m.Avancar(0);
        var modelo = m.Servico.Modelo;
        Assert.Equal(FaseVarredura.Parada, modelo.Progresso.Fase);
        Assert.Equal("concluída", modelo.Progresso.MotivoFim);
        Assert.Equal(m.Agora, modelo.UltimaVarreduraEm);
        Assert.Equal(["1"], modelo.Oportunidades.Select(o => o.Anuncio.Id));
        Assert.Equal(44_900_000, modelo.Oportunidades[0].Margem);
        Assert.Equal(100e6, modelo.Oportunidades[0].Preco.Valor);
        Assert.Equal(FontePreco.VendasEstrito, modelo.Oportunidades[0].Preco.Fonte);
        Assert.Equal(5, modelo.Oportunidades[0].Preco.Amostras);
        Assert.Null(modelo.Aviso);
        Assert.True(avisos > 0);
    }

    [Fact]
    public void Anuncio_que_falta_em_duas_varreduras_seguidas_aparece_nos_sumidos()
    {
        var m = Montar();
        m.Servico.Receber(Vitrine(5, LinhaAnuncio(7, 5e6)));
        for (var i = 0; i < 2; i++)
        {
            m.Servico.Varrer();
            m.Servico.Receber(Vitrine(0, LinhaAnuncio(8, 9e6)));
            m.Avancar(VarreduraMercado.IntervaloMinMs);
            m.Servico.Parar();
            m.Avancar(0);
        }
        Assert.Equal(["7"], m.Servico.Modelo.Sumidos.Select(a => a.Id));
    }

    [Fact]
    public void Avisa_quando_a_tabela_de_precos_nao_traz_refino_ou_iv()
    {
        var m = Montar();
        var vendas = new[] { 1, 2, 3, 4, 5 }.Select(i => LinhaVenda(i, 100e6, m.Agora - Dia, Ficha(f =>
        {
            f.Remove("refinoTotal");
            f.Remove("ivTotal");
        })));
        m.Servico.Receber(Historico(1, vendas));
        m.Servico.Receber(Vitrine(0, LinhaAnuncio(50, 40e6)));
        m.Assentar();
        Assert.Equal([CriterioComparavel.Refino, CriterioComparavel.Iv], m.Servico.Modelo.Oportunidades[0].Preco.SemCriterios);
        Assert.Matches("refino.*IV", m.Servico.Modelo.Aviso);
    }

    [Fact]
    public void Log_de_varredura_nao_contem_nick()
    {
        var m = Montar();
        m.Servico.Varrer();
        m.Servico.Receber(Vitrine(0, LinhaAnuncio(1, 40e6)));
        m.Avancar(VarreduraMercado.IntervaloMinMs);
        m.Servico.Receber(Historico(UltimoSeq(m.Enviados), [LinhaVenda(3, 1e6, m.Agora - Dia)]));
        m.Avancar(0);
        Assert.True(m.Memoria.Linhas.Count > 2);
        var texto = JsonSerializer.Serialize(m.Memoria.Linhas.Select(l => new { l.Nivel, l.Modulo, l.Msg, l.Ctx }));
        Assert.DoesNotContain("jogador", texto);
    }

    [Fact]
    public void Falha_do_banco_vira_aviso_e_log_de_erro_sem_derrubar_a_varredura()
    {
        var m = Montar();
        m.Servico.Varrer();
        m.Banco.Dispose();
        m.Servico.Receber(Vitrine(0, LinhaAnuncio(1, 40e6)));
        Assert.Matches("(?i)banco", m.Servico.Modelo.Aviso);
        Assert.NotEmpty(m.Memoria.Mensagens(NivelLog.Error));
        Assert.Equal(FaseVarredura.Vendas, m.Varredura.Progresso.Fase);
        Assert.Equal(1, m.Varredura.Progresso.PaginasLidas);
    }

    [Fact]
    public void A_venda_e_lida_com_o_id_do_pokemon()
    {
        var m = Montar();
        m.Servico.Receber(Historico(5, [LinhaVenda(1, 1e6, m.Agora, Ficha(f => f["id"] = 4242))]));
        Assert.Equal("4242", m.Repo.VendasDesde(0)[0].PokemonId);
    }

    [Fact]
    public void Progresso_da_varredura_conta_so_vendas_novas()
    {
        var m = Montar();
        m.Servico.Receber(Historico(5, [LinhaVenda(1, 1e6, m.Agora - Dia)]));
        m.Servico.Varrer();
        m.Servico.Receber(Vitrine(0, LinhaAnuncio(1, 40e6), LinhaAnuncio(2, 41e6)));
        m.Avancar(VarreduraMercado.IntervaloMinMs);
        m.Servico.Receber(Historico(UltimoSeq(m.Enviados), [LinhaVenda(1, 1e6, m.Agora - Dia), LinhaVenda(2, 1e6, m.Agora - Dia)]));
        Assert.Equal(1, m.Servico.Modelo.Progresso.Vendas);
    }

    [Fact]
    public void Sem_o_nick_do_jogador_nao_varre_nem_grava_anuncios()
    {
        var m = Montar(null);
        Assert.False(m.Servico.Varrer());
        Assert.Empty(m.Enviados);
        Assert.Equal(ServicoMercado.AvisoSemNick, m.Servico.Modelo.Aviso);
        m.Servico.Receber(Vitrine(3, LinhaAnuncio(1, 10e6)));
        Assert.Empty(m.Repo.AnunciosAtivos());
    }

    [Fact]
    public void Anuncio_visto_pelo_rmt_durante_a_varredura_nao_ganha_falta()
    {
        var m = Montar();
        m.Servico.Receber(Vitrine(5, LinhaAnuncio(7, 5e6)));
        m.Servico.Varrer();
        m.Servico.Receber(Vitrine(0, LinhaAnuncio(8, 9e6)));
        m.Servico.Receber(Vitrine(5, LinhaAnuncio(7, 5e6)));
        m.Avancar(VarreduraMercado.IntervaloMinMs);
        m.Servico.Parar();
        m.Avancar(0);
        var sete = m.Repo.AnunciosAtivos().FirstOrDefault(a => a.Id == "7");
        Assert.Equal(0, sete?.Faltas);
    }

    [Fact]
    public void Respostas_avulsas_seguidas_recalculam_uma_vez_so_no_tique()
    {
        var m = Montar();
        m.Repo.Leituras = 0;
        for (var i = 0; i < 5; i++)
            m.Servico.Receber(Vitrine(i, LinhaAnuncio(i, 10e6)));
        Assert.Equal(0, m.Repo.Leituras);
        m.Avancar(ServicoMercado.IntervaloRecalculoMs);
        m.Avancar(1);
        Assert.Equal(1, m.Repo.Leituras);
        Assert.Equal(5, m.Servico.Modelo.Totais.AnunciosAtivos);
    }

    [Fact]
    public void Anuncio_visto_antes_do_inicio_da_ultima_varredura_e_nao_revisto_nao_e_oportunidade()
    {
        var m = Montar();
        m.Servico.Receber(Historico(1, new[] { 1, 2, 3, 4, 5 }.Select(i => LinhaVenda(200 + i, 100e6, m.Agora - i * 1000))));
        m.Servico.Receber(Vitrine(9, LinhaAnuncio(5, 40e6)));
        m.Assentar();
        Assert.Equal(["5"], m.Servico.Modelo.Oportunidades.Select(o => o.Anuncio.Id));
        m.Agora += 2 * Dia;
        m.Servico.Varrer();
        m.Servico.Receber(Vitrine(0, LinhaAnuncio(6, 40e6)));
        m.Avancar(VarreduraMercado.IntervaloMinMs);
        m.Servico.Parar();
        m.Avancar(0);
        var novas = new[] { 1, 2, 3, 4, 5 }.Select(i => LinhaVenda(300 + i, 100e6, m.Agora - i * 1000));
        m.Servico.Receber(Historico(UltimoSeq(m.Enviados) + 100, novas));
        m.Assentar();
        Assert.Equal(["6"], m.Servico.Modelo.Oportunidades.Select(o => o.Anuncio.Id));
    }

    [Fact]
    public void O_inicio_da_ultima_varredura_fica_gravado_no_banco()
    {
        var m = Montar();
        m.Servico.Varrer();
        m.Servico.Receber(Vitrine(0, LinhaAnuncio(1, 40e6)));
        m.Avancar(VarreduraMercado.IntervaloMinMs);
        Assert.Equal(m.Agora - VarreduraMercado.IntervaloMinMs, m.Repo.InicioUltimaVarredura());
    }

    [Fact]
    public void Mudar_as_preferencias_recalcula_as_oportunidades()
    {
        var m = Montar();
        m.Servico.Receber(Historico(1, new[] { 1, 2, 3, 4, 5 }.Select(i => LinhaVenda(i, 100e6, m.Agora - Dia))));
        m.Servico.Receber(Vitrine(0, LinhaAnuncio(1, 60e6)));
        m.Assentar();
        Assert.Single(m.Servico.Modelo.Oportunidades);
        m.Prefs = m.Prefs with { MargemMinimaPct = 50 };
        m.Servico.AoMudarPreferencias();
        Assert.Empty(m.Servico.Modelo.Oportunidades);
    }

    [Fact]
    public void Recusa_de_comando_do_mercado_chega_a_varredura_como_pausa()
    {
        var m = Montar();
        m.Servico.Varrer();
        m.Servico.AoResultadoComando("market.listar", false, MotivoRecusa.SemConexao);
        Assert.True(m.Varredura.Progresso.Pausada);
    }
}
