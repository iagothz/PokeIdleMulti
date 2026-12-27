using System.Text.Json;
using System.Text.Json.Serialization;

namespace PokeIdleDeck.Painel.Dominio.Sessao;

public sealed record DropSessao(string? Nome, int Qtd);

public sealed record PokemonDaSessao(string Id, double? SpeciesId = null, double? Level = null, double? LevelFinal = null);

public sealed record SazonalDaSessao([property: JsonIgnore(Condition = JsonIgnoreCondition.Never)] string? Tipo, bool Escudo);

public sealed record BonusDaSessao(double XpTreinador, double XpPokemon, double LootPct, IReadOnlyList<string> Ativos);

public sealed class FichaCombate
{
    public string Id { get; set; } = "";
    public double? SpeciesId { get; set; }
    public double? Level { get; set; }
    public Dictionary<string, double>? Ivs { get; set; }
    public double? Quality { get; set; }
    public double? Potencia { get; set; }
    public bool? Shiny { get; set; }
    public Dictionary<string, double>? Refino { get; set; }
    public Dictionary<string, double>? Stats { get; set; }
    public double? MaxHp { get; set; }
    public string? TmElemental { get; set; }
    public bool? TmFisico { get; set; }
    public bool? TmAoe { get; set; }
}

public sealed record Trecho(
    long Inicio,
    long Fim,
    string? PokemonId,
    double? Level,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] Talvez<string?> TipoSazonal,
    long MsAtivo,
    int Abates,
    int GolpesDados,
    double DanoCausado,
    double XpPokemon,
    double Gold,
    int Desmaios,
    Fases Fases);

public sealed record AbateRegistrado(long T, double? Lv, int G, double D, long L, double Xp, double O);

public sealed record ConsumoRegistrado(long T, string K, long? Id = null, bool? Shiny = null, double? Sp = null, double? Lv = null, double? Q = null, double? V = null);

public sealed class Sessao
{
    public const int VersaoSessao = 5;

    public string Id { get; set; } = "";
    public int SchemaVersion { get; set; } = VersaoSessao;
    public string HuntSlug { get; set; } = "";
    public string HuntNome { get; set; } = "";
    public long Inicio { get; set; }
    public long Fim { get; set; }
    public long MsAtivo { get; set; }
    public double XpTreinador { get; set; }
    public double XpPokemon { get; set; }
    public double Gold { get; set; }
    public int Abates { get; set; }
    public int Capturas { get; set; }
    public int ShiniesVistos { get; set; }
    public int Shinies { get; set; }
    public Dictionary<string, int> Bolas { get; set; } = new();
    public Dictionary<string, int> Pocoes { get; set; } = new();
    public Dictionary<string, int> Revives { get; set; } = new();
    public Dictionary<string, int> Tokens { get; set; } = new();
    public Dictionary<string, DropSessao> Drops { get; set; } = new();
    public Dictionary<string, int> Spawns { get; set; } = new();
    public int GolpesRecebidos { get; set; }
    public int GolpesSuperEfetivos { get; set; }
    public double DanoRecebido { get; set; }
    public int Desmaios { get; set; }
    public double XpPerdido { get; set; }
    public int Fugas { get; set; }
    public double VendasAuto { get; set; }
    public int GolpesDados { get; set; }
    public double DanoCausado { get; set; }
    public Fases Fases { get; set; } = Fases.Zeradas;
    public PokemonDaSessao? Pokemon { get; set; }
    public SazonalDaSessao? Sazonal { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public Talvez<Raridade?> Bicicleta { get; set; }

    public BonusDaSessao? Bonus { get; set; }
    public FichaCombate? Ficha { get; set; }
    public List<Trecho> Trechos { get; set; } = new();
    public List<AbateRegistrado> AbatesDetalhe { get; set; } = new();
    public List<ConsumoRegistrado> Consumo { get; set; } = new();
    public bool Aberta { get; set; }

    [JsonExtensionData]
    public Dictionary<string, JsonElement>? Extras { get; set; }

    public static Sessao NovaSessao(string slug, string nome, long inicio) => new()
    {
        Id = $"{slug}-{inicio}",
        HuntSlug = slug,
        HuntNome = nome,
        Inicio = inicio,
        Fim = inicio,
        Aberta = true,
    };

    public static Sessao Normalizar(Sessao s)
    {
        s.SchemaVersion = VersaoSessao;
        s.HuntNome ??= s.HuntSlug;
        s.Bolas ??= new();
        s.Pocoes ??= new();
        s.Revives ??= new();
        s.Tokens ??= new();
        s.Drops ??= new();
        s.Spawns ??= new();
        s.Fases ??= Fases.Zeradas;
        s.Trechos ??= new();
        s.AbatesDetalhe ??= new();
        s.Consumo ??= new();
        return s;
    }

    public Sessao CopiaRasa() => (Sessao)MemberwiseClone();
}
