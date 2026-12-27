using PokeIdleDeck.Painel.Dominio.Sessao;
using PokeIdleDeck.Painel.Registro;

namespace PokeIdleDeck.Painel.Persistencia;

public sealed class RepositorioSessoes(BancoConta banco, ILogPainel log)
{
    public BancoConta Banco => banco;

    public void Salvar(Sessao s) =>
        banco.Executar(
            "INSERT INTO sessoes (id, huntSlug, inicio, json) VALUES ($id, $hunt, $inicio, $json) " +
            "ON CONFLICT(id) DO UPDATE SET huntSlug = excluded.huntSlug, inicio = excluded.inicio, json = excluded.json;",
            ("$id", s.Id),
            ("$hunt", s.HuntSlug),
            ("$inicio", s.Inicio),
            ("$json", JsonSessao.Serializar(s)));

    public IReadOnlyList<Sessao> Listar()
    {
        var linhas = banco.Ler("SELECT id, json FROM sessoes ORDER BY inicio, id;", l => (Id: l.GetString(0), Json: l.GetString(1)));
        var sessoes = new List<Sessao>(linhas.Count);
        foreach (var (id, json) in linhas)
        {
            if (JsonSessao.Desserializar(json) is { } s)
                sessoes.Add(Sessao.Normalizar(s));
            else
                log.Warn("Sessão gravada ilegível ignorada", new Dictionary<string, object?> { ["id"] = id });
        }

        return sessoes;
    }

    public void Limpar() => banco.Executar("DELETE FROM sessoes;");
}
