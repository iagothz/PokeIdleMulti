using System.Security.Cryptography;
using System.Text;
using PokeIdleDeck.Painel.Dominio;
using PokeIdleDeck.Painel.Registro;

namespace PokeIdleMulti;

internal sealed class FotosCanais : IDisposable
{
    private const int MaxBytes = 256 * 1024;
    private const int Lado = 96;
    private static readonly TimeSpan Validade = TimeSpan.FromDays(7);
    private static readonly TimeSpan EsperaDepoisDeFalhar = TimeSpan.FromHours(1);

    private readonly string _pasta;
    private readonly ILogPainel _log;
    private readonly HttpClient _http;
    private readonly SemaphoreSlim _fila = new(2);
    private readonly CancellationTokenSource _fim = new();
    private readonly Dictionary<Uri, Image> _prontas = new();
    private readonly Dictionary<Uri, DateTime> _falhas = new();
    private readonly HashSet<Uri> _baixando = new();

    public FotosCanais(string pasta, ILogPainel log, HttpMessageHandler? rede = null)
    {
        _pasta = pasta;
        _log = log;
        _http = new HttpClient(rede ?? new SocketsHttpHandler { AllowAutoRedirect = false, UseCookies = false }) { Timeout = TimeSpan.FromSeconds(15) };
        ApagarVencidas();
    }

    public event Action? Chegou;

    public Image? Obter(Uri endereco)
    {
        if (_prontas.TryGetValue(endereco, out var pronta))
            return pronta;
        if (_fim.IsCancellationRequested || _baixando.Contains(endereco) || LeituraLives.Foto(endereco.OriginalString) is null
            || (_falhas.TryGetValue(endereco, out var falhou) && DateTime.Now - falhou < EsperaDepoisDeFalhar))
            return null;
        _baixando.Add(endereco);
        _ = CarregarAsync(endereco);
        return null;
    }

    public void Dispose()
    {
        if (_fim.IsCancellationRequested)
            return;
        _fim.Cancel();
        _http.Dispose();
        foreach (var foto in _prontas.Values)
            foto.Dispose();
        _prontas.Clear();
    }

    private async Task CarregarAsync(Uri endereco)
    {
        try
        {
            var foto = await Task.Run(() => LerOuBaixarAsync(endereco, _fim.Token));
            if (_fim.IsCancellationRequested)
            {
                foto.Dispose();
                return;
            }
            _prontas[endereco] = foto;
            Chegou?.Invoke();
        }
        catch (OperationCanceledException) when (_fim.IsCancellationRequested)
        {
            return;
        }
        catch (Exception erro)
        {
            _falhas[endereco] = DateTime.Now;
            _log.Warn("Foto de canal não carregou", new Dictionary<string, object?> { ["host"] = endereco.Host, ["tipo"] = erro.GetType().Name, ["motivo"] = erro.Message });
        }
        finally
        {
            _baixando.Remove(endereco);
        }
    }

    private async Task<Image> LerOuBaixarAsync(Uri endereco, CancellationToken fim)
    {
        await _fila.WaitAsync(fim);
        try
        {
            var arquivo = Path.Combine(_pasta, Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(endereco.AbsoluteUri))) + ".img");
            if (File.Exists(arquivo) && DateTime.UtcNow - File.GetLastWriteTimeUtc(arquivo) < Validade && new FileInfo(arquivo).Length <= MaxBytes)
            {
                try
                {
                    return ImagemWic.Miniatura(await File.ReadAllBytesAsync(arquivo, fim), Lado);
                }
                catch (Exception erro) when (erro is not OperationCanceledException)
                {
                    _log.Warn("Foto guardada não abriu; baixo de novo", new Dictionary<string, object?> { ["host"] = endereco.Host, ["tipo"] = erro.GetType().Name });
                }
            }
            var dados = await BaixarAsync(endereco, fim);
            var foto = ImagemWic.Miniatura(dados, Lado);
            Directory.CreateDirectory(_pasta);
            var parcial = arquivo + ".tmp";
            await File.WriteAllBytesAsync(parcial, dados, fim);
            File.Move(parcial, arquivo, true);
            return foto;
        }
        finally
        {
            _fila.Release();
        }
    }

    private async Task<byte[]> BaixarAsync(Uri endereco, CancellationToken fim)
    {
        using var resposta = await _http.GetAsync(endereco, HttpCompletionOption.ResponseHeadersRead, fim);
        if (!resposta.IsSuccessStatusCode)
            throw new HttpRequestException($"erro {(int)resposta.StatusCode}");
        await using var corpo = await resposta.Content.ReadAsStreamAsync(fim);
        using var dados = new MemoryStream();
        var pedaco = new byte[16 * 1024];
        int lidos;
        while ((lidos = await corpo.ReadAsync(pedaco, fim)) > 0)
        {
            if (dados.Length + lidos > MaxBytes)
                throw new InvalidDataException("foto maior que 256 KB");
            dados.Write(pedaco, 0, lidos);
        }
        return dados.ToArray();
    }

    private void ApagarVencidas()
    {
        try
        {
            if (!Directory.Exists(_pasta))
                return;
            foreach (var arquivo in Directory.GetFiles(_pasta))
                if (DateTime.UtcNow - File.GetLastWriteTimeUtc(arquivo) >= Validade)
                    File.Delete(arquivo);
        }
        catch (Exception erro) when (erro is IOException or UnauthorizedAccessException)
        {
            _log.Warn("Fotos vencidas não foram apagadas", new Dictionary<string, object?> { ["tipo"] = erro.GetType().Name });
        }
    }
}
