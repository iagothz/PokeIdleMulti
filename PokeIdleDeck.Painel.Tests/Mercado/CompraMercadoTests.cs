using System.Text.Json.Nodes;
using PokeIdleDeck.Painel.Analise;
using PokeIdleDeck.Painel.Automacao;
using PokeIdleDeck.Painel.Dominio;
using PokeIdleDeck.Painel.Mercado;
using PokeIdleDeck.Painel.Protocolo;
using PokeIdleDeck.Painel.Registro;
using static PokeIdleDeck.Painel.Tests.Automacao.FakesAutomacao;

namespace PokeIdleDeck.Painel.Tests.Mercado;

public class CompraMercadoTests
{
    private static readonly TetoPokemon ColecaoCheia = new(new(10, 5000), new(5000, 5000));

    [Fact]
    public void Colecao_cheia_segura_a_compra_automatica_e_a_manual_e_volta_ao_abrir_vaga()
    {
        var c = new Cenario { Teto = ColecaoCheia };
        c.M.Tique();
        Assert.Empty(c.Enviados);
        Assert.Contains("Coleção cheia", c.M.Status.Texto);
        Assert.Contains("Coleção cheia", c.M.Pedir("7", 800_000));
        Assert.Empty(c.Enviados);
        c.Teto = ColecaoCheia with { Colecao = new(4999, 5000) };
        c.M.Tique();
        Assert.Equal(["market.anuncio"], c.Tipos);
        Assert.DoesNotContain("Coleção cheia", c.M.Status.Texto);
    }

    [Fact]
    public void Colecao_que_enche_durante_a_conferencia_nao_compra_e_tenta_depois()
    {
        var c = new Cenario();
        c.M.Tique();
        c.Teto = ColecaoCheia;
        c.Anuncio("7", 800_000);
        Assert.Equal(0, c.Compras);
        Assert.Contains("Coleção cheia", c.M.Status.Mensagem);
        c.Teto = null;
        c.Avancar(60_000);
        c.Anuncio("7", 800_000);
        Assert.Equal(1, c.Compras);
    }

    [Fact]
    public void Depot_cheio_nao_segura_a_compra()
    {
        var c = new Cenario { Teto = new(new(5000, 5000), new(10, 5000)) };
        c.M.Tique();
        Assert.Single(c.Enviados);
    }

    private static readonly PreferenciasMercado Limites = PreferenciasMercado.Padrao with
    {
        CompraAutomatica = true,
        PrecoMaxCompra = 1_000_000,
        GastoMaxDia = 1_500_000,
        ReservaGold = 100_000,
    };

    private sealed class Cenario
    {
        public long Agora = 1_800_000_000_000;
        public PreferenciasMercado Prefs = Limites;
        public double? Gold = 5_000_000;
        public bool PodeAutomatico = true;
        public TetoPokemon? Teto;
        public SituacaoComando? Resposta = SituacaoComando.Enviado;
        public string? Gravado;
        public bool FalharGravacao;
        public List<Oportunidade> Oportunidades = [Op("7", 800_000)];
        public List<(Comando C, string Origem)> Enviados = [];
        public LogMemoria Log = new();
        public CompraMercado M;

        public Cenario() => M = Nova();

        public CompraMercado Nova() => new(new DepsCompra(
            (c, o) =>
            {
                if (Resposta is not null)
                    Enviados.Add((c, o));
                return Resposta;
            },
            () => Agora,
            () => Prefs,
            () => JogadorDe(gold: Gold) with { Teto = Teto },
            () => Oportunidades,
            () => PodeAutomatico,
            new LivroCompras(() => Gravado, t =>
            {
                if (FalharGravacao)
                    throw new IOException("disco");
                Gravado = t;
            }, Log),
            Log));

        public IReadOnlyList<string> Tipos => Enviados.Select(e => e.C.T).ToList();

        public int Compras => Tipos.Count(t => t == "market.comprar");

        public void Anuncio(string id, double preco, string estado = "aberto", string moeda = "gold", int nivel = 120, long? compravelEm = null, string tipo = "pokemon", long qtd = 1) =>
            M.Receber(JsonNode.Parse($$"""
                {"t":"market","aba":"anuncio","id":{{id}},"anuncio":{"id":{{id}},"estado":"{{estado}}","tipo":"{{tipo}}","moeda":"{{moeda}}","preco":{{preco}},"qtd":{{qtd}},"vendedor":"outro","compravelEm":{{(compravelEm is long c ? c : "null")}},"ficha":{"speciesId":69,"nome":"Bellsprout","level":{{nivel}},"nota":4,"shiny":false} } }
                """));

