using System.Text.Json.Nodes;
using PokeIdleDeck.Painel.Dominio;
using PokeIdleDeck.Painel.Mercado;
using PokeIdleDeck.Painel.Protocolo;

namespace PokeIdleDeck.Painel.Tests.Mercado;

public class VarreduraMercadoTests
{
    private int _seq;

    private sealed class Montagem
    {
        public required VarreduraMercado V { get; init; }

        public List<Comando> Enviados { get; } = [];

        public long Agora { get; set; } = 1_000_000;

        public bool Pausada { get; set; }

        public bool Aceitar { get; set; } = true;

        public ResultadoVarredura? Avancar(long ms)
        {
            Agora += ms;
            return V.Tique();
        }

        public JsonObject? Ultimo => Enviados.Count == 0 ? null : Enviados[^1].Corpo();
    }

    private static Montagem Montar(PreferenciasMercado? prefs = null)
    {
        var p = prefs ?? PreferenciasMercado.Padrao;
        Montagem? m = null;
        var v = new VarreduraMercado(new DepsVarredura(
            c =>
            {
                if (!m!.Aceitar)
                    return false;
                Assert.NotNull(Comandos.Ler(c.Corpo()));
                m.Enviados.Add(c);
                return true;
            },
            () => m!.Agora,
            () => p,
            () => m!.Pausada,
            new LogMemoria()));
        m = new Montagem { V = v };
        return m;
    }

    private static JsonObject Pedido(string nome) => Fixture.Json("mercado-pedidos.json")[nome]!.AsObject();

    private static void Contem(JsonObject? atual, JsonObject esperado)
    {
        Assert.NotNull(atual);
        foreach (var (chave, valor) in esperado)
            Assert.True(JsonNode.DeepEquals(valor, atual[chave]), $"{chave}: esperado {valor?.ToJsonString()}, veio {atual[chave]?.ToJsonString()}");
    }

    private static long SeqDe(JsonObject? c) => c?["t"]?.GetValue<string>() == "market.historicoGlobal" ? long.Parse(c["seq"]!.ToJsonString(), System.Globalization.CultureInfo.InvariantCulture) : -1;

    private AnuncioMercado Anuncio(double preco, int especieId = 212, string nome = "Scizor") => new()
    {
        EspecieId = especieId,
        Nome = nome,
        Nivel = 100,
        Nota = 4,
        IvTotal = 100,
        Qualidade = 1,
        Refino = 0,
        Id = $"a{++_seq}",
        Preco = preco,
        Moeda = Moeda.Ouro,
        Qtd = 1,
        VistoEm = 0,
    };

    private static RespostaVitrine Vitrine(int pagina, IReadOnlyList<AnuncioMercado> anuncios, int? totalPaginas = 10, int? linhas = null, int invalidos = 0, string? ordem = "baratos") =>
        new(pagina, totalPaginas, anuncios, invalidos, linhas ?? anuncios.Count, ordem);

    private static RespostaHistoricoGlobal Precos(long? seq, IReadOnlyList<VendaMercado>? vendas = null) =>
        new(0, true, seq, vendas ?? [], 0);

    private VendaMercado Venda(string nome) => new()
    {
        EspecieId = nome == "Mew" ? 151 : nome == "Mewtwo" ? 150 : 212,
        Nome = nome,
        Nivel = 100,
        Nota = 4,
        IvTotal = 100,
        Qualidade = 1,
        Refino = 0,
        Chave = $"v{++_seq}",
        PokemonId = null,
        Preco = 1e6,
        Moeda = Moeda.Ouro,
        Em = 1,
    };

    [Fact]
    public void Iniciar_pede_a_pagina_0_dos_anuncios_na_forma_do_jogo_e_um_segundo_iniciar_e_ignorado()
    {
        var m = Montar(PreferenciasMercado.Padrao with { PrecoMin = 1_000_000, PrecoMax = 50_000_000 });
        Assert.True(m.V.Iniciar());
        Assert.False(m.V.Iniciar());
        var esperado = Pedido("listar");
        esperado["pagina"] = 0;
        esperado["precoMin"] = "1000000";
        esperado["precoMax"] = "50000000";
        var unico = Assert.Single(m.Enviados);
        Assert.True(JsonNode.DeepEquals(esperado, unico.Corpo()), unico.ParaJson());
        Assert.Equal(FaseVarredura.Anuncios, m.V.Progresso.Fase);
        Assert.Equal(0, m.V.Progresso.Pagina);
        Assert.Null(m.V.Progresso.MotivoFim);
    }

