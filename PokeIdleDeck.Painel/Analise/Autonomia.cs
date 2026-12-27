using PokeIdleDeck.Painel.Dominio;

namespace PokeIdleDeck.Painel.Analise;

public enum CategoriaConsumivel
{
    Pocao,
    Revive,
    Bola,
}

public sealed record ReservasAuto(IReadOnlyList<string> Pocao, IReadOnlyList<string> Revive);

public sealed record EntradaAutonomia(
    double MsAtivo,
    IReadOnlyDictionary<string, int> Pocoes,
    IReadOnlyDictionary<string, int> Revives,
    IReadOnlyDictionary<string, int> Bolas,
    IReadOnlyDictionary<string, long> EstoqueItens,
    IReadOnlyDictionary<string, long> EstoqueBolas,
    ReservasAuto? Reservas,
    Func<CategoriaConsumivel, string, string> Nome);

public sealed record LinhaAutonomia(CategoriaConsumivel Categoria, string Id, string Nome, int Usados, double PorHora, long Estoque, bool Suficiente, double? MsRestante);

public sealed record Autonomia(IReadOnlyList<LinhaAutonomia> Linhas, IReadOnlyList<LinhaAutonomia> Totais, LinhaAutonomia? Limitante)
{
    public const double AmostraMinimaMs = 5 * 60_000;
    public const int UsosMinimos = 3;
    public const string IdTotal = "total";
    private const double MsHora = 3_600_000;

    private static long Quantidade(IReadOnlyDictionary<string, long> mapa, string id) => Math.Max(0, mapa.GetValueOrDefault(id));

    public static Autonomia Calcular(EntradaAutonomia e)
    {
        var horas = e.MsAtivo / MsHora;
        LinhaAutonomia Montar(CategoriaConsumivel categoria, string id, string nome, int usados, long estoque)
        {
            var suficiente = e.MsAtivo >= AmostraMinimaMs && usados >= UsosMinimos;
            var porHora = horas > 0 ? usados / horas : 0;
            return new LinhaAutonomia(categoria, id, nome, usados, porHora, estoque, suficiente, suficiente && porHora > 0 ? estoque / porHora * MsHora : null);
        }

        LinhaAutonomia? Total(CategoriaConsumivel categoria, IReadOnlyDictionary<string, int> consumo, string nome)
        {
            var usados = consumo.Values.Sum();
            if (usados <= 0)
                return null;
            var reservas = categoria == CategoriaConsumivel.Pocao ? e.Reservas?.Pocao : e.Reservas?.Revive;
            var ids = consumo.Keys.Concat(reservas ?? []).Distinct();
            return Montar(categoria, IdTotal, nome, usados, ids.Sum(id => Quantidade(e.EstoqueItens, id)));
        }

        var totais = new[] { Total(CategoriaConsumivel.Pocao, e.Pocoes, "Poções somadas"), Total(CategoriaConsumivel.Revive, e.Revives, "Revives somados") }
            .OfType<LinhaAutonomia>().ToList();
        var linhas = e.Pocoes.Select(kv => Montar(CategoriaConsumivel.Pocao, kv.Key, e.Nome(CategoriaConsumivel.Pocao, kv.Key), kv.Value, Quantidade(e.EstoqueItens, kv.Key)))
            .Concat(e.Revives.Select(kv => Montar(CategoriaConsumivel.Revive, kv.Key, e.Nome(CategoriaConsumivel.Revive, kv.Key), kv.Value, Quantidade(e.EstoqueItens, kv.Key))))
            .Concat(e.Bolas.Select(kv => Montar(CategoriaConsumivel.Bola, kv.Key, e.Nome(CategoriaConsumivel.Bola, kv.Key), kv.Value, Quantidade(e.EstoqueBolas, kv.Key))))
            .ToList();
        var limitante = totais.Where(l => l.MsRestante is not null).OrderBy(l => l.MsRestante).FirstOrDefault();
        return new Autonomia(linhas, totais, limitante);
    }

    public static ReservasAuto ReservasDoAuto(IReadOnlyDictionary<string, long> itens, AutomacaoJogo? auto, Func<string, string?> categoriaDe)
    {
        IReadOnlyList<string> DaCategoria(string doJogo) =>
            itens.Keys.Where(id => string.Equals(categoriaDe(id), doJogo, StringComparison.OrdinalIgnoreCase)).ToList();
        IReadOnlyList<string> Escolher(string doJogo, bool ligado, IReadOnlyList<long> ids) =>
            ligado && ids.Count > 0 ? ids.Select(i => i.ToString(System.Globalization.CultureInfo.InvariantCulture)).ToList() : DaCategoria(doJogo);
        return new ReservasAuto(
            Escolher("potion", auto?.AutoPotion ?? false, auto?.PotionIds ?? []),
            Escolher("revive", auto?.AutoRevive ?? false, auto?.ReviveIds ?? []));
    }
}
