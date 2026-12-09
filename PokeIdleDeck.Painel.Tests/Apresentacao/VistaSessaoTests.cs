using System.Text.Json.Nodes;
using PokeIdleDeck.Painel.Apresentacao;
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
        Assert.Equal("· 1min 38s ativo · 3 abates", v.Resumo);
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
}
