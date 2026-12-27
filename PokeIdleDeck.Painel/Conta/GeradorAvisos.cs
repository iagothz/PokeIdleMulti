using PokeIdleDeck.Painel.Apresentacao;
using PokeIdleDeck.Painel.Automacao;
using PokeIdleDeck.Painel.Dominio;
using PokeIdleDeck.Painel.Mercado;

namespace PokeIdleDeck.Painel.Conta;

public enum TipoAviso
{
    Queda,
    Recuou,
    Oportunidade,
    Compra,
    Prey,
    Depot,
    Colecao,
}

public sealed record AvisoDeck(TipoAviso Tipo, string Texto);

public sealed record FotoConta(
    bool Conectada,
    string? Nick,
    string? Recuo,
    IReadOnlyList<string> Oportunidades,
    string? UltimaCompra,
    string? PreySemOpcao,
    string? ChaveCompra = null,
    TetoPokemon? Teto = null)
{
    public static FotoConta De(Instantaneo i)
    {
        var m = i.Modelo;
        var prey = m?.Automacao?.Prey;
        var cartela = prey?.Motivos.ToList().IndexOf(PreyAutomatico.MotivoNenhumServe) ?? -1;
        var compra = m?.Mercado?.Compra?.Compras.FirstOrDefault(c => c.Situacao == SituacaoCompra.Comprada);
        return new FotoConta(
            i.Conectado,
            m?.Nick,
            m?.Automacao?.Aviso,
            m?.Mercado?.Oportunidades.Select(o => o.Anuncio.Id).ToList() ?? [],
            compra is null ? null : $"{compra.Nome} por {Formatar.Curto(compra.Preco)} Coins",
            cartela >= 0 ? $"Cartela {cartela + 1} ({prey!.Dia.Dia}): {PreyAutomatico.MotivoNenhumServe}" : null,
            compra?.Id,
            m?.Teto);
    }
}

public sealed class GeradorAvisos
{
    public const long IntervaloPorTipoMs = 10 * 60_000;
    public const long QuedaMs = 5 * 60_000;
    private const int MaximoOportunidades = 2_000;

    private readonly Dictionary<TipoAviso, long> _ultimo = new();
    private readonly Dictionary<TipoAviso, object?> _avisado = new();
    private HashSet<string> _oportunidades = [];
    private string? _nick;
    private bool _esteveConectada;
    private bool _avisouQueda;
    private long? _caiuEm;

    public void Reiniciar()
    {
        _nick = null;
        _esteveConectada = false;
        _avisouQueda = false;
        _caiuEm = null;
    }

    public IReadOnlyList<AvisoDeck> Avaliar(FotoConta foto, long agora)
    {
        var avisos = new List<AvisoDeck>();
        AvaliarQueda(foto, agora, avisos);
        if (foto.Nick is null)
            return avisos;
        if (!string.Equals(foto.Nick, _nick, StringComparison.OrdinalIgnoreCase))
        {
            GuardarBase(foto);
            return avisos;
        }
        Novidade(TipoAviso.Recuou, foto.Recuo, foto.Recuo ?? "");
        var novas = foto.Oportunidades.Where(id => !_oportunidades.Contains(id)).ToList();
        if (novas.Count > 0 && Livre(TipoAviso.Oportunidade, agora))
        {
            if (_oportunidades.Count > MaximoOportunidades)
                _oportunidades = [];
            _oportunidades.UnionWith(foto.Oportunidades);
            Emitir(TipoAviso.Oportunidade, novas.Count == 1 ? "1 oportunidade nova no Mercado." : $"{novas.Count} oportunidades novas no Mercado.");
        }
        Novidade(TipoAviso.Compra, foto.ChaveCompra ?? foto.UltimaCompra, $"Compra feita: {foto.UltimaCompra}.");
        Novidade(TipoAviso.Prey, foto.PreySemOpcao, $"Prey sem opção. {foto.PreySemOpcao}.");
        Lado(TipoAviso.Depot, foto.Teto?.Depot, VistaTeto.Depot);
        Lado(TipoAviso.Colecao, foto.Teto?.Colecao, VistaTeto.Colecao);
        return avisos;

        void Lado(TipoAviso tipo, LadoTeto? lado, Func<LadoTeto, string?> texto)
        {
            if (lado is null)
                return;
            if (_avisado.GetValueOrDefault(tipo) is NivelTeto antes && lado.Nivel < antes || lado.Nivel == NivelTeto.Ok)
                _avisado[tipo] = lado.Nivel;
            else
                Novidade(tipo, lado.Nivel, $"{texto(lado)}.");
        }

        void Novidade(TipoAviso tipo, object? valor, string texto)
        {
            if (valor is null)
            {
                if (tipo == TipoAviso.Recuou)
                    _avisado.Remove(tipo);
                return;
            }
            if (Equals(_avisado.GetValueOrDefault(tipo), valor) || !Livre(tipo, agora))
                return;
            _avisado[tipo] = valor;
            Emitir(tipo, texto);
        }

        void Emitir(TipoAviso tipo, string texto)
        {
            _ultimo[tipo] = agora;
            avisos.Add(new AvisoDeck(tipo, texto));
        }
    }

    private void AvaliarQueda(FotoConta foto, long agora, List<AvisoDeck> avisos)
    {
        if (foto.Conectada)
        {
            _esteveConectada = true;
            _avisouQueda = false;
            _caiuEm = null;
            return;
        }
        if (!_esteveConectada)
            return;
        _caiuEm ??= agora;
        if (_avisouQueda || agora - _caiuEm < QuedaMs || !Livre(TipoAviso.Queda, agora))
            return;
        _avisouQueda = true;
        _ultimo[TipoAviso.Queda] = agora;
        avisos.Add(new AvisoDeck(TipoAviso.Queda, "A conta caiu há 5 min e não voltou."));
    }

    private void GuardarBase(FotoConta foto)
    {
        _nick = foto.Nick;
        _oportunidades = [.. foto.Oportunidades];
        _avisado[TipoAviso.Recuou] = foto.Recuo;
        _avisado[TipoAviso.Compra] = foto.ChaveCompra ?? foto.UltimaCompra;
        _avisado[TipoAviso.Prey] = foto.PreySemOpcao;
        _avisado[TipoAviso.Depot] = foto.Teto?.Depot.Nivel;
        _avisado[TipoAviso.Colecao] = foto.Teto?.Colecao.Nivel;
    }

    private bool Livre(TipoAviso tipo, long agora) => !_ultimo.TryGetValue(tipo, out var ultimo) || agora - ultimo is < 0 or >= IntervaloPorTipoMs;
}