        public void Evento(string json) => M.AoEventos([JsonNode.Parse(json)]);

        public void Avancar(long ms)
        {
            Agora += ms;
            M.Tique();
        }

        public void AteComprar()
        {
            M.Tique();
            Anuncio("7", 800_000);
        }

        public void Historico(string linhas)
        {
            var seq = Enviados.Last(e => e.C.T == "market.historicoCompras").C.Corpo()["seq"]!.GetValue<int>();
            M.Receber(JsonNode.Parse($$"""{"t":"market","aba":"historicoCompras","pagina":0,"porPagina":30,"total":1,"seq":{{seq}},"linhas":[{{linhas}}]}"""));
        }

        public string LinhaComprada(double preco = 800_000, long? em = null) =>
            $$$"""{"tipo":"pokemon","moeda":"gold","bruto":{{{preco}}},"em":{{{em ?? Agora}}},"ficha":{"speciesId":69,"nome":"Bellsprout","level":120}}""";

        public SituacaoCompra? Situacao => M.Status.Compras.FirstOrDefault()?.Situacao;
    }

    private static Oportunidade Op(string id, double preco, double margemPct = 50) => new(
        new AnuncioMercado(new FichaMercado { EspecieId = 69, Nome = "Bellsprout", Nivel = 120, Nota = 4 }) { Id = id, Preco = preco },
        new EstimativaPreco(preco * 2, FontePreco.VendasEstrito, 5, []),
        preco * margemPct / 100,
        margemPct);

    [Fact]
    public void Confere_o_anuncio_antes_e_so_depois_compra_uma_vez()
    {
        var c = new Cenario();
        c.M.Tique();
        Assert.Equal(new[] { "market.anuncio" }, c.Tipos);
        c.Anuncio("7", 800_000);
        Assert.Equal("""{"t":"market.comprar","id":7,"qtd":1,"preco":800000,"moeda":"gold","sorteioUi":1}""", c.Enviados[1].C.ParaJson());
        Assert.Equal(OrigensAutomacao.Compra, c.Enviados[1].Origem);
        Assert.Equal(SituacaoCompra.Pendente, c.Situacao);
        c.Avancar(1000);
        c.Anuncio("7", 800_000);
        Assert.Equal(1, c.Compras);
    }

    [Fact]
    public void Vencer_o_sorteio_confirma_e_nunca_repete_o_anuncio()
    {
        var c = new Cenario();
        c.AteComprar();
        c.Evento("""{"k":"mktSorteio","id":7,"fase":"fim","ok":true,"tipo":"pokemon"}""");
        Assert.Equal(SituacaoCompra.Comprada, c.Situacao);
        Assert.Equal(800_000, c.M.Status.Gasto24h);
        c.Avancar(60_000);
        Assert.Equal(1, c.Compras);
        Assert.Single(c.Tipos, t => t == "market.anuncio");
    }

    [Fact]
    public void Perder_o_sorteio_devolve_o_orcamento()
    {
        var c = new Cenario();
        c.AteComprar();
        c.Evento("""{"k":"mktSorteio","id":8,"fase":"fim","ok":true}""");
        Assert.Equal(SituacaoCompra.Pendente, c.Situacao);
        c.Evento("""{"k":"mktSorteio","id":7,"fase":"fim","perdeu":true}""");
        Assert.Equal(SituacaoCompra.NaoComprada, c.Situacao);
        Assert.Equal(0, c.M.Status.Gasto24h);
    }

    [Fact]
    public void Sorteio_longo_estende_a_espera()
    {
        var c = new Cenario();
        c.AteComprar();
        c.Evento($$"""{"k":"mktSorteio","id":7,"fase":"entrou","sorteioAte":{{c.Agora + 60_000}}}""");
        c.Avancar(60_000);
        Assert.DoesNotContain("market.historicoCompras", c.Tipos);
        c.Avancar(CompraMercado.FolgaSorteioMs + 1);
        c.M.Tique();
        Assert.Contains("market.historicoCompras", c.Tipos);
    }

