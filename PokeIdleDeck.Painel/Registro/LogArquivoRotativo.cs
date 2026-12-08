using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace PokeIdleDeck.Painel.Registro;

public sealed class LogArquivoRotativo : ILogPainel, IDisposable
{
    private const string Nome = "painel";
    private readonly string _pasta;
    private readonly NivelLog _minimo;
    private readonly long _maxBytes;
    private readonly int _maxSegmentos;
    private readonly object _trava = new();
    private readonly Func<DateTimeOffset> _agora;

    public LogArquivoRotativo(string pasta, NivelLog minimo, long maxBytesPorSegmento = 5_242_880, int maxSegmentos = 3, Func<DateTimeOffset>? agora = null)
    {
        _pasta = pasta;
        _minimo = minimo;
        _maxBytes = maxBytesPorSegmento;
        _maxSegmentos = Math.Max(1, maxSegmentos);
        _agora = agora ?? (() => DateTimeOffset.Now);
    }

    public ILogPainel ComModulo(string modulo) => new LogComModulo(this, modulo);

    public void Registrar(NivelLog nivel, string modulo, string mensagem, IReadOnlyDictionary<string, object?>? contexto = null, Exception? erro = null)
    {
        if (nivel < _minimo)
            return;
        try
        {
            var linha = Montar(nivel, modulo, mensagem, contexto, erro) + Environment.NewLine;
            lock (_trava)
            {
                Directory.CreateDirectory(_pasta);
                var atual = Caminho(0);
                if (File.Exists(atual) && new FileInfo(atual).Length + Encoding.UTF8.GetByteCount(linha) > _maxBytes)
                    Rotacionar();
                File.AppendAllText(atual, linha, Encoding.UTF8);
            }
        }
        catch (Exception e)
        {
            Trace.WriteLine("painel: falha ao gravar o log: " + e.Message);
        }
    }

    public void Dispose()
    {
    }

    private string Caminho(int segmento) => Path.Combine(_pasta, segmento == 0 ? Nome + ".log" : $"{Nome}.{segmento}.log");

    private void Rotacionar()
    {
        var ultimo = Caminho(_maxSegmentos - 1);
        if (File.Exists(ultimo))
            File.Delete(ultimo);
        for (var i = _maxSegmentos - 2; i >= 0; i--)
            if (File.Exists(Caminho(i)))
                File.Move(Caminho(i), Caminho(i + 1));
    }

    private string Montar(NivelLog nivel, string modulo, string mensagem, IReadOnlyDictionary<string, object?>? contexto, Exception? erro)
    {
        var o = new JsonObject
        {
            ["em"] = _agora().ToString("yyyy-MM-ddTHH:mm:ss.fffzzz", CultureInfo.InvariantCulture),
            ["nivel"] = nivel.ToString().ToUpperInvariant(),
            ["modulo"] = modulo,
            ["msg"] = mensagem,
        };
        if (contexto is { Count: > 0 })
            o["ctx"] = Sensiveis.Remover(JsonSerializer.SerializeToNode(contexto));
        if (erro is not null)
            o["erro"] = erro.ToString();
        return o.ToJsonString(new JsonSerializerOptions { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
    }
}
