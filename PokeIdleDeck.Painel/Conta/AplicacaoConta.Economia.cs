using System.Globalization;
using System.Text.Json.Nodes;
using PokeIdleDeck.Painel.Analise;
using PokeIdleDeck.Painel.Dominio;
using PokeIdleDeck.Painel.Dominio.Sessao;
using PokeIdleDeck.Painel.Protocolo;
using PokeIdleDeck.Painel.Registro;

namespace PokeIdleDeck.Painel.Conta;

public sealed partial class AplicacaoConta
{
    private const string NomeFragmentoOvo = "Shiny Egg Fragment";
    private const long ValidadeLimitesMs = 5 * 60_000;
    private const long EsperaPedidoLimitesMs = 60_000;
    private LimitesDoDia? _limites;
    private long _limitesEm;
    private long? _limitesPedidosEm;
    private (IReadOnlyList<Hunt> Hunts, Dictionary<string, double?> Valores) _cacheFormulaCaptura = ([], new());

    private void ReceberLimites(JsonNode? dados)
    {
        if (Json.Texto(Json.Campo(dados, "t")) != LimitesDoDia.TipoMensagem)
            return;
        if (LimitesDoDia.Ler(dados, _agora(), _limites) is not { } limites)
        {
            _log.Warn("Limite de drops do dia fora do formato esperado");
            return;
        }
        _limites = limites;
        _limitesEm = _agora();
    }

    private LimitesDoDia? LimitesDeHoje()
    {
        var agora = _agora();
        var validos = _limites is { } l && l.ZeraEm > agora ? l : null;
        var pediuHaPouco = _limitesPedidosEm is long em && agora - em < EsperaPedidoLimitesMs;
        if ((validos is null || agora - _limitesEm >= ValidadeLimitesMs) && !pediuHaPouco && _conectado())
        {
            _limitesPedidosEm = agora;
            Automacao.Emissor.Enviar(Comando.WikiEconomia(), "economia");
        }
        return validos;
    }

    private double BonusLootPct()
    {
        var agora = _agora();
        return Multiplicadores.Calcular(EntradaMultiplicadores.De(_estado.Bonus(agora), agora)).BonusLootPct;
    }

    public EconomiaHunt? Economia()
    {
        if (!_estado.RecebeuWelcome)
            return null;
        var jogador = _estado.Jogador();
        var atual = _rastreador.SessaoAoVivo(_agora());
        var hunt = _estado.HuntPorSlug(atual?.HuntSlug ?? jogador?.HuntSlug);
        if (hunt is null || jogador is null)
            return null;
        AtualizarAnalises(_agora(), Precos(), jogador);
        var taxas = atual is not null && atual.MsAtivo >= ModeloConta.AmostraRitmoMs ? Taxas.De(atual, Precos()) : null;
        var simulado = _cacheTime?.Linhas.FirstOrDefault(l => l.Pokemon.Id.Texto == jogador.ActiveId);
        var idFragmento = _itens.PorNome(NomeFragmentoOvo)?.Id;
        var bolas = _estado.Bolas.Values.ToList();
        var economia = ServicoEconomia.MontarEconomia(new EntradaEconomia(
            hunt,
            _estado.Hunts,
            _especies,
            bolas,
            jogador.Bolas,
            _estado.Captura,
            _estado.ChanceShiny,
            taxas?.AbatesH ?? simulado?.AbatesH ?? 0,
            taxas is not null ? RitmoProgresso.Sessao : simulado is not null ? RitmoProgresso.Simulado : RitmoProgresso.Nenhum,
            atual is null ? null : new SessaoEconomia(atual.Capturas, atual.Fugas, atual.Bolas.Values.Sum(), atual.MsAtivo),
            idFragmento is long id ? jogador.Itens.GetValueOrDefault(id.ToString(CultureInfo.InvariantCulture)) : 0,
            LimitesDeHoje(),
            _agora(),
            BonusLootPct()));
        var (amostras, fator) = CalibracaoDeCaptura(atual);
        var chances = bolas
            .Where(b => (b.CatchRate ?? 0) > 0)
            .Select(b =>
            {
                var amostra = amostras.FirstOrDefault(a => a.HuntSlug == hunt.Slug && a.BolaId == b.Id);
                return new ChanceDaBola(
                    b.Id,
                    b.Name ?? b.Nome ?? $"Bola {b.Id}",
                    b.PriceGold ?? 0,
                    CalibracaoCaptura.CalibrarChance(
                        ServicoEconomia.ChanceMediaDaBola(economia.Capturas, b.Id),
                        amostra is null ? null : new ContagemCaptura(amostra.Arremessos, amostra.Capturas),
                        fator.Fator));
            })
            .ToList();
        var comCalibracao = economia with { ChancesNaHunt = chances, FatorCaptura = fator };
        return comCalibracao with { Autocatch = AutocatchDaHunt(hunt, atual, comCalibracao) };
    }

