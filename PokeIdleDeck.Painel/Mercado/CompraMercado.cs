using System.Globalization;
using System.Text.Json.Nodes;
using PokeIdleDeck.Painel.Analise;
using PokeIdleDeck.Painel.Apresentacao;
using PokeIdleDeck.Painel.Automacao;
using PokeIdleDeck.Painel.Dominio;
using PokeIdleDeck.Painel.Protocolo;
using PokeIdleDeck.Painel.Registro;

namespace PokeIdleDeck.Painel.Mercado;

public sealed record DepsCompra(
    Func<Comando, string, SituacaoComando?> Enviar,
    Func<long> Agora,
    Func<PreferenciasMercado> Prefs,
    Func<Jogador?> Jogador,
    Func<IReadOnlyList<Oportunidade>> Oportunidades,
    Func<bool> PodeAutomatico,
    LivroCompras Livro,
    ILogPainel Log,
    Func<ModoAutomacao>? Modo = null);

public sealed record StatusCompra(string Texto, double Gasto24h, IReadOnlyList<CompraRegistrada> Compras, string? Mensagem = null, bool Ocupada = false);

public sealed class CompraMercado(DepsCompra d)
{
    public const long EsperaAnuncioMs = 10_000;
    public const long EsperaCompraMs = 120_000;
    public const long FolgaSorteioMs = 30_000;
    public const long SorteioMaximoMs = 10 * 60_000;
    public const long EsperaHistoricoMs = 60_000;
    public const string OrigemLeitura = "mercado";
    public const string Texto2fa = "O jogo pediu 2FA e a compra automática parou. No jogo, cancele esse pedido: o código pode confirmar a sua última compra manual, e não a do Deck. Para voltar, desligue e ligue a chave.";
    private const long RepetirAnuncioMs = 5 * 60_000;
    private const long RepetirSeguradoMs = 60_000;
    private const long ToleranciaRelogioMs = 120_000;
    private const int PrimeiraSequencia = 500_000_000;

    private readonly Dictionary<string, long> _ignorarAte = new();
    private readonly HashSet<string> _simulados = [];
    private Conferencia? _conferindo;
    private long? _historicoEm;
    private int _seq = PrimeiraSequencia;
    private bool _pediu2fa;
    private string? _mensagem;

    private sealed record Conferencia(string Id, long Preco, FichaMercado Ficha, bool Automatica, long Ate);

    public StatusCompra Status => new(Texto(), d.Livro.Gasto(d.Agora()), d.Livro.Compras, _mensagem, _conferindo is not null || d.Livro.Pendente is not null);

    public string? Pedir(string id, double preco)
    {
        if (Bloqueio() is { } bloqueio)
            return bloqueio;
        if (d.Oportunidades().FirstOrDefault(o => o.Anuncio.Id == id) is not { } o)
            return "Este anúncio saiu da lista; varra de novo.";
        if (!PrecoIgual(o.Anuncio.Preco, preco))
            return "O preço mudou depois que você abriu a confirmação.";
        if (d.Livro.Obter(id) is { Situacao: not SituacaoCompra.NaoComprada })
            return "Este anúncio já foi comprado pelo Deck.";
        if (d.Jogador()?.Gold is not double gold || gold < preco)
            return "Coins insuficientes para esta compra.";
        return Conferir(o, automatica: false) ? null : "Não consegui conferir o anúncio; tente de novo em alguns segundos.";
    }

    public void Tique()
    {
        var agora = d.Agora();
        if (!d.Prefs().CompraAutomatica)
            _pediu2fa = false;
        if (_conferindo is { } c)
        {
            if (agora < c.Ate)
                return;
            _conferindo = null;
            _ignorarAte[c.Id] = agora + RepetirAnuncioMs;
            _mensagem = "O jogo não respondeu à conferência do anúncio; nada foi comprado.";
        }
        if (d.Livro.Pendente is { } pendente)
        {
            AcompanharPendente(pendente, agora);
            return;
        }
        if (_pediu2fa || Bloqueio() is not null || !d.PodeAutomatico())
            return;
        foreach (var o in d.Oportunidades())
            if (Disponivel(o.Anuncio.Id, agora) && DentroDosLimites(o, agora))
            {
                if (!Conferir(o, automatica: true))
                    _ignorarAte[o.Anuncio.Id] = agora + RepetirSeguradoMs;
                return;
            }
    }

    public void Receber(JsonNode? dados)
    {
        if (dados is not JsonObject m || Json.Texto(m["t"]) != "market")
            return;
        switch (Json.Texto(m["aba"]))
        {
            case "anuncio":
                AoAnuncio(m);
                break;
            case "historicoCompras":
                AoHistorico(m);
                break;
        }
    }