    [Fact]
    public void So_pede_a_proxima_pagina_depois_da_resposta_e_nunca_antes_de_1_5_s()
    {
        var m = Montar();
        m.V.Iniciar();
        m.Avancar(5_000);
        Assert.Single(m.Enviados);
        Assert.Equal(OrigemResposta.DaVarredura, m.V.AoResposta(Vitrine(0, [Anuncio(1e6)])));
        m.Avancar(0);
        Assert.Equal(2, m.Enviados.Count);
        Contem(m.Ultimo, new JsonObject { ["t"] = "market.listar", ["pagina"] = 1 });
        m.V.AoResposta(Vitrine(1, [Anuncio(2e6)]));
        m.Avancar(VarreduraMercado.IntervaloMinMs - 1);
        Assert.Equal(2, m.Enviados.Count);
        m.Avancar(1);
        Contem(m.Ultimo, new JsonObject { ["pagina"] = 2 });
    }

    [Fact]
    public void Preco_maximo_no_teto_de_15_digitos_ainda_vira_um_pedido_valido()
    {
        var m = Montar(PreferenciasMercado.Padrao with { PrecoMax = 999_999_999_999_999 });
        m.V.Iniciar();
        Contem(m.Enviados[0].Corpo(), new JsonObject { ["precoMax"] = "999999999999999" });
    }

    [Fact]
    public void Anuncios_param_na_ultima_pagina_em_paginas_max_ou_ao_passar_de_preco_max_e_tique_devolve_o_resultado_uma_vez()
    {
        var a = Montar();
        a.V.Iniciar();
        var lidos = new[] { Anuncio(1e6), Anuncio(3e6) };
        a.V.AoResposta(Vitrine(0, lidos, 1));
        var r = a.Avancar(0);
        Assert.NotNull(r);
        Assert.Equal(lidos.Select(x => x.Id).ToHashSet(), r.Vistos);
        Assert.Equal(3e6, r.TetoLido);
        Assert.True(r.Completa);
        Assert.Null(a.Avancar(VarreduraMercado.IntervaloMinMs));
        Assert.Equal(FaseVarredura.Vendas, a.V.Progresso.Fase);

        var b = Montar(PreferenciasMercado.Padrao with { PaginasMax = 2 });
        b.V.Iniciar();
        b.V.AoResposta(Vitrine(0, [Anuncio(1e6)]));
        b.Avancar(VarreduraMercado.IntervaloMinMs);
        b.V.AoResposta(Vitrine(1, [Anuncio(2e6)]));
        var rb = b.Avancar(VarreduraMercado.IntervaloMinMs);
        Assert.Equal(2e6, rb?.TetoLido);
        Assert.False(rb?.Completa);

        var c = Montar(PreferenciasMercado.Padrao with { PrecoMax = 5_000_000 });
        c.V.Iniciar();
        c.V.AoResposta(Vitrine(0, [Anuncio(4e6), Anuncio(6e6)]));
        var rc = c.Avancar(0);
        Assert.Equal(6e6, rc?.TetoLido);
        Assert.False(rc?.Completa);
        Assert.Equal(FaseVarredura.Vendas, c.V.Progresso.Fase);
    }

