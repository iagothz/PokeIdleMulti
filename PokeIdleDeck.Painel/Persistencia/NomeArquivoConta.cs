using System.Globalization;
using System.Text;

namespace PokeIdleDeck.Painel.Persistencia;

public static class NomeArquivoConta
{
    private const int TamanhoMaximo = 120;

    public static string De(string nick)
    {
        if (string.IsNullOrWhiteSpace(nick))
            throw new ArgumentException("O nick da conta não pode ser vazio.", nameof(nick));
        var sb = new StringBuilder("conta-");
        foreach (var c in nick.ToLowerInvariant())
        {
            if (c is >= 'a' and <= 'z' or >= '0' and <= '9' or '_' or '-')
                sb.Append(c);
            else
                sb.Append('~').Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
        }
        if (sb.Length > TamanhoMaximo)
            throw new ArgumentException("O nick da conta é longo demais para virar nome de arquivo.", nameof(nick));
        return sb.Append(".db").ToString();
    }
}
