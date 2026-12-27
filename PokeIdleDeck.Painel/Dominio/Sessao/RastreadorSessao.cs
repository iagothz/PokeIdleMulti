using System.Text.Json.Nodes;
using PokeIdleDeck.Painel.Registro;

namespace PokeIdleDeck.Painel.Dominio.Sessao;

public sealed record OpcoesRastreador(long PausaMaximaMs, long SessaoMinimaMs, Func<long> Agora, Action<Sessao> AoSalvar, Func<string, string?> NomeDaHunt);

public sealed class RastreadorSessao(OpcoesRastreador opcoes, ILogPainel log)
{
    public const double EfSuperEfetivo = 2;
    private const int MaxChaves = 256;
    private const long TokenPadrao = 70000;
    private static readonly HashSet<string> EventosDeCombate = ["spawn", "morte", "bossMorto", "bola", "capturado", "cura", "revive"];

    private readonly MedidorFases _medidor = new(opcoes.PausaMaximaMs);
    private readonly ContadorAbate _contadorAbate = new();
    private Sessao? _atual;
    private long? _ultimoEventoEm;
    private TrechoAberto? _trecho;

    public Sessao? SessaoAtual => _atual;

    public int EventosInvalidos { get; private set; }

    public void DefinirHunt(string? slug, string? nome = null, long? em = null)
    {
        if (slug == _atual?.HuntSlug)
            return;
        var momento = em ?? opcoes.Agora();
        Encerrar("troca de hunt", momento);
        if (string.IsNullOrEmpty(slug))
            return;
        Iniciar(slug, nome ?? opcoes.NomeDaHunt(slug) ?? slug, momento, IdentidadeTrecho.Vazia);
    }

    public void ProcessarEventos(IReadOnlyList<JsonNode?> brutos, long em)
    {
        foreach (var bruto in brutos)
        {
            switch (Eventos.Ler(bruto))
            {
                case LerResultado.Invalido:
                    EventosInvalidos++;
                    if (EventosInvalidos == 1 || EventosInvalidos % 100 == 0)
                        log.Warn("Evento de batalha com formato inesperado", Ctx(("total", EventosInvalidos)));
                    break;
                case LerResultado.Lido { Evento: EventoHunt h }:
                    DefinirHunt(h.Slug, h.Nome, em);
                    break;
                case LerResultado.Lido { Evento: var ev } when _atual is { } s:
                    if (EventosDeCombate.Contains(ev.K))
                        RegistrarAtividade(s, em);
                    Contar(s, ev);
                    Detalhar(s, ev, em);
                    _medidor.Registrar(ParaFase(ev), em);
                    s.Fases = _medidor.Resultado();
                    break;
            }
        }
    }

    public Sessao? SessaoAoVivo(long agora)
    {
        if (_atual is not { } s)
            return null;
        var pendente = _ultimoEventoEm is long u && agora > u ? Math.Min(agora - u, opcoes.PausaMaximaMs) : 0;
        var aoVivo = s.CopiaRasa();
        aoVivo.MsAtivo = s.MsAtivo + pendente;
        aoVivo.Fases = _medidor.Previa(agora);
        aoVivo.Trechos = TrechosCom(aoVivo, Math.Max(agora, UltimoMomento));
        return aoVivo;
    }

    public void RegistrarSazonal(SazonalDaSessao z)
    {
        if (_atual is not { } s)
            return;
        if (s.Sazonal is null)
        {
            s.Sazonal = z;
            _trecho?.Identificar(new IdentidadeTrecho(TipoSazonal: Talvez<string?>.De(z.Tipo)));
            return;
        }

        if (s.Sazonal == z)
            return;
        log.Info("Dia sazonal mudou; sessão dividida", Ctx(("de", s.Sazonal.Tipo), ("para", z.Tipo)));
        Dividir("troca do dia sazonal", new IdentidadeTrecho(TipoSazonal: Talvez<string?>.De(z.Tipo)), nova => nova.Sazonal = z);
    }

    public void RegistrarBicicleta(Raridade? b)
    {
        if (_atual is not { } s)
            return;
        if (!s.Bicicleta.Definido)
        {
            s.Bicicleta = Talvez<Raridade?>.De(b);
            return;
        }

        if (s.Bicicleta.Valor == b)
            return;
        log.Info("Bike mudou; sessão dividida", Ctx(("de", s.Bicicleta.Valor?.ToString()), ("para", b?.ToString())));
        Dividir("troca de bike", IdentidadeTrecho.Vazia, nova => nova.Bicicleta = Talvez<Raridade?>.De(b));
    }

