using System.Globalization;
using PokeIdleDeck.Painel.Conta;
using PokeIdleDeck.Painel.Dominio;

namespace PokeIdleDeck.Painel.Apresentacao;

public sealed record LinhaOndePegar(string Slug, string Hunt, string Nivel, string Faltam);

public sealed record SecaoOndePegar(bool Visivel, string Resumo, IReadOnlyList<LinhaOndePegar> Linhas, string? Mais);

public sealed record LinhaShiny(string Quando, string Hunt, string Bolas, string Resultado, bool Escapou);

public sealed record SecaoShinies(IReadOnlyList<LinhaShiny> Linhas, string? Vazio, string? NuncaCapturados);

public sealed record VistaTopCatch(IReadOnlyList<string> Placar, SecaoOndePegar OndePegar, SecaoShinies Shinies)
{
    public const string TextoSemLogin = "O Top Catch aparece depois do login no jogo.";
    public const string TextoNotaShinies = "Por sessão gravada: “Bolas” conta os arremessos em shiny, como o contador “shiny vistos” do jogo.";
    private const int MaxLinhasAlvos = 40;
    private const int MaxLinhasShiny = 20;

    public static string TextoPremio(IReadOnlyList<PremioMarco> premios) =>
        string.Join(" + ", premios.Select(p => p switch
        {
            PremioBoost b => $"{RotuloBoost(b.Boost)} {(b.Horas < 1 ? Formatar.Numero(b.Horas * 60) + "min" : Formatar.Numero(b.Horas) + "h")}",
            PremioBola bola => $"{Formatar.Numero(bola.Qtd)} Beast Ball",
            _ => "",
        }));

    private static string RotuloBoost(TipoBoostTopCatch b) => b switch
    {
        TipoBoostTopCatch.Xp => "XP Boost Trainer",
        TipoBoostTopCatch.Pokexp => "XP Boost Pokémon",
        _ => "Shiny Boost",
    };

    public static VistaTopCatch Montar(ModeloConta m, long agora) => new(
        m.TopCatch is { } tc ? MontarPlacar(tc, agora) : new[] { TextoSemLogin },
        m.TopCatch is { } t ? MontarOndePegar(t) : new SecaoOndePegar(false, "", [], null),
        MontarShinies(m.Shinies));

    private static IReadOnlyList<string> MontarPlacar(ModeloTopCatch m, long agora)
    {
        var linhas = new List<string>
        {
            $"{Formatar.Numero(m.N)} espécies na semana" + (m.Estreia ? " · semana de estreia (a Pokedex inteira conta)" : ""),
            $"fecha em {Formatar.Duracao(Math.Max(0, m.FimMs - agora))} (domingo 00:00)",
            m.Proximo is { } p
                ? $"Próximo marco: {Formatar.Numero(p.Marco)} (faltam {Formatar.Numero(p.Faltam)}) · {TextoPremio(p.Premios)}"
                : "Todos os marcos da semana alcançados.",
        };
        var pos = m.Posicao switch
        {
            { Dentro: true } d => $"{Formatar.Numero(d.Pos)}º lugar · prêmio de {Formatar.Numero(TopCatch.PremioDaPosicao(d.Pos) ?? 0)} 💎"
                + (d.Acima is { } acima ? $" · {Formatar.Numero(acima.Valor - m.N + 1)} para passar {acima.Nick}" : ""),
            { } f => $"{Formatar.Numero(f.Pos)}º · fora do Top 100: o corte está em {Formatar.Numero(f.Corte)}, faltam {Formatar.Numero(f.FaltaParaEntrar)} espécies para entrar",
            null => m.N > 0 ? "Posição ainda não carregada." : "Capture uma espécie para entrar no placar.",
        };
        if (m.RankingEm is long em)
            pos += $" (ranking de {Formatar.Duracao(Math.Max(0, agora - em))} atrás)";
        linhas.Add(pos);
        return linhas;
    }

    private static SecaoOndePegar MontarOndePegar(ModeloTopCatch m)
    {
        if (!m.ListaConhecida)
            return new SecaoOndePegar(true, "Carregando do jogo a lista de espécies que você já pegou nesta semana… Se demorar, abra o Top Catch na Pokedex do jogo uma vez.", [], null);
        var faltam = m.Alvos.Sum(a => a.Alvo.Faltam.Count);
        var resumo = $"{Formatar.Numero(faltam)} espécies que você ainda não pegou nesta semana em {Formatar.Numero(m.Alvos.Count)} hunts liberadas ({Formatar.Numero(m.Alcancaveis)} espécies ao seu alcance no nv {Formatar.Numero(m.NivelTreinador)}).";
        var linhas = m.Alvos.Take(MaxLinhasAlvos).Select(a => new LinhaOndePegar(
            a.Alvo.Slug,
            a.Alvo.Nome,
            Formatar.Numero(a.Alvo.Nivel),
            string.Join(", ", a.Nomes))).ToList();
        return new SecaoOndePegar(true, resumo, linhas, m.Alvos.Count > MaxLinhasAlvos ? $"e mais {Formatar.Numero(m.Alvos.Count - MaxLinhasAlvos)} hunts" : null);
    }

    private static SecaoShinies MontarShinies(ModeloShinies? s)
    {
        var sessoes = s?.Sessoes ?? [];
        var linhas = sessoes.Take(MaxLinhasShiny).Select(x => new LinhaShiny(
            DateTimeOffset.FromUnixTimeMilliseconds(x.Fim).ToLocalTime().ToString("dd/MM HH:mm", CultureInfo.InvariantCulture),
            x.HuntNome,
            Formatar.Numero(x.Lancamentos),
            x.Escapou ? "escapou" : $"{Formatar.Numero(x.Capturados)} capturado",
            x.Escapou)).ToList();
        var nunca = s?.NuncaCapturados is { Count: > 0 } n
            ? string.Join(", ", n.Select(d => $"{d.Nome} ({Formatar.Numero(d.Vistos)}×)"))
            : null;
        return new SecaoShinies(linhas, linhas.Count == 0 ? "Nenhum shiny visto nas sessões gravadas." : null, nunca);
    }
}
