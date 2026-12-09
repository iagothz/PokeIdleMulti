using PokeIdleDeck.Painel.Apresentacao;

namespace PokeIdleMulti;

internal static class CoresNota
{
    public static Color? De(double? nota) => Tons.CorDaNota(nota) is Rgb c ? Color.FromArgb(c.R, c.G, c.B) : null;

    public static Color Texto(double? nota) => De(nota) ?? Theme.Text;
}