    public void RegistrarBonus(BonusDaSessao b)
    {
        if (_atual is not { } s)
            return;
        var copia = b with { Ativos = b.Ativos.ToList() };
        if (s.Bonus is null)
        {
            s.Bonus = copia;
            return;
        }

        if (MesmoBonus(s.Bonus, b))
            return;
        log.Info("Bônus mudaram; sessão dividida", Ctx(("de", s.Bonus.XpTreinador), ("para", b.XpTreinador)));
        Dividir("troca de bônus", IdentidadeTrecho.Vazia, nova => nova.Bonus = copia);
    }

    public void RegistrarPokemon(PokemonDaSessao p)
    {
        if (_atual is not { } s)
            return;
        var identidade = new IdentidadeTrecho(p.Id, p.Level);
        if (_trecho?.Muda(identidade) == true)
            VirarTrecho(s, identidade);
        else
            _trecho?.Identificar(identidade);
        if (s.Pokemon is null)
        {
            s.Pokemon = p;
            return;
        }

        if (s.Pokemon.Id == p.Id && p.Level is double l && l != s.Pokemon.Level)
            s.Pokemon = s.Pokemon with { LevelFinal = l };
    }

    public void RegistrarFicha(FichaCombate f)
    {
        if (_atual is not { } s || s.Ficha is not null || s.Pokemon?.Id != f.Id)
            return;
        s.Ficha = JsonSessao.Clonar(f);
    }

    public void Checkpoint()
    {
        if (_atual is not { } s || s.MsAtivo < opcoes.SessaoMinimaMs)
            return;
        var copia = s.CopiaRasa();
        copia.Trechos = TrechosCom(s, UltimoMomento);
        copia.Aberta = true;
        Salvar(copia);
    }

    public void Encerrar(string motivo, long? em = null)
    {
        if (_atual is not { } s)
            return;
        var momento = em ?? opcoes.Agora();
        var limite = Math.Min(momento, s.Fim + opcoes.PausaMaximaMs);
        _medidor.Fechar(limite);
        s.Fases = _medidor.Resultado();
        s.Trechos = TrechosCom(s, s.Fim);
        _trecho = null;
        _atual = null;
        _ultimoEventoEm = null;
        s.Fim = Math.Max(s.Fim, limite);
        if (s.MsAtivo < opcoes.SessaoMinimaMs)
        {
            log.Info("Sessão curta descartada", Ctx(("hunt", s.HuntSlug), ("msAtivo", s.MsAtivo), ("motivo", motivo)));
            return;
        }

        s.Aberta = false;
        Salvar(s);
        log.Info("Sessão encerrada", Ctx(("hunt", s.HuntSlug), ("msAtivo", s.MsAtivo), ("abates", s.Abates), ("motivo", motivo)));
    }

    private long UltimoMomento => _ultimoEventoEm ?? _atual?.Inicio ?? opcoes.Agora();

    private void Iniciar(string slug, string nome, long em, IdentidadeTrecho identidade)
    {
        _atual = Sessao.NovaSessao(slug, nome, em);
        _ultimoEventoEm = null;
        _medidor.Reiniciar();
        _contadorAbate.Reiniciar();
        _trecho = new TrechoAberto(em, _atual, identidade);
        log.Info("Sessão iniciada", Ctx(("hunt", slug)));
    }

    private List<Trecho> TrechosCom(Sessao s, long fim) =>
        _trecho is null ? s.Trechos : [.. s.Trechos, _trecho.Fechar(fim, s)];

    private void VirarTrecho(Sessao s, IdentidadeTrecho identidade)
    {
        if (_trecho is null)
            return;
        var fim = UltimoMomento;
        var fechado = _trecho.Fechar(fim, s);
        s.Trechos.Add(fechado);
        log.Info("Nível do pokémon mudou", Ctx(
            ("pokemonId", identidade.PokemonId),
            ("de", fechado.Level),
            ("para", identidade.Level),
            ("abates", fechado.Abates),
            ("golpesPorAbate", fechado.Abates > 0 ? (double)fechado.GolpesDados / fechado.Abates : null),
            ("msAtivo", fechado.MsAtivo)));
        var nova = s.Sazonal is { } z ? identidade.SobrepostaPor(new IdentidadeTrecho(TipoSazonal: Talvez<string?>.De(z.Tipo))) : identidade;
        _trecho = new TrechoAberto(fim, s, nova);
    }

