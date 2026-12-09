using Microsoft.Data.Sqlite;

namespace PokeIdleDeck.Painel.Persistencia;

public sealed class BancoConta : IDisposable
{
    private const int Versao = 1;

    private const string Esquema = """
        CREATE TABLE IF NOT EXISTS sessoes (id TEXT PRIMARY KEY, huntSlug TEXT, inicio INTEGER NOT NULL, json TEXT NOT NULL);
        CREATE INDEX IF NOT EXISTS porHunt ON sessoes(huntSlug);
        CREATE INDEX IF NOT EXISTS porInicio ON sessoes(inicio);
        CREATE TABLE IF NOT EXISTS logs (id INTEGER PRIMARY KEY AUTOINCREMENT, segmento INTEGER NOT NULL, json TEXT NOT NULL);
        CREATE INDEX IF NOT EXISTS porSegmento ON logs(segmento);
        CREATE TABLE IF NOT EXISTS meta (chave TEXT PRIMARY KEY, valor TEXT NOT NULL);
        CREATE TABLE IF NOT EXISTS anunciosMercado (id TEXT PRIMARY KEY, ultimaVez INTEGER, sumiuEm INTEGER, json TEXT NOT NULL);
        CREATE INDEX IF NOT EXISTS porUltimaVez ON anunciosMercado(ultimaVez);
        CREATE INDEX IF NOT EXISTS porSumiuEm ON anunciosMercado(sumiuEm);
        CREATE TABLE IF NOT EXISTS vendasMercado (chave TEXT PRIMARY KEY, em INTEGER, especieId INTEGER, json TEXT NOT NULL);
        CREATE INDEX IF NOT EXISTS porEm ON vendasMercado(em);
        CREATE INDEX IF NOT EXISTS porEspecie ON vendasMercado(especieId);
        """;

    private readonly SqliteConnection _conexao;
    private readonly object _trava = new();
    private SqliteTransaction? _transacao;

    private BancoConta(SqliteConnection conexao, string nick, string caminho)
    {
        _conexao = conexao;
        Nick = nick;
        Caminho = caminho;
    }

    public string Nick { get; }

    public string Caminho { get; }

    public int VersaoEsquema
    {
        get
        {
            lock (_trava)
            {
                using var cmd = _conexao.CreateCommand();
                cmd.CommandText = "PRAGMA user_version;";
                return Convert.ToInt32(cmd.ExecuteScalar(), System.Globalization.CultureInfo.InvariantCulture);
            }
        }
    }

    public static BancoConta Abrir(string pasta, string nick)
    {
        var nome = NomeArquivoConta.De(nick);
        Directory.CreateDirectory(pasta);
        var caminho = Path.Combine(pasta, nome);
        var conexao = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = caminho,
            Mode = SqliteOpenMode.ReadWriteCreate,
            Cache = SqliteCacheMode.Private,
        }.ToString());
        try
        {
            conexao.Open();
            using (var cmd = conexao.CreateCommand())
            {
                cmd.CommandText = "PRAGMA journal_mode=WAL;";
                cmd.ExecuteNonQuery();
            }
            using (var tx = conexao.BeginTransaction())
            {
                using var cmd = conexao.CreateCommand();
                cmd.Transaction = tx;
                cmd.CommandText = Esquema + $"PRAGMA user_version = {Versao};";
                cmd.ExecuteNonQuery();
                tx.Commit();
            }
            return new BancoConta(conexao, nick, caminho);
        }
        catch
        {
            conexao.Dispose();
            throw;
        }
    }

    public string? LerMeta(string chave)
    {
        lock (_trava)
        {
            using var cmd = Comando("SELECT valor FROM meta WHERE chave = $chave;", [("$chave", chave)]);
            return cmd.ExecuteScalar() as string;
        }
    }

    public void GravarMeta(string chave, string json) =>
        Executar(
            "INSERT INTO meta (chave, valor) VALUES ($chave, $valor) ON CONFLICT(chave) DO UPDATE SET valor = excluded.valor;",
            ("$chave", chave),
            ("$valor", json));

    internal T EmTransacao<T>(Func<T> corpo)
    {
        lock (_trava)
        {
            if (_transacao is not null)
                return corpo();
            using var tx = _conexao.BeginTransaction();
            _transacao = tx;
            try
            {
                var resultado = corpo();
                tx.Commit();
                return resultado;
            }
            finally
            {
                _transacao = null;
            }
        }
    }

    internal int Executar(string sql, params (string Nome, object? Valor)[] parametros)
    {
        lock (_trava)
        {
            using var cmd = Comando(sql, parametros);
            return cmd.ExecuteNonQuery();
        }
    }

    internal IReadOnlyList<T> Ler<T>(string sql, Func<SqliteDataReader, T> linha, params (string Nome, object? Valor)[] parametros)
    {
        lock (_trava)
        {
            using var cmd = Comando(sql, parametros);
            using var leitor = cmd.ExecuteReader();
            var lista = new List<T>();
            while (leitor.Read())
                lista.Add(linha(leitor));
            return lista;
        }
    }

    private SqliteCommand Comando(string sql, (string Nome, object? Valor)[] parametros)
    {
        var cmd = _conexao.CreateCommand();
        cmd.Transaction = _transacao;
        cmd.CommandText = sql;
        foreach (var (nome, valor) in parametros)
            cmd.Parameters.AddWithValue(nome, valor ?? DBNull.Value);
        return cmd;
    }

    internal IReadOnlyList<(string Tipo, string Nome)> ObjetosDoEsquema()
    {
        lock (_trava)
        {
            using var cmd = _conexao.CreateCommand();
            cmd.CommandText = "SELECT type, name FROM sqlite_master WHERE type IN ('table', 'index');";
            using var leitor = cmd.ExecuteReader();
            var lista = new List<(string, string)>();
            while (leitor.Read())
                lista.Add((leitor.GetString(0), leitor.GetString(1)));
            return lista;
        }
    }

    public void Dispose()
    {
        lock (_trava)
            _conexao.Dispose();
    }
}