    private double? FormulaDeCaptura(string slug, long bolaId)
    {
        if (!ReferenceEquals(_cacheFormulaCaptura.Hunts, _estado.Hunts))
            _cacheFormulaCaptura = (_estado.Hunts, new Dictionary<string, double?>());
        var chave = $"{slug}|{bolaId}";
        if (!_cacheFormulaCaptura.Valores.TryGetValue(chave, out var valor))
        {
            var hunt = _estado.HuntPorSlug(slug);
            valor = hunt is null
                ? null
                : ServicoEconomia.ChanceMediaDaBola(
                    Analise.Economia.AnalisarCaptura(hunt, _especies, _estado.Bolas.Values.ToList(), _estado.Captura, _estado.Hunts),
                    bolaId);
            _cacheFormulaCaptura.Valores[chave] = valor;
        }
        return valor;
    }

    private (IReadOnlyList<AmostraCaptura> Amostras, FatorCaptura Fator) CalibracaoDeCaptura(Sessao? atual)
    {
        var sessoes = _sessoes.Values.Where(s => s.Id != atual?.Id).ToList();
        if (atual is not null)
            sessoes.Add(atual);
        var amostras = CalibracaoCaptura.AmostrasDeCaptura(sessoes);
        return (amostras, CalibracaoCaptura.FatorGlobalCaptura(amostras, FormulaDeCaptura));
    }

    private AnaliseAutocatch? AutocatchDaHunt(Hunt hunt, Sessao? atual, EconomiaHunt economia)
    {
        var jogador = _estado.Jogador();
        var ativo = _estado.PokemonAtivo();
        var sessoes = _sessoes.Values.Where(s => s.HuntSlug == hunt.Slug && s.Id != atual?.Id).ToList();
        if (atual?.HuntSlug == hunt.Slug)
            sessoes.Add(atual);
        var curva = ativo is null ? null : CurvaDaHunt(hunt, ativo, atual, jogador?.Level);
        var abatesHSem = curva?.Projecao.Atual.AbatesH ?? economia.AbatesH;
        if (!(abatesHSem > 0))
            return null;
        var agora = _agora();
        var mult = Multiplicadores.Calcular(EntradaMultiplicadores.De(_estado.Bonus(agora), agora));
        var usadas = new Dictionary<long, int>();
        foreach (var s in sessoes)
            foreach (var (id, q) in s.Bolas)
                if (long.TryParse(id, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n))
                    usadas[n] = usadas.GetValueOrDefault(n) + q;
        long? maisUsada = usadas.Count == 0 ? null : usadas.OrderByDescending(kv => kv.Value).First().Key;
        var precos = Precos();
        return Analise.Autocatch.Analisar(new EntradaAutocatch(
            sessoes,
            precos.Bola,
            curva?.Curva.XpPorAbate ?? FormulasJogo.XpDoNivel(hunt.Nivel) * mult.XpPokemon,
            curva?.Curva.OuroPorAbate ?? FormulasJogo.OuroPorAbate(hunt.Nivel, mult.BonusLootPct),
            abatesHSem,
            economia.ChancesNaHunt.FirstOrDefault(c => c.BolaId == maisUsada)?.Chance.Calibrada ?? ServicoEconomia.ChanceMediaDaBola(economia.Capturas, maisUsada),
            ativo?.Id.Texto));
    }
}