    [Theory]
    [InlineData("preco")]
    [InlineData("saiu")]
    [InlineData("gemas")]
    [InlineData("outro")]
    [InlineData("retido")]
    [InlineData("item")]
    [InlineData("lote")]
    public void Anuncio_diferente_do_que_o_radar_viu_nao_e_comprado(string caso)
    {
        var c = new Cenario();
        c.M.Tique();
        switch (caso)
        {
            case "preco": c.Anuncio("7", 800_001); break;
            case "saiu": c.Anuncio("7", 800_000, estado: "vendido"); break;
            case "gemas": c.Anuncio("7", 800_000, moeda: "orb"); break;
            case "outro": c.Anuncio("7", 800_000, nivel: 100); break;
            case "retido": c.Anuncio("7", 800_000, compravelEm: c.Agora + 60_000); break;
            case "item": c.Anuncio("7", 800_000, tipo: "item"); break;
            case "lote": c.Anuncio("7", 800_000, qtd: 2); break;
        }
        c.Avancar(1000);
        Assert.Equal(0, c.Compras);
        Assert.Empty(c.M.Status.Compras);
    }

    [Fact]
    public void Anuncio_que_nao_existe_mais_e_abandonado()
    {
        var c = new Cenario();
        c.M.Tique();
        c.M.Receber(JsonNode.Parse("""{"t":"market","aba":"anuncio","id":7,"anuncio":null}"""));
        c.Avancar(1000);
        Assert.Single(c.Enviados);
    }

    [Theory]
    [InlineData("precoMax")]
    [InlineData("gasto")]
    [InlineData("reserva")]
    [InlineData("desligada")]
    [InlineData("margem")]
    [InlineData("caro")]
    [InlineData("acimaDoDia")]
    [InlineData("semReserva")]
    [InlineData("semGold")]
    [InlineData("modo")]
    public void Sem_passar_em_todos_os_limites_nao_compra(string caso)
    {
        var c = new Cenario();
        switch (caso)
        {
            case "precoMax": c.Prefs = Limites with { PrecoMaxCompra = null }; break;
            case "gasto": c.Prefs = Limites with { GastoMaxDia = null }; break;
            case "reserva": c.Prefs = Limites with { ReservaGold = null }; break;
            case "desligada": c.Prefs = Limites with { CompraAutomatica = false }; break;
            case "margem": c.Oportunidades = [Op("7", 800_000, 29)]; break;
            case "caro": c.Oportunidades = [Op("7", 1_000_001)]; break;
            case "acimaDoDia": c.Prefs = Limites with { GastoMaxDia = 799_999 }; break;
            case "semReserva": c.Gold = 899_999; break;
            case "semGold": c.Gold = null; break;
            case "modo": c.PodeAutomatico = false; break;
        }
        c.M.Tique();
        Assert.Empty(c.Enviados);
    }

    [Fact]
    public void Limite_apertado_entre_a_conferencia_e_a_resposta_cancela()
    {
        var c = new Cenario();
        c.M.Tique();
        c.Prefs = Limites with { CompraAutomatica = false };
        c.Anuncio("7", 800_000);
        Assert.Equal(0, c.Compras);
    }

    [Fact]
    public void O_gasto_em_24_horas_vale_depois_de_reabrir_o_deck()
    {
        var c = new Cenario();
        c.AteComprar();
        c.Evento("""{"k":"mktSorteio","id":7,"fase":"fim","ok":true}""");
        c.Oportunidades = [Op("9", 800_000)];
        c.M = c.Nova();
        c.Avancar(60_000);
        Assert.Single(c.Tipos, t => t == "market.anuncio");
        c.Avancar(86_400_000);
        Assert.Equal(2, c.Tipos.Count(t => t == "market.anuncio"));
    }

    [Fact]
    public void Sem_resposta_conta_como_gasto_para_e_confere_o_historico()
    {
        var c = new Cenario { Oportunidades = [Op("7", 800_000), Op("9", 300_000)] };
        c.AteComprar();
        c.Avancar(CompraMercado.EsperaCompraMs + 1);
        Assert.Equal(800_000, c.M.Status.Gasto24h);
        c.M.Tique();
        Assert.Equal("market.historicoCompras", c.Tipos[^1]);
        c.Historico(c.LinhaComprada());
        Assert.Equal(SituacaoCompra.Comprada, c.Situacao);
    }

    [Fact]
    public void Historico_sem_a_compra_libera_o_valor()
    {
        var c = new Cenario();
        c.AteComprar();
        c.Avancar(CompraMercado.EsperaCompraMs + 1);
        c.M.Tique();
        c.Historico(c.LinhaComprada(em: c.Agora - 3_600_000));
        Assert.Equal(SituacaoCompra.Pendente, c.Situacao);
        c.Avancar(CompraMercado.SorteioMaximoMs);
        c.Historico(c.LinhaComprada(em: c.Agora - 3_600_000));
        Assert.Equal(SituacaoCompra.NaoComprada, c.Situacao);
        Assert.Equal(0, c.M.Status.Gasto24h);
    }