    private void Dividir(string motivo, IdentidadeTrecho identidadeNova, Action<Sessao> ajustar)
    {
        if (_atual is not { } s)
            return;
        var em = UltimoMomento;
        var identidade = (_trecho?.Identidade ?? IdentidadeTrecho.Vazia).SobrepostaPor(identidadeNova);
        var (pokemon, sazonal, bicicleta, bonus) = (s.Pokemon, s.Sazonal, s.Bicicleta, s.Bonus);
        Encerrar(motivo, em);
        Iniciar(s.HuntSlug, s.HuntNome, em, identidade);
        if (_atual is not { } nova)
            return;
        nova.Sazonal = sazonal;
        nova.Bicicleta = bicicleta;
        nova.Bonus = bonus is null ? null : bonus with { Ativos = bonus.Ativos.ToList() };
        ajustar(nova);
        if (pokemon is null)
            return;
        nova.Pokemon = new PokemonDaSessao(pokemon.Id, pokemon.SpeciesId, identidade.Level ?? pokemon.LevelFinal ?? pokemon.Level);
    }

    private void RegistrarAtividade(Sessao s, long em)
    {
        if (_ultimoEventoEm is long u && em > u)
            s.MsAtivo += Math.Min(em - u, opcoes.PausaMaximaMs);
        _ultimoEventoEm = Math.Max(em, _ultimoEventoEm ?? em);
        s.Fim = Math.Max(s.Fim, em);
    }

    private void Contar(Sessao s, Evento ev)
    {
        switch (ev)
        {
            case EventoSpawn e:
                Somar(s.Spawns, Esquemas.IdPositivo(e.SpeciesId));
                break;
            case EventoMorte e:
                if (e.Quem == "jogador")
                    s.Desmaios++;
                if (e.Quem != "selvagem")
                    break;
                s.Abates++;
                s.XpTreinador += e.XpTreinador ?? e.Xp ?? 0;
                s.XpPokemon += e.XpPokemon ?? e.Xp ?? 0;
                s.Gold += e.Ouro ?? 0;
                SomarDrops(s, e.Drops);
                break;
            case EventoBossMorto e:
                s.XpTreinador += e.XpTreinador ?? e.Xp ?? 0;
                s.XpPokemon += e.XpPokemon ?? e.Xp ?? 0;
                s.Gold += e.Valor ?? 0;
                SomarDrops(s, e.Drops);
                break;
            case EventoBola e:
                if (e.Shiny == true)
                    s.ShiniesVistos++;
                Somar(s.Bolas, Esquemas.IdPositivo(e.BallId));
                break;
            case EventoCapturado e:
                s.Capturas++;
                if (e.Pokemon?.Shiny == true)
                    s.Shinies++;
                s.VendasAuto += Math.Max(0, e.VendidoAuto ?? 0);
                break;
            case EventoCura e:
                Somar(s.Pocoes, Esquemas.IdPositivo(e.ItemId));
                break;
            case EventoRevive e:
                Somar(s.Revives, Esquemas.IdPositivo(e.ItemId));
                break;
            case EventoXpPerdido e:
                s.XpPerdido += Math.Max(0, e.Qtd ?? 0);
                break;
            case EventoFugiu:
                s.Fugas++;
                break;
            case EventoBossEntrou e:
                var id = e.Entrada is null ? TokenPadrao : e.Entrada.ItemId is { } i ? Esquemas.IdPositivo(i) : TokenPadrao;
                Somar(s.Tokens, id, e.Entrada?.Qtd ?? 1);
                break;
            case EventoAtaque e when e.Por == "jogador":
                s.GolpesDados++;
                s.DanoCausado += Math.Max(0, e.Dano ?? 0);
                break;
            case EventoAtaque e:
                s.GolpesRecebidos++;
                s.DanoRecebido += Math.Max(0, e.Dano ?? 0);
                if ((e.Ef ?? 0) >= EfSuperEfetivo)
                    s.GolpesSuperEfetivos++;
                break;
        }
    }

