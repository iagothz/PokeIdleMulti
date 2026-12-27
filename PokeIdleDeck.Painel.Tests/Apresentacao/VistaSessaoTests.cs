using System.Text.Json.Nodes;
using PokeIdleDeck.Painel.Analise;
using PokeIdleDeck.Painel.Apresentacao;
using PokeIdleDeck.Painel.Dominio;
using PokeIdleDeck.Painel.Configuracao;
using PokeIdleDeck.Painel.Conta;
using PokeIdleDeck.Painel.Tests.Dominio;

namespace PokeIdleDeck.Painel.Tests.Apresentacao;

public class VistaSessaoTests
{
    private const long T0 = 1795730000000;

    private static (ModeloConta Modelo, long Agora) DaFixture()
    {
        long agora = T0;
        var app = new AplicacaoConta(new LogMemoria(), ConfigPainel.Padrao with { SessaoMinimaMs = 0 }, () => agora);
        var (especies, itens) = CatalogoTests.Catalogos();
        app.DefinirCatalogos(especies, itens);
        app.Receber(Fixture.Json("welcome.json"), T0);
        foreach (var b in Fixture.Json("batalha-bellsprout.json").AsArray())
        {
            agora = T0 + b!["em"]!.GetValue<long>();
            app.Receber(new JsonObject { ["t"] = b["t"]!.DeepClone(), ["ev"] = b["ev"]!.DeepClone() }, agora);
        }
        return (app.Modelo(), agora);
    }

    [Fact]
    public void Sem_sessao_mostra_o_convite_e_a_faixa_vazia()
    {
        var v = VistaSessao.Montar(null, 0);
        Assert.Equal("Nenhuma hunt ativa. Entre numa hunt para começar a medir.", v.Vazio);
        Assert.Equal(["—", "—", "—", "—"], VistaSessao.Faixa(null).Select(i => i.Valor));
        Assert.Equal(["XP/h", "Lucro/h", "Autonomia", "Meta"], VistaSessao.Faixa(null).Select(i => i.Rotulo));
    }

    [Fact]
    public void Faixa_mostra_medindo_antes_de_2_minutos()
    {
        var (m, _) = DaFixture();
        var faixa = VistaSessao.Faixa(m);
        Assert.Equal(["medindo…", "medindo…", "—"], faixa.Take(3).Select(i => i.Valor));
        Assert.Equal("nv 5", faixa[3].Rotulo);
    }

    [Fact]
    public void Sessao_da_fixture_vira_textos_da_extensao()
    {
        var (m, agora) = DaFixture();
        var v = VistaSessao.Montar(m, agora);
        Assert.Null(v.Vazio);
        Assert.Equal("Bellsprout", v.Hunt);
        Assert.Equal("1min 38s ativo · 3 abates", v.Resumo);
        Assert.Equal("A pé", v.Farm);
        Assert.Equal(("Lucro/h", "-48,7 mil", "medindo…"), (v.Kpis[0].Rotulo, v.Kpis[0].Valor, v.Kpis[0].Detalhe));
        Assert.Equal(("XP/h", "882"), (v.Kpis[1].Rotulo, v.Kpis[1].Valor));
        Assert.Equal(("Autonomia", "—", "medindo consumo"), (v.Kpis[2].Rotulo, v.Kpis[2].Valor, v.Kpis[2].Detalhe));
        Assert.Equal(11 - 1, v.Grade.Count);
        Assert.Contains(v.Grade, g => g.Rotulo == "Desmaios" && g.Valor == "1");
        Assert.Contains(v.Grade, g => g.Rotulo == "Captura" && g.Valor == "100%");
        Assert.Equal([("Potion", "1", "100"), ("Revive", "1", "1.000"), ("Poke Ball", "1", "50"), ("Great Ball", "1", "300")], v.Consumidos.Select(c => (c.Nome, c.Qtd, c.Custo)));
        Assert.Equal("Medindo o consumo: precisa de 5 min ativos e 3 usos.", v.AutonomiaResumo);
        Assert.Equal([("Seed", "2", "2 abates"), ("Bronze Boss Token", "1", "3 abates")], v.Drops.Select(d => (d.Nome, d.Qtd, d.ACada)));
        Assert.Equal(("vantagem", false), (v.Tipo!.Value.Rotulo, v.Tipo.Value.Perigo));
    }

    [Fact]
    public void Texto_corrido_reune_tudo_para_o_autoteste()
    {
        var (m, agora) = DaFixture();
        var texto = VistaSessao.Montar(m, agora).Texto();
        Assert.Contains("Bellsprout", texto);
        Assert.Contains("3 abates", texto);
        Assert.Contains("Potion", texto);
    }
    private static PokemonJogador Pk(string id, string nome, double level) =>
        PokeIdleDeck.Painel.Analise.Projecao.SoId(id) with { Nome = nome, Level = level };

