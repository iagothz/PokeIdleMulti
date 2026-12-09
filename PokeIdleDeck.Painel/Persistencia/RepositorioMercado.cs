using System.Globalization;
using System.Text.Json;
using PokeIdleDeck.Painel.Dominio;
using PokeIdleDeck.Painel.Registro;

namespace PokeIdleDeck.Painel.Persistencia;

public sealed record RegistroAnuncio : AnuncioMercado
{
    public RegistroAnuncio()
    {
    }

    public RegistroAnuncio(AnuncioMercado anuncio)
        : base(anuncio)
    {
    }

    public long PrimeiraVez { get; init; }

    public long UltimaVez { get; init; }

    public int Faltas { get; init; }

    public long? PrimeiraFaltaEm { get; init; }

    public long? SumiuEm { get; init; }
}

public sealed record FiltroAtivos(long Desde, long Agora);

public sealed record FaixaVarredura(double? Min, double? Max);

public class RepositorioMercado(BancoConta banco, ILogPainel log)
{
    public const int RetencaoAnunciosDias = 30;
    public const int RetencaoVendasDias = 60;
    public const int FaltasParaSumir = 2;
    private const long DiaMs = 86_400_000;
    private const string ChaveInicioVarredura = "mercado.inicioUltimaVarredura";

    public BancoConta Banco => banco;

    public void GravarAnuncios(IReadOnlyList<AnuncioMercado> anuncios) =>
        banco.EmTransacao(() =>
        {
            foreach (var a in anuncios)
            {
                var antigo = LerAnuncios("SELECT id, json FROM anunciosMercado WHERE id = $id;", ("$id", a.Id)).FirstOrDefault();
                Salvar(new RegistroAnuncio(a)
                {
                    PrimeiraVez = antigo?.PrimeiraVez ?? a.VistoEm,
                    UltimaVez = a.VistoEm,
                    Faltas = 0,
                    PrimeiraFaltaEm = null,
                    SumiuEm = null,
                });
            }
            return anuncios.Count;
        });

    public int GravarVendas(IReadOnlyList<VendaMercado> vendas) =>
        banco.EmTransacao(() =>
        {
            var novas = 0;
            foreach (var v in vendas)
            {
                novas += banco.Executar(
                    "INSERT INTO vendasMercado (chave, em, especieId, json) VALUES ($chave, $em, $especie, $json) ON CONFLICT(chave) DO NOTHING;",
                    ("$chave", v.Chave),
                    ("$em", v.Em),
                    ("$especie", v.EspecieId),
                    ("$json", JsonSerializer.Serialize(v, JsonMercado.Opcoes)));
            }
            return novas;
        });

    public virtual IReadOnlyList<RegistroAnuncio> AnunciosAtivos(FiltroAtivos? filtro = null) =>
        (filtro is null
            ? LerAnuncios("SELECT id, json FROM anunciosMercado WHERE sumiuEm IS NULL ORDER BY id;")
            : LerAnuncios("SELECT id, json FROM anunciosMercado WHERE sumiuEm IS NULL AND ultimaVez >= $desde ORDER BY id;", ("$desde", filtro.Desde)))
            .Where(a => a.SumiuEm is null
                && (filtro is null || (a.UltimaVez >= filtro.Desde && (a.ExpiraEm is not double expira || expira > filtro.Agora))))
            .ToList();

    public void GravarInicioVarredura(long em) => banco.GravarMeta(ChaveInicioVarredura, em.ToString(CultureInfo.InvariantCulture));

    public long? InicioUltimaVarredura()
    {
        var valor = banco.LerMeta(ChaveInicioVarredura);
        if (valor is null)
            return null;
        return double.TryParse(valor, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) && double.IsFinite(d) ? (long)d : null;
    }

