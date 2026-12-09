namespace PokeIdleDeck.Painel.Apresentacao;

public enum Categoria
{
    Bom,
    Neutro,
    Ruim,
    Apagado,
}

public readonly record struct Rgb(int R, int G, int B)
{
    public override string ToString() => $"rgb({R}, {G}, {B})";
}

public sealed record NotaDinamica(double Nota, double? Percentil, double? VsHistorico);

public sealed record EstadoGeral(double LucroRealH, double? AutonomiaMs, int Desmaios, bool Perigo);

public static class Tons
{
    private const double UmTerco = 1.0 / 3;
    private const double DoisTercos = 2.0 / 3;
    private const double Eps = 1e-9;
    private const double AutonomiaRuimMs = 15 * 60_000;
    private const double AutonomiaPasso = 4;
    private const double SuperEfetivoZero = 0.45;
    private const double GolpesBons = 3;
    private const double GolpesPasso = 5;
    private const double ResistenciaPasso = 5;
    private const double FaixaRelativa = 0.1;
    private const double PertoDoMelhor = 0.9;
    private const double LongeDoMelhor = 0.5;

    private static readonly Rgb Vermelho = new(255, 93, 93);
    private static readonly Rgb Branco = new(241, 244, 248);
    private static readonly Rgb Verde = new(52, 210, 123);

    private static double Limitar(double n) => Math.Min(1, Math.Max(0, n));

    private static int Lerp(int a, int b, double t) => (int)Math.Floor(a + (b - a) * t + 0.5);

    private static double EscalaLog(double razao, double passo) => Math.Log(Math.Max(razao, 1e-12)) / Math.Log(passo);

    public static Rgb? CorDaNota(double? nota)
    {
        if (nota is not double v || !double.IsFinite(v)) return null;
        var n = Limitar(v);
        var (de, para, t) = n < 0.5 ? (Vermelho, Branco, n / 0.5) : (Branco, Verde, (n - 0.5) / 0.5);
        return new Rgb(Lerp(de.R, para.R, t), Lerp(de.G, para.G, t), Lerp(de.B, para.B, t));
    }

    public static Categoria Categoria(double? nota)
    {
        if (nota is not double n || !double.IsFinite(n)) return Apresentacao.Categoria.Apagado;
        if (n >= DoisTercos - Eps) return Apresentacao.Categoria.Bom;
        if (n < UmTerco - Eps) return Apresentacao.Categoria.Ruim;
        return Apresentacao.Categoria.Neutro;
    }

    public static double? NotaSinal(double? v)
    {
        if (v is not double d || !double.IsFinite(d)) return null;
        if (Math.Abs(d) < 0.5) return 0.5;
        return d > 0 ? 1 : 0;
    }

    public static double NotaRelativa(double v, double? referencia)
    {
        if (referencia is not double r || r <= 0 || !double.IsFinite(v)) return 0.5;
        return Limitar(0.5 + (v / r - 1) * (DoisTercos - 0.5) / FaixaRelativa);
    }

    public static double? NotaAutonomia(double? ms) =>
        ms is double m ? Limitar(UmTerco + UmTerco * EscalaLog(m / AutonomiaRuimMs, AutonomiaPasso)) : null;

    public static double NotaSuperEfetivos(double fracao) => Limitar(1 - fracao / SuperEfetivoZero);

    public static double NotaContagem(double n) => n <= 0 ? 1 : Limitar(0.3 - 0.1 * (n - 1));

    public static double NotaGolpes(double golpes) => Limitar(DoisTercos - UmTerco * EscalaLog(golpes / GolpesBons, GolpesPasso));

    public static double? NotaResistencia(double? segundosParaDesmaiar, double tAbateS)
    {
        if (segundosParaDesmaiar is not double s || !(tAbateS > 0)) return null;
        return Limitar(UmTerco + UmTerco * EscalaLog(s / tAbateS, ResistenciaPasso));
    }

    public static double NotaPercentil(double v, IReadOnlyList<double> todos)
    {
        var validos = todos.Where(double.IsFinite).ToList();
        var abaixo = validos.Count(x => x < v);
        var iguais = validos.Count(x => x == v);
        if (iguais > 0)
        {
            var outros = validos.Count - 1;
            return outros > 0 ? (abaixo + (iguais - 1) / 2.0) / outros : 0.5;
        }

        return validos.Count > 0 ? (double)abaixo / validos.Count : 0.5;
    }

    public static double NotaVsMelhor(double v, double melhor)
    {
        if (!(melhor > 0)) return 0.5;
        var r = v / melhor;
        if (r >= PertoDoMelhor) return Limitar(DoisTercos + (r - PertoDoMelhor) / (1 - PertoDoMelhor) * UmTerco);
        return Limitar(UmTerco + (r - LongeDoMelhor) / (PertoDoMelhor - LongeDoMelhor) * UmTerco);
    }

    public static double NotaGeral(EstadoGeral? e)
    {
        if (e is null) return 0.5;
        if (e.LucroRealH < 0 || e.Desmaios > 0 || e.Perigo) return 0;
        if (e.AutonomiaMs is double a && a < AutonomiaRuimMs) return 0;
        return e.LucroRealH > 0 ? 1 : 0.5;
    }

    public static NotaDinamica NotaDinamica(double valor, IReadOnlyList<double> outras, double? historico)
    {
        var validas = outras.Where(double.IsFinite).ToList();
        double? percentil = validas.Count > 0
            ? (validas.Count(v => v < valor) + validas.Count(v => v == valor) / 2.0) / validas.Count
            : null;
        double? vsHistorico = historico is double h && h > 0 && double.IsFinite(valor) ? valor / h - 1 : null;
        if (valor < 0) return new NotaDinamica(0, percentil, vsHistorico);
        var deslocamento = vsHistorico is double vs ? Math.Min(UmTerco, Math.Max(-UmTerco, vs / FaixaRelativa * UmTerco)) : 0;
        return new NotaDinamica(Limitar((percentil ?? 0.5) + deslocamento), percentil, vsHistorico);
    }
}
