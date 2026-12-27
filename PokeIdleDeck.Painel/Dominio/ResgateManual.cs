using System.Globalization;
using System.Text.Json;

namespace PokeIdleDeck.Painel.Dominio;

public sealed class TravaCanais
{
    private readonly object _guarda = new();
    private readonly HashSet<string> _presos = new(StringComparer.OrdinalIgnoreCase);

    public IDisposable? Tentar(string canal)
    {
        lock (_guarda)
            return _presos.Add(canal) ? new Soltura(this, canal) : null;
    }

    public bool Presa(string canal)
    {
        lock (_guarda)
            return _presos.Contains(canal);
    }

    private sealed class Soltura(TravaCanais trava, string canal) : IDisposable
    {
        private bool _solta;

        public void Dispose()
        {
            lock (trava._guarda)
            {
                if (_solta)
                    return;
                _solta = true;
                trava._presos.Remove(canal);
            }
        }
    }
}

public enum DesfechoResgate
{
    Resgatado,
    Mudou,
    Recusado,
    NaoFeito,
    Incerto,
}

public static class ResgateManual
{
    private static readonly CultureInfo Pt = CultureInfo.GetCultureInfo("pt-BR");

    public static string Nome(BonusLive bonus) => bonus switch
    {
        BonusLive.Captura => "Captura",
        BonusLive.Shiny => "Shiny",
        _ => "XP",
    };

    public static string Numero(int valor) => valor.ToString("N0", Pt);

    public static string? ImpedimentoDaConta(SiteLive site, BonusLive? bonus, bool? vinculado, string? parado)
    {
        if (bonus is null)
            return $"Escolha o bônus da {site} em \"Resgate automático\" antes de resgatar.";
        if (vinculado == false)
            return $"A {site} não está vinculada no jogo nesta conta: os pontos voltariam. Vincule em \"Bônus das lives\" no jogo.";
        return parado is null ? null : $"O resgate desta conta está parado: {parado}.";
    }

    public static string? ImpedimentoDoSaldo(SaldoCanal saldo)
    {
        if (saldo.Pontos is not int pontos)
            return $"Não consegui ler o saldo ({saldo.Problema ?? LeituraLives.RespostaEstranha}). Nada foi resgatado.";
        if (saldo.Oferta is OfertaBonus.SemEste or OfertaBonus.SemPokeIdle)
            return "Este canal não tem o bônus escolhido agora.";
        if (saldo is not { Custo: int custo and > 0, Titulo: not null })
            return $"Não consegui ler o preço do bônus ({saldo.Problema ?? LeituraLives.RespostaEstranha}). Nada foi resgatado.";
        if (saldo.Pausado)
            return "O bônus está pausado no canal agora.";
        return pontos < custo ? $"Faltam {Numero(custo - pontos)} pontos para o bônus de {Numero(custo)}." : null;
    }

    public static string Confirmacao(string conta, SiteLive site, string canal, BonusLive bonus, SaldoCanal saldo, bool? vinculado)
    {
        var custo = saldo.Custo ?? 0;
        var pontos = saldo.Pontos ?? 0;
        var horas = saldo.Horas is int h ? $"{h} h" : "duração não informada pelo canal";
        var texto = $"Resgatar o bônus de {Nome(bonus)} ({horas}) em {canal} na {site}, com a conta {conta}?\n\n" +
                    $"Gasta {Numero(custo)} dos {Numero(pontos)} pontos e sobram {Numero(pontos - custo)}. O resgate não tem volta.";
        return vinculado is null
            ? texto + $"\n\nO jogo ainda não informou se a {site} está vinculada nesta conta. Sem o vínculo, os pontos voltam e o bônus não vale."
            : texto;
    }

    public static DesfechoResgate Desfecho(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var raiz = doc.RootElement;
            if (raiz.ValueKind != JsonValueKind.Object)
                return DesfechoResgate.Incerto;
            if (Verdadeiro(raiz, "redeemed"))
                return DesfechoResgate.Resgatado;
            if (Verdadeiro(raiz, "changed"))
                return DesfechoResgate.Mudou;
            if (Verdadeiro(raiz, "unsure"))
                return DesfechoResgate.Incerto;
            if (raiz.TryGetProperty("status", out var status) && status.TryGetInt32(out var codigo))
                return codigo >= 500 ? DesfechoResgate.Incerto : DesfechoResgate.Recusado;
            if (raiz.TryGetProperty("refused", out var recusa))
                return recusa.GetString() is { } motivo && !motivo.StartsWith("sem resposta", StringComparison.Ordinal) && !motivo.StartsWith("erro 5", StringComparison.Ordinal)
                    ? DesfechoResgate.Recusado
                    : DesfechoResgate.Incerto;
            return raiz.TryGetProperty("error", out var erro) && erro.GetString()?.StartsWith("sem resposta", StringComparison.Ordinal) == true
                ? DesfechoResgate.Incerto
                : DesfechoResgate.NaoFeito;
        }
        catch (Exception erro) when (erro is JsonException or InvalidOperationException)
        {
            return DesfechoResgate.Incerto;
        }
    }

    public static string Motivo(string json)
    {
        if (json.Length == 0)
            return "a página do canal não respondeu";
        try
        {
            using var doc = JsonDocument.Parse(json);
            var raiz = doc.RootElement;
            if (raiz.ValueKind != JsonValueKind.Object)
                return LeituraLives.RespostaEstranha;
            foreach (var nome in new[] { "refused", "error" })
                if (raiz.TryGetProperty(nome, out var valor) && valor.ValueKind == JsonValueKind.String && LeituraLives.Texto(valor.GetString(), 120) is { } texto)
                    return texto;
            return raiz.TryGetProperty("status", out var status) && status.TryGetInt32(out var codigo) ? $"erro {codigo}" : "o site não disse o motivo";
        }
        catch (Exception erro) when (erro is JsonException or InvalidOperationException)
        {
            return LeituraLives.RespostaEstranha;
        }
    }

    private static bool Verdadeiro(JsonElement raiz, string nome) => raiz.TryGetProperty(nome, out var valor) && valor.ValueKind == JsonValueKind.True;
}