    public IReadOnlyList<VendaMercado> VendasDesde(double em)
    {
        var linhas = banco.Ler("SELECT chave, json FROM vendasMercado WHERE em >= $em ORDER BY em, chave;", l => (Chave: l.GetString(0), Json: l.GetString(1)), ("$em", em));
        var vendas = new List<VendaMercado>(linhas.Count);
        foreach (var (chave, json) in linhas)
        {
            if (Desserializar<VendaMercado>(json, chave, "vendasMercado") is { } v)
                vendas.Add(v);
        }
        return vendas;
    }

    public int FecharVarredura(IReadOnlySet<string> vistos, FaixaVarredura faixa, double tetoLido, long em) =>
        banco.EmTransacao(() =>
        {
            var sumidos = 0;
            foreach (var a in LerAnuncios("SELECT id, json FROM anunciosMercado WHERE sumiuEm IS NULL ORDER BY id;"))
            {
                if (a.SumiuEm is not null || vistos.Contains(a.Id))
                    continue;
                if (a.Preco > tetoLido || !DentroDaFaixa(a.Preco, faixa))
                    continue;
                var faltas = a.Faltas + 1;
                var primeiraFaltaEm = a.PrimeiraFaltaEm ?? em;
                var sumiu = faltas >= FaltasParaSumir;
                if (sumiu)
                    sumidos++;
                Salvar(a with { Faltas = faltas, PrimeiraFaltaEm = primeiraFaltaEm, SumiuEm = sumiu ? primeiraFaltaEm : null });
            }
            return sumidos;
        });

    public IReadOnlyList<RegistroAnuncio> SumidosDesde(long em) =>
        LerAnuncios("SELECT id, json FROM anunciosMercado WHERE sumiuEm IS NOT NULL AND sumiuEm >= $em ORDER BY sumiuEm, id;", ("$em", em));

    public void Podar(long agora) =>
        banco.EmTransacao(() =>
            banco.Executar("DELETE FROM anunciosMercado WHERE ultimaVez < $limite;", ("$limite", agora - RetencaoAnunciosDias * DiaMs))
            + banco.Executar("DELETE FROM vendasMercado WHERE em < $limite;", ("$limite", agora - RetencaoVendasDias * DiaMs)));

    private static bool DentroDaFaixa(double preco, FaixaVarredura faixa) =>
        (faixa.Min is not double min || preco >= min) && (faixa.Max is not double max || preco <= max);

    private void Salvar(RegistroAnuncio a) =>
        banco.Executar(
            "INSERT INTO anunciosMercado (id, ultimaVez, sumiuEm, json) VALUES ($id, $ultimaVez, $sumiuEm, $json) " +
            "ON CONFLICT(id) DO UPDATE SET ultimaVez = excluded.ultimaVez, sumiuEm = excluded.sumiuEm, json = excluded.json;",
            ("$id", a.Id),
            ("$ultimaVez", a.UltimaVez),
            ("$sumiuEm", a.SumiuEm),
            ("$json", JsonSerializer.Serialize(a, JsonMercado.Opcoes)));

    private List<RegistroAnuncio> LerAnuncios(string sql, params (string Nome, object? Valor)[] parametros)
    {
        var linhas = banco.Ler(sql, l => (Id: l.GetString(0), Json: l.GetString(1)), parametros);
        var anuncios = new List<RegistroAnuncio>(linhas.Count);
        foreach (var (id, json) in linhas)
        {
            if (Desserializar<RegistroAnuncio>(json, id, "anunciosMercado") is { } a)
                anuncios.Add(a);
        }
        return anuncios;
    }

    private T? Desserializar<T>(string json, string chave, string tabela)
        where T : class
    {
        try
        {
            if (JsonSerializer.Deserialize<T>(json, JsonMercado.Opcoes) is { } valor)
                return valor;
        }
        catch (JsonException e)
        {
            log.Warn("Registro do Mercado ilegível ignorado", new Dictionary<string, object?> { ["tabela"] = tabela, ["chave"] = chave }, e);
            return null;
        }
        log.Warn("Registro do Mercado ilegível ignorado", new Dictionary<string, object?> { ["tabela"] = tabela, ["chave"] = chave });
        return null;
    }
}
