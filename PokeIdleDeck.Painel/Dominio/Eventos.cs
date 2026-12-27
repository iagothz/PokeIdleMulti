using System.Text.Json.Nodes;

namespace PokeIdleDeck.Painel.Dominio;

public abstract record Evento(string K);

public sealed record DropEvento(double? ItemId, string? Nome, double? Qtd);

public sealed record PokemonCapturado(bool? Shiny, double? SpeciesId, double? Level, double? Quality);

public sealed record EntradaBossEvento(IdJogo? ItemId, double? Qtd);

public sealed record EventoHunt(string Slug, string? Nome) : Evento("hunt");

public sealed record EventoSpawn(double SpeciesId, string? Nome, double? Level, IReadOnlyList<string>? Tipos) : Evento("spawn");

public sealed record EventoMorte(string Quem, double? Xp, double? XpTreinador, double? XpPokemon, double? Ouro, IReadOnlyList<DropEvento> Drops) : Evento("morte");

public sealed record EventoBossMorto(double? Xp, double? XpTreinador, double? XpPokemon, double? Valor, IReadOnlyList<DropEvento> Drops) : Evento("bossMorto");

public sealed record EventoBola(IdJogo? BallId, bool? Shiny) : Evento("bola");

public sealed record EventoCapturado(PokemonCapturado? Pokemon, double? VendidoAuto) : Evento("capturado");

public sealed record EventoAtaque(string Por, string? Tipo, double? Dano, double? Ef) : Evento("ataque");

public sealed record EventoBossEntrou(EntradaBossEvento? Entrada) : Evento("bossEntrou");

public sealed record EventoXpPerdido(double? Qtd) : Evento("xpPerdido");

public sealed record EventoFugiu() : Evento("fugiu");

public sealed record EventoCura(IdJogo? ItemId) : Evento("cura");

public sealed record EventoRevive(IdJogo? ItemId) : Evento("revive");

public abstract record LerResultado
{
    public sealed record Lido(Evento Evento) : LerResultado;

    public sealed record Desconhecido : LerResultado;

    public sealed record Invalido : LerResultado;
}

public static class Eventos
{
    private static readonly LerResultado SemTipo = new LerResultado.Desconhecido();
    private static readonly LerResultado Ruim = new LerResultado.Invalido();

    public static LerResultado Ler(JsonNode? bruto)
    {
        if (bruto is JsonArray)
            return SemTipo;
        if (bruto is not JsonObject o)
            return Ruim;
        var evento = Json.Texto(Json.Campo(o, "k")) switch
        {
            "hunt" => Hunt(o),
            "spawn" => Spawn(o),
            "morte" => Morte(o),
            "bossMorto" => new EventoBossMorto(NumeroOuZero(o, "xp"), NumeroOuZero(o, "xpTreinador"), NumeroOuZero(o, "xpPokemon"), NumeroOuZero(o, "valor"), Drops(o)),
            "bola" => new EventoBola(IdJogo.Ler(Json.Campo(o, "ballId")), Json.Booleano(Json.Campo(o, "shiny"))),
            "capturado" => new EventoCapturado(Capturado(Json.Campo(o, "pokemon")), NumeroOuZero(o, "vendidoAuto")),
            "ataque" => new EventoAtaque(Json.Texto(Json.Campo(o, "por")) ?? "", Json.Texto(Json.Campo(o, "tipo")), NumeroOuZero(o, "dano"), NumeroOuZero(o, "ef")),
            "bossEntrou" => new EventoBossEntrou(Entrada(Json.Campo(o, "entrada"))),
            "xpPerdido" => new EventoXpPerdido(NumeroOuZero(o, "qtd")),
            "fugiu" => new EventoFugiu(),
            "cura" => new EventoCura(IdJogo.Ler(Json.Campo(o, "itemId"))),
            "revive" => new EventoRevive(IdJogo.Ler(Json.Campo(o, "itemId"))),
            _ => (Evento?)null,
        };
        if (evento is null)
            return Json.Texto(Json.Campo(o, "k")) is "hunt" or "spawn" or "morte" ? Ruim : SemTipo;
        return new LerResultado.Lido(evento);
    }

    private static EventoHunt? Hunt(JsonObject o) =>
        Json.Texto(Json.Campo(o, "slug")) is { Length: > 0 } slug ? new EventoHunt(slug, Json.Texto(Json.Campo(o, "nome"))) : null;

    private static EventoSpawn? Spawn(JsonObject o)
    {
        var species = Json.CoagirCampo(o, "speciesId");
        if (!double.IsFinite(species))
            return null;
        return new EventoSpawn(species, Json.Texto(Json.Campo(o, "nome")), Esquemas.Opcional(o, "level"), Textos(Json.Campo(o, "tipos")));
    }

    private static EventoMorte? Morte(JsonObject o) =>
        Json.Texto(Json.Campo(o, "quem")) is string quem
            ? new EventoMorte(quem, NumeroOuZero(o, "xp"), NumeroOuZero(o, "xpTreinador"), NumeroOuZero(o, "xpPokemon"), NumeroOuZero(o, "ouro"), Drops(o))
            : null;

    private static double? NumeroOuZero(JsonObject o, string chave)
    {
        if (!Json.Tem(o, chave))
            return null;
        var d = Json.CoagirCampo(o, chave);
        return double.IsFinite(d) ? d : 0;
    }

    private static IReadOnlyList<string>? Textos(JsonNode? no)
    {
        if (no is not JsonArray a)
            return null;
        var lista = new List<string>(a.Count);
        foreach (var item in a)
        {
            if (Json.Texto(item) is not string s)
                return null;
            lista.Add(s);
        }

        return lista;
    }

    private static IReadOnlyList<DropEvento> Drops(JsonObject o)
    {
        if (Json.Campo(o, "drops") is not JsonArray a)
            return [];
        var lista = new List<DropEvento>(a.Count);
        foreach (var item in a)
        {
            if (item is not JsonObject d)
                return [];
            lista.Add(new DropEvento(Esquemas.Opcional(d, "itemId"), Json.Texto(Json.Campo(d, "nome")), Esquemas.Opcional(d, "qtd")));
        }

        return lista;
    }

    private static PokemonCapturado? Capturado(JsonNode? no) =>
        no is JsonObject p
            ? new PokemonCapturado(Json.Booleano(Json.Campo(p, "shiny")), Json.NumeroFinito(Json.Campo(p, "speciesId")), Json.NumeroFinito(Json.Campo(p, "level")), Json.NumeroFinito(Json.Campo(p, "quality")))
            : null;

    private static EntradaBossEvento? Entrada(JsonNode? no) =>
        no is JsonObject e ? new EntradaBossEvento(IdJogo.Ler(Json.Campo(e, "itemId")), Esquemas.Opcional(e, "qtd")) : null;
}