    [Fact]
    public void Vendas_um_pedido_por_especie_com_busca_priorizando_as_especies_com_mais_anuncios_e_termina_na_ultima()
    {
        var m = Montar(PreferenciasMercado.Padrao with { PaginasMax = 2 });
        m.V.Iniciar();
        m.V.AoResposta(Vitrine(0, [Anuncio(1e6, 1, "Bulbasaur"), Anuncio(2e6, 212), Anuncio(3e6, 212)], 2));
        m.Avancar(VarreduraMercado.IntervaloMinMs);
        m.V.AoResposta(Vitrine(1, [Anuncio(4e6, 7, "Squirtle"), Anuncio(5e6, 7, "Squirtle")], 2));
        m.Avancar(VarreduraMercado.IntervaloMinMs);
        var pedido = m.Ultimo;
        var esperado = Pedido("historico");
        esperado.Remove("seq");
        esperado["pagina"] = 0;
        esperado["busca"] = "Scizor";
        Contem(pedido, esperado);
        Assert.True(pedido!["seq"]!.GetValueKind() == System.Text.Json.JsonValueKind.Number);
        Assert.Equal(OrigemResposta.DaVarredura, m.V.AoResposta(Precos(SeqDe(pedido))));
        m.Avancar(VarreduraMercado.IntervaloMinMs);
        Contem(m.Ultimo, new JsonObject { ["t"] = "market.historicoGlobal", ["busca"] = "Squirtle" });
        m.V.AoResposta(Precos(SeqDe(m.Ultimo)));
        m.Avancar(VarreduraMercado.IntervaloMinMs);
        Assert.Equal(4, m.Enviados.Count);
        Assert.Equal(FaseVarredura.Parada, m.V.Progresso.Fase);
        Assert.Equal("concluída", m.V.Progresso.MotivoFim);
    }

    [Fact]
    public void Seq_da_varredura_fica_longe_do_seq_do_jogo_e_a_tabela_que_o_jogo_pede_sozinha_e_avulsa()
    {
        var m = Montar(PreferenciasMercado.Padrao with { PaginasMax = 1 });
        m.V.Iniciar();
        m.V.AoResposta(Vitrine(0, [Anuncio(1e6)], 1));
        m.Avancar(VarreduraMercado.IntervaloMinMs);
        var s = SeqDe(m.Ultimo);
        Assert.True(s >= VarreduraMercado.SeqInicial);
        Assert.Equal(OrigemResposta.Avulsa, m.V.AoResposta(Precos(1)));
        m.Avancar(VarreduraMercado.EsperaAvulsaMs);
        Assert.Equal(s + 1, SeqDe(m.Ultimo));
        Assert.Equal(OrigemResposta.DaVarredura, m.V.AoResposta(Precos(s + 1)));
    }

    [Fact]
    public void Progresso_conta_so_as_vendas_novas_que_o_servico_informa()
    {
        var m = Montar(PreferenciasMercado.Padrao with { PaginasMax = 1 });
        m.V.Iniciar();
        m.V.AoResposta(Vitrine(0, [Anuncio(1e6), Anuncio(2e6, 7, "Squirtle")], 1));
        m.Avancar(VarreduraMercado.IntervaloMinMs);
        m.V.AoResposta(Precos(SeqDe(m.Ultimo), [Venda("Scizor"), Venda("Scizor")]));
        Assert.Equal(0, m.V.Progresso.Vendas);
        m.V.RegistrarVendasNovas(1);
        Assert.Equal(1, m.V.Progresso.Vendas);
    }

    [Fact]
    public void Busca_que_traz_outras_especies_pede_mais_paginas_da_mesma_especie_ate_o_limite()
    {
        var m = Montar(PreferenciasMercado.Padrao with { PaginasMax = 2 });
        m.V.Iniciar();
        m.V.AoResposta(Vitrine(0, [Anuncio(1e6, 151, "Mew"), Anuncio(1e6, 151, "Mew")], 1));
        m.Avancar(VarreduraMercado.IntervaloMinMs);
        var misturadas = new List<VendaMercado> { Venda("Mew") };
        misturadas.AddRange(Enumerable.Range(0, 29).Select(_ => Venda("Mewtwo")));
        for (var pagina = 0; pagina < VarreduraMercado.PaginasVendasPorEspecie; pagina++)
        {
            Contem(m.Ultimo, new JsonObject { ["busca"] = "Mew", ["pagina"] = pagina });
            m.V.AoResposta(Precos(SeqDe(m.Ultimo), misturadas));
            m.Avancar(VarreduraMercado.IntervaloMinMs);
        }
        Assert.Equal(FaseVarredura.Parada, m.V.Progresso.Fase);
        Assert.Equal("concluída", m.V.Progresso.MotivoFim);
    }