    [Fact]
    public void Faixa_mostra_melhor_hunt_so_quando_vale()
    {
        var (m, _) = DaFixture();
        Assert.Equal(4, VistaSessao.Faixa(m).Count);
        var linha = m.Ranking!.Linhas[0];
        var rec = new RecomendacaoHunt(linha, Recomendacoes.Estimar(linha), null, null, 0.25, true, false, []);
        var faixa = VistaSessao.Faixa(m with { Resumo = m.Resumo with { MelhorHunt = rec } });
        Assert.Equal(5, faixa.Count);
        Assert.Equal(("Melhor hunt", $"{linha.Nome} +25%"), (faixa[4].Rotulo, faixa[4].Valor));
    }

    [Fact]
    public void Nota_da_sessao_compara_com_as_outras_hunts()
    {
        var (m, agora) = DaFixture();
        var s = m.Sessao! with { Taxas = m.Sessao!.Taxas with { MsAtivo = 600_000 } };
        var xp = s.Taxas.XpPokemonH;
        var outras = new OutrasHunts([xp / 2, xp / 3, xp * 2], [0, 0, 0], [0, 0, 0], [0, 0, 0]);
        var v = VistaSessao.Montar(m with { Sessao = s with { Referencia = new ReferenciaHunt(outras, null) } }, agora);
        Assert.Equal("melhor que 67% das hunts", v.Kpis[1].Detalhe);
    }

    [Fact]
    public void Dica_do_tipo_do_dia_aponta_o_pokemon_e_a_hunt()
    {
        var (m, agora) = DaFixture();
        var doTipo = new DoTipoDoDia(Pk("2", "Squirtle", 8), "geodude", "Geodude", 3200, 1500, "Bellsprout");
        var v = VistaSessao.Montar(m with { Sazonal = new ModeloSazonal("WATER", null, false, DoTipo: doTipo) }, agora);
        Assert.Equal("Hoje é dia WATER: o seu Squirtle (nv 8) causa dano ×2 e recebe ¼ do dano. Melhor hunt para ele: Geodude, com 3.200 XP/h (seu ativo faz 1.500 na melhor hunt dele, Bellsprout).", v.DicaDoTipo);
        Assert.Contains(v.DicaDoTipo!, v.Texto());
        var semAtivo = VistaSessao.Montar(m with { Sazonal = new ModeloSazonal("WATER", null, false, DoTipo: doTipo with { AtivoXpH = null, Pokemon = PokeIdleDeck.Painel.Analise.Projecao.SoId("9") }) }, agora);
        Assert.Equal("Hoje é dia WATER: o seu Pokémon 9 causa dano ×2 e recebe ¼ do dano. Melhor hunt para ele: Geodude, com 3.200 XP/h.", semAtivo.DicaDoTipo);
    }

    [Fact]
    public void Aviso_sazonal_com_efeito_ganhou_perdeu_e_neutro()
    {
        var m = new MudancaSazonal("FIRE", "WATER", 123);
        const string Cauda = " Sem o Shield do Novato, selvagens WATER também ficam mais fortes. O ranking passa a usar as sessões medidas em dia WATER quando houver.";
        Assert.Equal("O dia sazonal mudou de FIRE para WATER. Charmander (FIRE) perdeu o bônus do dia: deixa de causar dano ×2 e de receber só ¼ do dano." + Cauda,
            VistaSessao.TextoAvisoSazonal(m, EfeitoSazonal.Perdeu, "Charmander"));
        Assert.Equal("O dia sazonal mudou de FIRE para WATER. Seu ativo é WATER e ganhou o bônus do dia: causa dano ×2 e recebe só ¼ do dano." + Cauda,
            VistaSessao.TextoAvisoSazonal(m, EfeitoSazonal.Ganhou, null));
        Assert.Equal("O dia sazonal mudou de FIRE para WATER." + Cauda, VistaSessao.TextoAvisoSazonal(m, null, "Charmander"));
    }

    [Fact]
    public void Faixa_mostra_o_modo_e_Pausado_ganha()
    {
        var m = new ModeloConta(null, null, null, null, new ResumoFaixa(false, null, null, null, null), 0, 0, [])
        {
            Automacao = new PokeIdleDeck.Painel.Automacao.ModeloAutomacao(true, false, null, null, [], null, null, Modo: PokeIdleDeck.Painel.Automacao.ModoAutomacao.Automatico),
        };
        Assert.Contains(VistaSessao.Faixa(m), i => i.Rotulo == "Automação" && i.Valor == "Ligada");
        m = m with { Automacao = m.Automacao! with { Modo = PokeIdleDeck.Painel.Automacao.ModoAutomacao.Recomendar } };
        Assert.Contains(VistaSessao.Faixa(m), i => i.Rotulo == "Automação" && i.Valor == "Sugere");
        m = m with { Automacao = m.Automacao! with { PausaAte = 1 } };
        Assert.Contains(VistaSessao.Faixa(m), i => i.Rotulo == "Automação" && i.Valor == "Pausada");
    }

    [Fact]
    public void Faixa_nao_mostra_automacao_em_manual()
    {
        var m = new ModeloConta(null, null, null, null, new ResumoFaixa(false, null, null, null, null), 0, 0, [])
        {
            Automacao = new PokeIdleDeck.Painel.Automacao.ModeloAutomacao(false, false, null, null, [], null, null),
        };
        Assert.DoesNotContain(VistaSessao.Faixa(m), i => i.Rotulo == "Automação");
    }
}