    private void Detalhar(Sessao s, Evento ev, long em)
    {
        switch (ev)
        {
            case EventoAtaque { Por: "jogador" } e:
                _contadorAbate.Golpe(Math.Max(0, e.Dano ?? 0), em);
                break;
            case EventoMorte { Quem: "jogador" }:
                TrechoAberto.AnexarLimitado(s.Consumo, new ConsumoRegistrado(em, "desmaio"));
                break;
            case EventoMorte { Quem: "selvagem" } e:
                TrechoAberto.AnexarLimitado(s.AbatesDetalhe, _contadorAbate.Abate(em, e.XpPokemon ?? e.Xp ?? 0, e.Ouro ?? 0, _trecho?.Identidade.Level));
                break;
            case EventoCura e:
                Consumir(s, "pocao", em, Esquemas.IdPositivo(e.ItemId));
                break;
            case EventoRevive e:
                Consumir(s, "revive", em, Esquemas.IdPositivo(e.ItemId));
                break;
            case EventoBola e:
                Consumir(s, "bola", em, Esquemas.IdPositivo(e.BallId));
                break;
            case EventoCapturado e:
                TrechoAberto.AnexarLimitado(s.Consumo, Captura(em, e.Pokemon, e.VendidoAuto));
                break;
        }
    }

    private static void Consumir(Sessao s, string k, long em, long? id)
    {
        if (id is long i)
            TrechoAberto.AnexarLimitado(s.Consumo, new ConsumoRegistrado(em, k, i));
    }

    private static ConsumoRegistrado Captura(long t, PokemonCapturado? pk, double? vendido) =>
        new(t, "captura", null, pk?.Shiny == true ? true : null, Positivo(pk?.SpeciesId), Positivo(pk?.Level), Positivo(pk?.Quality), Positivo(vendido));

    private static double? Positivo(double? v) => v is double d && double.IsFinite(d) && d > 0 ? d : null;

    private static void Somar(Dictionary<string, int> mapa, long? id, double qtd = 1)
    {
        if (id is not long i || !Json.Inteiro(qtd) || qtd < 1 || qtd > 1000)
            return;
        var chave = i.ToString(System.Globalization.CultureInfo.InvariantCulture);
        if (!mapa.ContainsKey(chave) && mapa.Count >= MaxChaves)
            return;
        mapa[chave] = mapa.GetValueOrDefault(chave) + (int)qtd;
    }

    private static void SomarDrops(Sessao s, IReadOnlyList<DropEvento> drops)
    {
        foreach (var d in drops)
        {
            var id = Esquemas.IdPositivo(d.ItemId);
            var chave = id is long i ? i.ToString(System.Globalization.CultureInfo.InvariantCulture) : !string.IsNullOrEmpty(d.Nome) ? "nome:" + d.Nome : null;
            if (chave is null || (!s.Drops.ContainsKey(chave) && s.Drops.Count >= MaxChaves))
                continue;
            var atual = s.Drops.GetValueOrDefault(chave) ?? new DropSessao(string.IsNullOrEmpty(d.Nome) ? null : d.Nome, 0);
            s.Drops[chave] = atual with { Qtd = atual.Qtd + (int)Math.Max(1, Math.Floor(d.Qtd ?? 1)) };
        }
    }

    private static EventoDeFase ParaFase(Evento ev) => ev switch
    {
        EventoAtaque a => new EventoDeFase(ev.K, Por: a.Por),
        EventoMorte m => new EventoDeFase(ev.K, Quem: m.Quem),
        _ => new EventoDeFase(ev.K),
    };

    private static bool MesmoBonus(BonusDaSessao a, BonusDaSessao b) =>
        Math.Abs(a.XpTreinador - b.XpTreinador) < 1e-9 && Math.Abs(a.XpPokemon - b.XpPokemon) < 1e-9 && Math.Abs(a.LootPct - b.LootPct) < 1e-9;

    private void Salvar(Sessao s)
    {
        try
        {
            opcoes.AoSalvar(JsonSessao.Clonar(s));
        }
        catch (Exception erro)
        {
            log.Error("Falha ao salvar sessão", Ctx(("erro", erro.Message)), erro);
        }
    }

    private static Dictionary<string, object?> Ctx(params (string Chave, object? Valor)[] itens) => itens.ToDictionary(i => i.Chave, i => i.Valor);
}