    [Fact]
    public void Pagina_so_da_especie_buscada_nao_pede_a_proxima()
    {
        var m = Montar(PreferenciasMercado.Padrao with { PaginasMax = 2 });
        m.V.Iniciar();
        m.V.AoResposta(Vitrine(0, [Anuncio(1e6, 151, "Mew")], 1));
        m.Avancar(VarreduraMercado.IntervaloMinMs);
        m.V.AoResposta(Precos(SeqDe(m.Ultimo), Enumerable.Range(0, 30).Select(_ => Venda("Mew")).ToList()));
        m.Avancar(VarreduraMercado.IntervaloMinMs);
        Assert.Equal(FaseVarredura.Parada, m.V.Progresso.Fase);
        Assert.Equal("concluída", m.V.Progresso.MotivoFim);
    }

    [Fact]
    public void Resposta_de_outra_pagina_e_avulsa_espera_3_s_e_repete_a_pagina_atual()
    {
        var m = Montar();
        m.V.Iniciar();
        Assert.Equal(OrigemResposta.Avulsa, m.V.AoResposta(Vitrine(4, [Anuncio(1e6)])));
        Assert.Equal(OrigemResposta.Avulsa, m.V.AoResposta(Precos(999)));
        m.Avancar(VarreduraMercado.EsperaAvulsaMs - 1);
        Assert.Single(m.Enviados);
        m.Avancar(1);
        Assert.Equal(2, m.Enviados.Count);
        Contem(m.Ultimo, new JsonObject { ["t"] = "market.listar", ["pagina"] = 0 });
    }

    [Fact]
    public void Tempo_limite_de_8_s_repete_e_o_segundo_seguido_encerra_com_motivo_fim()
    {
        var m = Montar();
        m.V.Iniciar();
        m.Avancar(VarreduraMercado.TempoLimiteMs);
        Assert.Equal(2, m.Enviados.Count);
        Contem(m.Ultimo, new JsonObject { ["pagina"] = 0 });
        m.Avancar(VarreduraMercado.TempoLimiteMs);
        Assert.Equal(2, m.Enviados.Count);
        Assert.Equal(FaseVarredura.Parada, m.V.Progresso.Fase);
        Assert.Equal("tempo limite", m.V.Progresso.MotivoFim);
        Assert.True(m.V.Iniciar());
    }

    [Fact]
    public void Pausada_nao_envia_nem_conta_tempo_limite_e_retoma_da_mesma_pagina()
    {
        var m = Montar();
        m.V.Iniciar();
        m.V.AoResposta(Vitrine(0, [Anuncio(1e6)]));
        m.Pausada = true;
        m.Avancar(VarreduraMercado.IntervaloMinMs);
        m.Avancar(VarreduraMercado.TempoLimiteMs * 3);
        Assert.Single(m.Enviados);
        Assert.Equal(FaseVarredura.Anuncios, m.V.Progresso.Fase);
        Assert.True(m.V.Progresso.Pausada);
        m.Pausada = false;
        m.Avancar(0);
        Assert.Equal(2, m.Enviados.Count);
        Contem(m.Ultimo, new JsonObject { ["pagina"] = 1 });
        Assert.False(m.V.Progresso.Pausada);
    }

    [Fact]
    public void Enviar_recusado_conta_como_tempo_limite()
    {
        var m = Montar();
        m.Aceitar = false;
        Assert.True(m.V.Iniciar());
        m.Avancar(VarreduraMercado.IntervaloMinMs);
        Assert.Equal(FaseVarredura.Parada, m.V.Progresso.Fase);
        Assert.Equal("tempo limite", m.V.Progresso.MotivoFim);
    }

    [Fact]
    public void Parar_encerra_sem_devolver_resultado()
    {
        var m = Montar();
        m.V.Iniciar();
        m.V.AoResposta(Vitrine(0, [Anuncio(1e6)], 1));
        m.V.Parar();
        Assert.Null(m.Avancar(0));
        Assert.Equal(FaseVarredura.Parada, m.V.Progresso.Fase);
        Assert.Equal("parada", m.V.Progresso.MotivoFim);
    }