    public void AoEventos(IEnumerable<JsonNode?> eventos)
    {
        foreach (var ev in eventos)
        {
            if (ev is not JsonObject o)
                continue;
            switch (Json.Texto(o["k"]))
            {
                case "mktSorteio":
                    AoSorteio(o);
                    break;
                case "marketComprado":
                    AoComprado(o);
                    break;
                case "aviso" when Json.Texto(o["msg"])?.StartsWith("market.", StringComparison.Ordinal) == true:
                    AdiantarConferencia();
                    break;
                case "tfaPedir" when d.Livro.Pendente is not null && Json.Texto(o["acao"]) == "compra":
                    _pediu2fa = true;
                    break;
            }
        }
    }

    public void AoResultadoComando(string t, bool enviado, MotivoRecusa? motivo)
    {
        if (enviado)
            return;
        switch (t)
        {
            case "market.comprar" when d.Livro.Pendente is { } p && motivo is MotivoRecusa.Invalido or MotivoRecusa.Limite or MotivoRecusa.SemConexao:
                Concluir(p, SituacaoCompra.NaoComprada, "o comando não saiu do Deck");
                break;
            case "market.anuncio" when _conferindo is { } c:
                _conferindo = null;
                _ignorarAte[c.Id] = d.Agora() + RepetirSeguradoMs;
                _mensagem = "Não consegui conferir o anúncio; nada foi comprado.";
                break;
        }
    }

    public void Recusar(string motivo) => _mensagem = motivo;

    private string? Bloqueio()
    {
        if (d.Livro.Ilegivel)
            return "O registro de compras desta conta está ilegível; compras bloqueadas. O detalhe ficou no log.";
        if (_conferindo is not null || d.Livro.Pendente is not null)
            return "Espere a compra em andamento terminar.";
        return ColecaoCheia() is { } cheia ? $"{cheia}. Abra uma vaga para comprar." : null;
    }

    private string? ColecaoCheia() => d.Jogador()?.Teto?.Colecao is { Nivel: NivelTeto.Cheio } lado ? VistaTeto.Colecao(lado) : null;

    private bool Disponivel(string id, long agora) =>
        d.Livro.Obter(id) is null
        && !_simulados.Contains(ChaveSimulado(id))
        && (!_ignorarAte.TryGetValue(id, out var ate) || agora >= ate);

    private string ChaveSimulado(string id) => $"{d.Modo?.Invoke()}:{id}";

    private bool DentroDosLimites(Oportunidade o, long agora) =>
        o.MargemPct >= d.Prefs().MargemCompraPct && PrecoDentroDosLimites(o.Anuncio.Preco, agora);

    private bool PrecoDentroDosLimites(double preco, long agora)
    {
        var p = d.Prefs();
        return p is { CompraAutomatica: true, PrecoMaxCompra: long maximo, GastoMaxDia: long porDia, ReservaGold: long reserva }
            && preco <= maximo
            && d.Livro.Gasto(agora) + preco <= porDia
            && d.Jogador()?.Gold is double gold && gold - preco >= reserva;
    }

    private bool Conferir(Oportunidade o, bool automatica)
    {
        if (!long.TryParse(o.Anuncio.Id, NumberStyles.None, CultureInfo.InvariantCulture, out var id)
            || o.Anuncio.Preco is < 1 or > PreferenciasMercado.PrecoMaximo
            || Math.Floor(o.Anuncio.Preco) != o.Anuncio.Preco
            || Comando.MarketAnuncio(id) is not { } comando
            || d.Enviar(comando, OrigemLeitura) != SituacaoComando.Enviado)
            return false;
        _mensagem = null;
        _conferindo = new Conferencia(o.Anuncio.Id, (long)o.Anuncio.Preco, o.Anuncio, automatica, d.Agora() + EsperaAnuncioMs);
        return true;
    }

    private void AoAnuncio(JsonObject m)
    {
        if (_conferindo is not { } c || TextoId(m["id"]) != c.Id)
            return;
        _conferindo = null;
        var agora = d.Agora();
        if (MotivoParaNaoComprar(c, m["anuncio"], agora) is { } motivo)
        {
            _ignorarAte[c.Id] = Json.NumeroFinito(Json.Campo(m["anuncio"], "compravelEm")) is double livre && livre > agora && livre < agora + LivroCompras.JanelaGastoMs
                ? (long)livre
                : long.MaxValue;
            _mensagem = $"{c.Ficha.Nome}: {motivo}; nada foi comprado.";
            return;
        }
        if (ColecaoCheia() is { } cheia)
        {
            _ignorarAte[c.Id] = agora + RepetirSeguradoMs;
            _mensagem = $"{cheia}; nada foi comprado.";
            return;
        }
        if (c.Automatica && (!d.PodeAutomatico() || !PrecoDentroDosLimites(c.Preco, agora)))
        {
            _ignorarAte[c.Id] = agora + RepetirSeguradoMs;
            return;
        }
        Comprar(c, agora);
    }