    [Fact]
    public void Compra_pendente_ao_fechar_o_deck_e_conferida_na_volta()
    {
        var c = new Cenario();
        c.AteComprar();
        c.M = c.Nova();
        c.Oportunidades = [Op("9", 300_000)];
        c.Avancar(CompraMercado.EsperaCompraMs + 1);
        Assert.Equal("market.historicoCompras", c.Tipos[^1]);
        Assert.DoesNotContain(c.Enviados, e => e.C.T == "market.anuncio" && e.C.Corpo()["id"]!.GetValue<long>() == 9);
        c.Historico(c.LinhaComprada(em: c.Agora - CompraMercado.EsperaCompraMs));
        Assert.Equal(SituacaoCompra.Comprada, c.Situacao);
    }

    [Fact]
    public void Historico_sem_resposta_segue_travado_e_tenta_de_novo()
    {
        var c = new Cenario { Oportunidades = [Op("7", 800_000), Op("9", 300_000)] };
        c.AteComprar();
        c.Avancar(CompraMercado.EsperaCompraMs + 1);
        c.M.Tique();
        c.Avancar(CompraMercado.EsperaHistoricoMs + 1);
        c.M.Tique();
        Assert.Equal(2, c.Tipos.Count(t => t == "market.historicoCompras"));
        Assert.Single(c.Tipos, t => t == "market.anuncio");
        Assert.Equal(800_000, c.M.Status.Gasto24h);
    }

    [Fact]
    public void Aviso_de_compra_sem_o_id_confere_o_historico_na_hora()
    {
        var c = new Cenario();
        c.AteComprar();
        c.Evento("""{"k":"marketComprado","descricao":"Bellsprout"}""");
        Assert.Equal(SituacaoCompra.Pendente, c.Situacao);
        c.Avancar(1000);
        c.Historico(c.LinhaComprada());
        Assert.Equal(SituacaoCompra.Comprada, c.Situacao);
    }

    [Theory]
    [InlineData("market.retencao")]
    [InlineData("market.sorteioSemCoins")]
    public void Recusa_sem_id_so_adianta_a_conferencia_e_nao_libera_o_valor(string msg)
    {
        var c = new Cenario { Oportunidades = [Op("7", 800_000), Op("9", 300_000)] };
        c.AteComprar();
        c.Evento($$"""{"k":"aviso","msg":"{{msg}}"}""");
        Assert.Equal("market.historicoCompras", c.Tipos[^1]);
        c.Historico("");
        Assert.Equal(SituacaoCompra.Pendente, c.Situacao);
        Assert.Equal(800_000, c.M.Status.Gasto24h);
        c.Avancar(1000);
        Assert.Equal(1, c.Compras);
    }

    [Fact]
    public void Sorteio_em_andamento_resiste_a_reabrir_o_deck()
    {
        var c = new Cenario();
        c.AteComprar();
        c.Evento($$"""{"k":"mktSorteio","id":7,"fase":"entrou","sorteioAte":{{c.Agora + 9 * 60_000}}}""");
        c.M = c.Nova();
        c.Avancar(CompraMercado.EsperaCompraMs + 1);
        Assert.DoesNotContain("market.historicoCompras", c.Tipos);
        c.Avancar(8 * 60_000);
        c.Historico("");
        Assert.Equal(SituacaoCompra.NaoComprada, c.Situacao);
    }

    [Fact]
    public void Linha_antiga_ilegivel_no_historico_nao_trava_as_compras()
    {
        var c = new Cenario();
        c.AteComprar();
        c.Avancar(CompraMercado.SorteioMaximoMs + 1);
        c.Historico($$"""{"tipo":"pokemon","moeda":"gold","bruto":5,"em":{{c.Agora - 86_400_000}}}""");
        Assert.Equal(SituacaoCompra.NaoComprada, c.Situacao);
    }

    [Fact]
    public void Linha_ilegivel_que_pode_ser_a_compra_segura_ate_24_horas()
    {
        var c = new Cenario();
        c.AteComprar();
        c.Avancar(CompraMercado.SorteioMaximoMs + 1);
        c.Historico($$"""{"tipo":"pokemon","moeda":"gold","bruto":800000,"em":{{c.Agora - 60_000}}}""");
        Assert.Equal(SituacaoCompra.Pendente, c.Situacao);
        c.Avancar(LivroCompras.JanelaGastoMs);
        Assert.Equal(SituacaoCompra.NaoComprada, c.Situacao);
        Assert.Contains("24 h", c.M.Status.Mensagem);
    }