    [Fact]
    public void Recusa_sem_conexao_ou_limite_pausa_sem_contar_tempo_limite_e_repete_a_mesma_pagina()
    {
        var m = Montar();
        m.V.Iniciar();
        m.V.AoRecusa("market.listar", MotivoRecusa.SemConexao);
        Assert.True(m.V.Progresso.Pausada);
        m.Avancar(VarreduraMercado.TempoLimiteMs);
        m.V.AoRecusa("market.listar", MotivoRecusa.SemConexao);
        m.Avancar(VarreduraMercado.TempoLimiteMs);
        m.V.AoRecusa("market.listar", MotivoRecusa.Limite);
        m.Avancar(VarreduraMercado.TempoLimiteMs);
        Assert.Equal(FaseVarredura.Anuncios, m.V.Progresso.Fase);
        Assert.All(m.Enviados, c =>
        {
            Assert.Equal("market.listar", c.T);
            Assert.Equal("0", c.Corpo()["pagina"]!.ToJsonString());
        });
        Assert.True(m.Enviados.Count > 1);
    }

    [Fact]
    public void Recusa_de_outro_tipo_de_comando_nao_afeta_a_varredura_e_invalido_conta_tempo_limite()
    {
        var m = Montar();
        m.V.Iniciar();
        m.V.AoRecusa("shop.buy", MotivoRecusa.SemConexao);
        Assert.False(m.V.Progresso.Pausada);
        m.V.AoRecusa("market.listar", MotivoRecusa.Invalido);
        m.V.AoRecusa("market.listar", MotivoRecusa.Invalido);
        Assert.Equal(FaseVarredura.Parada, m.V.Progresso.Fase);
        Assert.Equal("tempo limite", m.V.Progresso.MotivoFim);
    }

    [Fact]
    public void Pagina_com_todas_as_linhas_invalidas_ou_em_outra_ordem_nao_encerra_a_fase_como_ultima()
    {
        var m = Montar();
        m.V.Iniciar();
        Assert.Equal(OrigemResposta.Avulsa, m.V.AoResposta(Vitrine(0, [], 1, linhas: 24, invalidos: 24)));
        Assert.Equal(OrigemResposta.Avulsa, m.V.AoResposta(Vitrine(0, [Anuncio(1e6)], 1, ordem: "caros")));
        Assert.Null(m.Avancar(VarreduraMercado.EsperaAvulsaMs));
        Assert.Equal(FaseVarredura.Anuncios, m.V.Progresso.Fase);
        Contem(m.Ultimo, new JsonObject { ["t"] = "market.listar", ["pagina"] = 0 });
    }

    [Fact]
    public void Recusa_por_limite_na_fase_de_vendas_adia_e_repete_a_mesma_especie_sem_encerrar()
    {
        var m = Montar(PreferenciasMercado.Padrao with { PaginasMax = 1 });
        m.V.Iniciar();
        m.V.AoResposta(Vitrine(0, [Anuncio(1e6, 7, "Squirtle")], 1));
        m.Avancar(VarreduraMercado.IntervaloMinMs);
        Contem(m.Ultimo, new JsonObject { ["t"] = "market.historicoGlobal", ["busca"] = "Squirtle" });
        var enviados = m.Enviados.Count;
        for (var i = 0; i < VarreduraMercado.TemposLimiteParaEncerrar + 1; i++)
        {
            m.V.AoRecusa("market.historicoGlobal", MotivoRecusa.Limite);
            m.Avancar(VarreduraMercado.EsperaRecusaMs);
        }
        Assert.Equal(FaseVarredura.Vendas, m.V.Progresso.Fase);
        Assert.True(m.Enviados.Count > enviados);
        Assert.All(m.Enviados.Skip(enviados - 1), c => Contem(c.Corpo(), new JsonObject { ["t"] = "market.historicoGlobal", ["busca"] = "Squirtle" }));
    }
}