    private string? MotivoParaNaoComprar(Conferencia c, JsonNode? no, long agora)
    {
        if (no is not JsonObject o || Json.Texto(o["estado"]) != "aberto")
            return "o anúncio já saiu do Mercado";
        if (LeituraMercado.LerAnuncio(no, agora, d.Jogador()?.Nick) is not { } a || a.Id != c.Id || Json.NumeroFinito(o["qtd"]) != 1)
            return "o anúncio não é um pokémon à venda por Coins";
        if (!PrecoIgual(a.Preco, c.Preco))
            return "o preço mudou";
        if (a.EspecieId != c.Ficha.EspecieId || a.Nivel != c.Ficha.Nivel || a.Shiny != c.Ficha.Shiny || a.P5 != c.Ficha.P5 || (a.Nota is double n && c.Ficha.Nota is double v && n != v))
            return "o pokémon do anúncio é outro";
        if (a.Meu)
            return "o anúncio é seu";
        if (a.RetidoAte > agora)
            return "o anúncio ainda não pode ser comprado";
        return a.ExpiraEm <= agora ? "o anúncio expirou" : null;
    }

    private void Comprar(Conferencia c, long agora)
    {
        if (Comando.MarketComprarPokemon(long.Parse(c.Id, CultureInfo.InvariantCulture), c.Preco) is not { } comando)
            return;
        var compra = new CompraRegistrada(c.Id, VistaMercado.NomeFicha(c.Ficha), c.Ficha.EspecieId, c.Ficha.Nivel, c.Preco, agora, SituacaoCompra.Pendente, c.Automatica);
        if (!d.Livro.Adicionar(compra))
        {
            _ignorarAte[c.Id] = agora + RepetirAnuncioMs;
            _mensagem = "Não consegui gravar a compra no banco do Deck; nada foi comprado.";
            return;
        }
        _historicoEm = null;
        var situacao = d.Enviar(comando, c.Automatica ? OrigensAutomacao.Compra : OrigensAutomacao.Usuario);
        if (situacao == SituacaoComando.Enviado)
        {
            d.Log.Info("Compra do Mercado enviada", Ctx.De(("anuncio", c.Id), ("preco", c.Preco), ("automatica", c.Automatica)));
            return;
        }
        d.Livro.Remover(c.Id);
        if (situacao == SituacaoComando.Simulado)
            _simulados.Add(ChaveSimulado(c.Id));
        else
            _ignorarAte[c.Id] = agora + RepetirSeguradoMs;
        _mensagem = situacao == SituacaoComando.Simulado
            ? $"Compraria {compra.Nome} por {Formatar.Curto(compra.Preco)}: no Automático a compra seria enviada."
            : $"A compra de {compra.Nome} foi segurada: sem conexão, pausado ou na Torre.";
    }

    private void AcompanharPendente(CompraRegistrada p, long agora)
    {
        if (agora >= p.Em + LivroCompras.JanelaGastoMs)
        {
            Concluir(p, SituacaoCompra.NaoComprada, "o jogo não confirmou em 24 h");
            return;
        }
        if (agora < (p.SorteioAte ?? p.Em + EsperaCompraMs) || (_historicoEm is long ultimo && agora - ultimo < EsperaHistoricoMs))
            return;
        PedirHistorico(agora);
    }

    private void AdiantarConferencia()
    {
        if (d.Livro.Pendente is not null && _historicoEm is null)
            PedirHistorico(d.Agora());
    }

    private void PedirHistorico(long agora)
    {
        _historicoEm = agora;
        if (Comando.MarketHistoricoCompras(++_seq) is { } comando)
            d.Enviar(comando, OrigemLeitura);
    }

    private void AoHistorico(JsonObject m)
    {
        if (d.Livro.Pendente is not { } p || Json.NumeroFinito(m["seq"]) != _seq || m["linhas"] is not JsonArray linhas)
            return;
        var ilegiveis = 0;
        foreach (var linha in linhas.OfType<JsonObject>().Where(l => Json.Texto(l["tipo"]) == "pokemon"))
        {
            var preco = Json.NumeroFinito(linha["bruto"]);
            var em = Json.NumeroFinito(linha["em"]);
            if ((preco is double b && !PrecoIgual(b, p.Preco)) || em < p.Em - ToleranciaRelogioMs || Json.Texto(linha["moeda"]) is { } moeda && moeda != "gold")
                continue;
            if (preco is null || em is null || LeituraMercado.LerFicha(linha["ficha"]).Ficha is not { } ficha)
            {
                ilegiveis++;
                continue;
            }
            if (ficha.EspecieId == p.EspecieId && ficha.Nivel == p.Nivel)
            {
                Concluir(p, SituacaoCompra.Comprada, "conferida no histórico");
                return;
            }
        }
        if (ilegiveis > 0)
        {
            d.Log.Warn("Histórico de compras fora do formato esperado", Ctx.De(("linhas", ilegiveis)));
            return;
        }
        if (d.Agora() >= (p.SorteioAte ?? p.Em + SorteioMaximoMs))
            Concluir(p, SituacaoCompra.NaoComprada, "não apareceu no histórico");
    }

