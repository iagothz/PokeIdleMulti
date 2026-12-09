using System.Text;
using PokeIdleDeck.Painel.Dominio;

namespace PokeIdleDeck.Painel.Persistencia;

public sealed class GravadorBackup(string raiz)
{
    public string Raiz => raiz;

    public string PastaDa(string conta) => Path.Combine(raiz, Backup.PastaRaiz, conta);

    public IReadOnlyList<string> Gravar(string conta, IReadOnlyList<string> partes)
    {
        var pasta = PastaDa(conta);
        Directory.CreateDirectory(pasta);
        var arquivos = new List<string>(partes.Count);
        for (var i = 0; i < partes.Count; i++)
        {
            var nome = Backup.NomeDaParte(i);
            var destino = Path.Combine(pasta, nome);
            var temporario = destino + ".tmp";
            File.WriteAllText(temporario, partes[i], new UTF8Encoding(false));
            File.Move(temporario, destino, true);
            arquivos.Add(Path.Combine(Backup.PastaRaiz, conta, nome));
        }
        return arquivos;
    }
}