    [Fact]
    public void Anuncio_em_retencao_volta_a_valer_quando_ela_acaba()
    {
        var c = new Cenario();
        c.M.Tique();
        c.Anuncio("7", 800_000, compravelEm: c.Agora + 60_000);
        c.Avancar(30_000);
        Assert.Single(c.Enviados);
        c.Avancar(31_000);
        Assert.Equal(2, c.Enviados.Count);
    }

    [Fact]
    public void Aviso_desconhecido_nao_libera_o_valor()
    {
        var c = new Cenario();
        c.AteComprar();
        c.Evento("""{"k":"aviso","msg":"guild.brasaoEspera"}""");
        Assert.Equal(SituacaoCompra.Pendente, c.Situacao);
    }

    [Fact]
    public void Pedido_de_2fa_para_a_compra_automatica()
    {
        var c = new Cenario { Oportunidades = [Op("7", 800_000), Op("9", 300_000)] };
        c.AteComprar();
        c.Evento("""{"k":"tfaPedir","acao":"compra"}""");
        Assert.Equal(SituacaoCompra.Pendente, c.Situacao);
        c.Avancar(60_000);
        Assert.Equal(1, c.Compras);
        Assert.Single(c.Tipos, t => t == "market.anuncio");
        Assert.Contains("2FA", c.M.Status.Texto);
    }

    [Fact]
    public void Comando_que_nao_saiu_do_deck_libera_mas_timeout_continua_contando()
    {
        var c = new Cenario();
        c.AteComprar();
        c.M.AoResultadoComando("market.comprar", false, MotivoRecusa.Timeout);
        Assert.Equal(800_000, c.M.Status.Gasto24h);
        c.M.AoResultadoComando("market.comprar", false, MotivoRecusa.SemConexao);
        Assert.Equal(0, c.M.Status.Gasto24h);
    }

    [Fact]
    public void Sem_conseguir_gravar_o_gasto_nao_compra()
    {
        var c = new Cenario { FalharGravacao = true };
        c.AteComprar();
        Assert.Equal(0, c.Compras);
        Assert.Empty(c.M.Status.Compras);
    }

    [Fact]
    public void Livro_ilegivel_bloqueia_a_compra_em_vez_de_zerar_o_gasto()
    {
        var c = new Cenario { Gravado = "{quebrado" };
        c.M = c.Nova();
        c.M.Tique();
        Assert.Empty(c.Enviados);
        Assert.NotNull(c.M.Pedir("7", 800_000));
        Assert.Equal("{quebrado", c.Gravado);
    }

    [Fact]
    public void No_recomendar_simula_uma_vez_sem_contar_gasto()
    {
        var c = new Cenario();
        c.M.Tique();
        c.Resposta = SituacaoComando.Simulado;
        c.Anuncio("7", 800_000);
        Assert.Equal(0, c.M.Status.Gasto24h);
        Assert.Empty(c.M.Status.Compras);
        c.Avancar(60_000);
        Assert.Equal(1, c.Compras);
    }

    [Fact]
    public void Compra_segurada_pelo_guardiao_nao_conta_gasto()
    {
        var c = new Cenario();
        c.M.Tique();
        c.Resposta = null;
        c.Anuncio("7", 800_000);
        Assert.Empty(c.M.Status.Compras);
    }

    [Fact]
    public void Botao_compra_o_confirmado_mesmo_com_a_automatica_desligada()
    {
        var c = new Cenario { Prefs = PreferenciasMercado.Padrao, PodeAutomatico = false };
        Assert.Null(c.M.Pedir("7", 800_000));
        c.Anuncio("7", 800_000);
        Assert.Equal(1, c.Compras);
        Assert.Equal(OrigensAutomacao.Usuario, c.Enviados[^1].Origem);
        Assert.NotNull(c.M.Pedir("7", 800_000));
    }

    [Fact]
    public void Botao_recusa_preco_mudado_anuncio_sumido_e_gold_insuficiente()
    {
        var c = new Cenario { Prefs = PreferenciasMercado.Padrao };
        Assert.NotNull(c.M.Pedir("7", 700_000));
        Assert.NotNull(c.M.Pedir("99", 800_000));
        c.Gold = 799_999;
        Assert.NotNull(c.M.Pedir("7", 800_000));
        Assert.Empty(c.Enviados);
    }

    [Fact]
    public void Ligada_sem_os_limites_explica_o_que_falta()
    {
        var c = new Cenario { Prefs = PreferenciasMercado.Padrao with { CompraAutomatica = true } };
        Assert.Contains("preço máximo", c.M.Status.Texto);
        Assert.Contains("reserva", c.M.Status.Texto);
    }
}