    private void AoSorteio(JsonObject o)
    {
        if (TextoId(o["id"]) is not { } id || d.Livro.Obter(id) is not { } compra)
            return;
        var agora = d.Agora();
        switch (Json.Texto(o["fase"]))
        {
            case "entrou" when compra.Situacao == SituacaoCompra.Pendente && Json.NumeroFinito(o["sorteioAte"]) is double ate:
                d.Livro.Atualizar(compra with { SorteioAte = (long)Math.Clamp(ate, agora, agora + SorteioMaximoMs) + FolgaSorteioMs });
                break;
            case "fim" when Json.Booleano(o["ok"]) == true:
                Concluir(compra, SituacaoCompra.Comprada, null);
                break;
            case "fim" when compra.Situacao == SituacaoCompra.Pendente:
                Concluir(compra, SituacaoCompra.NaoComprada, Json.Booleano(o["perdeu"]) == true ? "outro jogador ganhou o sorteio" : Json.Texto(o["msg"]) ?? "o jogo recusou");
                break;
        }
    }

    private void AoComprado(JsonObject o)
    {
        if (TextoId(o["id"]) is { } id && d.Livro.Obter(id) is { } compra)
            Concluir(compra, SituacaoCompra.Comprada, null);
        else
            AdiantarConferencia();
    }

    private void Concluir(CompraRegistrada compra, SituacaoCompra situacao, string? motivo)
    {
        if (compra.Situacao == situacao || compra.Situacao == SituacaoCompra.Comprada)
            return;
        d.Livro.Atualizar(compra with { Situacao = situacao, Motivo = motivo });
        _historicoEm = null;
        _mensagem = situacao == SituacaoCompra.Comprada
            ? $"Comprado: {compra.Nome} por {Formatar.Curto(compra.Preco)}."
            : $"{compra.Nome} não foi comprado: {TextoMotivo(motivo)}.";
        d.Log.Info("Compra do Mercado concluída", Ctx.De(("anuncio", compra.Id), ("situacao", situacao.ToString()), ("motivo", motivo)));
    }

    private static string TextoMotivo(string? motivo) => motivo switch
    {
        "market.sorteioPerdeu" => "outro jogador ganhou o sorteio",
        "market.sorteioSemCoins" => "Coins insuficientes",
        { } m when !m.StartsWith("market.", StringComparison.Ordinal) => m,
        _ => "o jogo recusou",
    };

    private string Texto()
    {
        if (d.Livro.Ilegivel)
            return Bloqueio()!;
        if (_pediu2fa)
            return Texto2fa;
        if (d.Livro.Pendente is { } p)
            return _historicoEm is null
                ? $"Comprando {p.Nome} por {Formatar.Curto(p.Preco)}: esperando o sorteio."
                : $"Sem resposta da compra de {p.Nome} por {Formatar.Curto(p.Preco)}: conferindo no histórico do jogo. Novas compras esperam.";
        if (_conferindo is { } c)
            return $"Conferindo o anúncio de {c.Ficha.Nome}.";
        var prefs = d.Prefs();
        if (!prefs.CompraAutomatica)
            return "Compra automática desligada.";
        if (ColecaoCheia() is { } cheia)
            return $"{cheia}. A compra automática volta quando abrir vaga.";
        var faltam = new List<string>();
        if (prefs.PrecoMaxCompra is null)
            faltam.Add("preço máximo por compra");
        if (prefs.GastoMaxDia is null)
            faltam.Add("gasto máximo por dia");
        if (prefs.ReservaGold is null)
            faltam.Add("reserva de Coins");
        return faltam.Count > 0
            ? $"Nada será comprado até você preencher: {string.Join(", ", faltam)}."
            : $"Gasto nas últimas 24 h: {Formatar.Curto(d.Livro.Gasto(d.Agora()))} de {Formatar.Curto(prefs.GastoMaxDia)}.";
    }

    private static bool PrecoIgual(double a, double b) => Math.Abs(a - b) < 0.5;

    private static string? TextoId(JsonNode? no) =>
        Json.NumeroFinito(no) is double n && Json.Inteiro(n) ? n.ToString("F0", CultureInfo.InvariantCulture) : Json.Texto(no);
}
