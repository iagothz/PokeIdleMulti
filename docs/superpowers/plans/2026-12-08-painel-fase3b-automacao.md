# Painel nativo — Fase 3b (Top Catch e motor de automação) Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** O painel nativo ganha:

- a aba **Top Catch**: placar, ranking, onde pegar, caça automática e shinies;
- o **motor de automação completo**, rodando nas 4 contas o tempo todo, mas em **modo simulação**: as ações são decididas e registradas, e nenhuma é enviada ao jogo;
- a aba **Automação**, onde se configura tudo isso.

Junto, fecha o que o 3a deixou para depois:

- "Ir agora" e o clique numa hunt passam a viajar (em simulação, até o 3c);
- o critério e a margem da recomendação vêm das preferências de automação;
- a faixa mostra "caçando X".

**Architecture:**

- Na biblioteca entra a pasta `Automacao/`, com um porte um a um de `EXT/src/content/automacao/*` e de `EXT/src/shared/preferenciasAutomacao.ts`.
- O Top Catch vai para dois lugares:
  - `Dominio/TopCatch.cs`, porte de `EXT/src/domain/topCatch.ts`;
  - `Analise/AlvosTopCatch.cs`, porte de `EXT/src/analysis/topCatch.ts`.
- O farm de item precisa do mapa de drops. Entra `Analise/MapaDrops.cs`, só com a parte de `EXT/src/analysis/drops.ts` que o farm usa.
- Cada `ServicoConta` cria o seu `ServicoAutomacao`, que roda no laço da conta:
  - um tique por segundo, que já existe;
  - os eventos de batalha;
  - as preferências na tabela `meta` do banco da conta.
- O emissor só tem um postador nesta fase, o `PostadorSimulacao`:
  - comandos de leitura (`Comandos.DeLeitura`) vão ao jogo de verdade pelo `ServicoConta.EnviarAsync`;
  - comandos de ação ficam registrados com a situação `Simulado` e não saem do processo.
- O postador real e a trava por versão da extensão entram no 3c.
- Os apresentadores `VistaTopCatch` e `VistaAutomacao` ficam na biblioteca. As abas WinForms só desenham, como a `AbaHunts`.

**Tech Stack:** igual à fase 3a. Nenhum pacote novo.

**Spec:** `docs/superpowers/specs/2026-12-08-painel-nativo-design.md`, seções "Fase 3" e "7. Arquitetura proposta".

**Fonte do porte:** `C:\Users\iagoz\source\repos\iagothz\pokeidle-helper`, chamada de `EXT/`.

- Os testes em `EXT/tests/unit/*.test.ts` são o oráculo.
- Cada `it(...)` portado vira um `[Fact]` com o mesmo nome em `Snake_Case` sem acento e com os mesmos valores.

## Recorte (continua o 3a)

- **Fica no 3c:**
  - o postador real;
  - a trava por versão da extensão;
  - a última versão da extensão;
  - a importação das preferências da extensão;
  - a remoção da recompra do Deck;
  - a combinação do `auto.set` com o `pvp.js`;
  - ligar a automação de verdade.
- **Fica na fase 4:**
  - a parte do mapa de drops que só a aba Drops usa: `mapaPorItem` e `itensDoMapa`;
  - os `it` de `drops.test.ts` que só exercitam essas duas funções.
- **Não portar** `montarAcoesAutomacao`, que é cola de UI do Preact. O papel dela é das ações da `AplicacaoConta`, criadas na Task 10.

## Global Constraints

- .NET 8, WinForms e WebView2 `1.0.2903.40`. Não entra nenhum pacote novo; os que existem mantêm a versão fixada.
- Toda a lógica fica em `PokeIdleDeck.Painel`, sem WinForms. A UI só desenha e repassa cliques.
- Nenhum processamento roda na thread de UI. A automação roda no laço de ações do `ServicoConta` (`_acoes`).
- A automação roda para as 4 contas, independente da conta mostrada no painel.
- **Nenhum comando de ação sai do processo nesta fase.** Ação é todo `t` fora de `Comandos.DeLeitura`.
- As preferências são por conta, na tabela `meta`, na chave `"preferenciasAutomacao"`, em JSON com o mesmo formato da extensão (`outlandTier: "maximo" | número`). Antes de o jogo informar o nick, nada é gravado.
- O log não registra token, cookie nem conteúdo bruto de frame. Toda decisão da automação é registrada com o módulo `automacao` e a conta.
- Os nomes das constantes repetem os do TS em PascalCase: `IntervaloViagemMs`, `LimiteViagemMs`, `EsperaReenvioMs`, e assim por diante.
- Siga as convenções do 3a: `Js.Round` para `Math.round`, `OrderBy`/`ThenBy` estáveis, tempo em ms `long` vindo de `Func<long> agora`.
- Não escreva comentários no código. Commit só quando o usuário pedir: os passos de commit abaixo ficam como pontos de parada, e o executor pergunta antes.

## Review Focus

1. **Troca de login na mesma posição do Deck:** quando outro nick entra na Conta 2, a automação dessa conta passa a usar as preferências e o estado do nick novo, e nada do anterior vaza. Teste na Task 10: `Troca_de_nick_recarrega_preferencias_e_reinicia_automacao`.
2. **Preferências gravadas corrompidas, ou de uma versão futura:** viram o padrão campo a campo, sem exceção e sem apagar o que é válido. Testes na Task 1: `Json_invalido_no_meta_vira_padrao` e `Campo_desconhecido_e_ignorado`.
3. **Simulação com tudo ligado:** mesmo com `ligada`, rotação, reposição, Top Catch e caídos ligados, nenhum comando de ação chega a `postarNaPagina`, e o histórico mostra cada um como `Simulado`. Teste na Task 10: `Modo_simulacao_nunca_posta_comando_de_acao`.
4. **Exceção num módulo durante o tique:** por exemplo, `candidatasRotacao` lançando. O erro vai para o log em nível ERROR com a exceção, os outros módulos rodam no mesmo tique, e o laço da conta continua vivo. Teste na Task 9: `Excecao_num_modulo_nao_para_os_outros`.
5. **Tique antes do welcome ou sem nick:** com `Jogador` nulo, nada é decidido, nada é gravado e nada lança. Teste na Task 10: `Sem_jogador_nao_decide_nem_grava`.

---

### Task 1: Preferências de automação

**Files:**
- Create: `PokeIdleDeck.Painel/Automacao/PreferenciasAutomacao.cs`
- Test: `PokeIdleDeck.Painel.Tests/Automacao/PreferenciasAutomacaoTests.cs`

**Interfaces:**
- Produces:
  - `enum KindCompra { Ball, Item }` e `enum CriterioRotacao { Lucro, Xp, Nivel }`;
  - `record RegraReposicao(KindCompra Kind, long Id, long Minimo, long Alvo)`;
  - `record PreferenciasReposicao(bool Ligada, double ReservaGold, IReadOnlyList<RegraReposicao> Regras)`;
  - `record PreferenciasRotacao(bool Ligada, CriterioRotacao Criterio, int ReavaliarMin, double MargemPct)`;
  - `record PreferenciasFarm(bool Ligado, string? Item, string? Nome)`;
  - `record PreferenciasTopCatch(bool Ligado, int LimiteMin)`;
  - `record PreferenciasAutomacao(bool Ligada, bool Viagem, bool AutoBallDex, bool BolaSemParar, long? BolaCaidos, bool MelhorAtivo, PreferenciasReposicao Reposicao, PreferenciasRotacao Rotacao, int? OutlandTier, PreferenciasFarm Farm, PreferenciasTopCatch TopCatch)`, em que `OutlandTier == null` significa `"maximo"`.
  - Membros estáticos:
    - `PreferenciasAutomacao.Padrao`;
    - `PreferenciasAutomacao Ler(JsonNode? bruto)`;
    - `JsonObject ParaJson()`;
    - `RegraReposicao RegraPadrao(KindCompra, long)`.
  - Constantes: `MinimoPadrao = 200`, `AlvoPadrao = 1000`, `MaximoRegras = 40`, `ReavaliarMinPadrao = 15`, `MargemPctPadrao = 5`, `LimiteTopCatchMinPadrao = 20`, `TierOutlandMin = 101`, `TierOutlandMax = 200`, `ChaveMeta = "preferenciasAutomacao"`.

- [ ] **Step 1: Porte os `it` de `describe('preferências de automação')`** (`EXT/tests/unit/automacao.test.ts:65-114`) e acrescente:
  - `Json_invalido_no_meta_vira_padrao`: `Ler(JsonNode.Parse("\"x\""))` é igual a `Padrao`, comparando por `ParaJson().ToJsonString()`.
  - `Campo_desconhecido_e_ignorado`: `{"ligada":true,"futuro":1}` lê `Ligada == true` e o resto padrão.
  - `Ida_e_volta_preserva_tudo`: `Ler(p.ParaJson())` é igual a `p` numa preferência com todos os campos fora do padrão, incluindo `OutlandTier = 150` e 2 regras.
- [ ] **Step 2: Rode e veja falhar.** Comando: `dotnet test PokeIdleMulti.sln -c Release --filter PreferenciasAutomacaoTests`. Esperado: erro de compilação, porque o tipo não existe.
- [ ] **Step 3: Implemente o `Ler` campo a campo, com o `.catch` de cada campo do esquema zod.** Um campo inválido vira o padrão dele sem invalidar os outros. As regras:
  - só passam as válidas (`Alvo > Minimo`, `Id > 0`, quantidade entre 0 e 1 000 000);
  - ficam no máximo as 40 primeiras;
  - `farm.item` casa com `^(\d{1,10}|nome:.{1,80})$`.
- [ ] **Step 4: Rode de novo.** Esperado: PASS.
- [ ] **Step 5: Commit** com `feat: preferências da automação nativa` (só com pedido do usuário).

### Task 2: Contexto, emissor e postador de simulação

**Files:**
- Create: `PokeIdleDeck.Painel/Automacao/ContextoAutomacao.cs`
- Create: `PokeIdleDeck.Painel/Automacao/Emissor.cs`
- Create: `PokeIdleDeck.Painel/Automacao/PostadorSimulacao.cs`
- Test: `PokeIdleDeck.Painel.Tests/Automacao/EmissorTests.cs`
- Test: `PokeIdleDeck.Painel.Tests/Automacao/FakesAutomacao.cs`

**Interfaces:**
- Consumes:
  - `Comando` e `Comandos.DeLeitura` (`Protocolo/`);
  - `Jogador` (`Dominio/EstadoJogo.cs`);
  - `ILogPainel`.
- Produces:
  - `interface IContextoAutomacao { long Agora(); Jogador? Jogador(); bool Enviar(Comando? comando, string origem); ILogPainel Log { get; } }`
  - `enum SituacaoComando { Enviado, Confirmado, Recusado, Simulado }`
  - `record RegistroComando(int Id, long Em, string T, string Resumo, string Origem, SituacaoComando Situacao, string? Motivo)`
  - `delegate SituacaoComando Postar(int id, Comando comando)`: devolve `Enviado` se o comando foi ao jogo e `Simulado` se ficou retido.
  - `class Emissor(Postar postar, Func<bool> ligado, Func<long> agora, ILogPainel log)`, com:
    - `bool Enviar(Comando? c, string origem)`;
    - `void AoResultado(int id, bool enviado, string? motivo)`;
    - `IReadOnlyList<RegistroComando> Historico()`;
    - `const int MaximoRegistros = 20`;
    - `static string Resumir(Comando c)`.
  - `class PostadorSimulacao(Func<Comando, Task<ResultadoComando>> enviarLeitura, Action<Action> noLaco, ILogPainel log)`:
    - `SituacaoComando Postar(int id, Comando c)`;
    - `event Action<int, bool, string?> Resultado`, disparado dentro do laço.
  - Em `FakesAutomacao`:
    - `ContextoFalso`, com `Agora` mutável, `Jogador` mutável e a lista `Enviados` de `(Comando, string origem)`;
    - um construtor `JogadorDe(...)`, com padrões iguais ao `jogador()` de `EXT/tests/unit/automacao.test.ts:1-64`.

- [ ] **Step 1: Porte `describe('emissor')`** (`automacao.test.ts:115-137`). Os textos de `Resumir` são os do TS `resumir`:
  - `"3× ball 1"`;
  - `"bola 5 no caído 2"`;
  - `"Outland 50"`;
  - `"lista do Top Catch"`.

  Acrescente:
  - `Comando_nulo_nao_e_registrado_e_loga_erro`;
  - `Postador_simulacao_retem_acao_e_registra_simulado`: o registro de `HuntSelect("a")` tem `Situacao == Simulado` e `enviarLeitura` não é chamado;
  - `Postador_simulacao_envia_leitura_de_verdade`: `TopCatchPedir()` chama `enviarLeitura` uma vez. O resultado `Enviado=true` volta pelo evento `Resultado`, e o registro passa a `Confirmado`.
- [ ] **Step 2: Rode e veja falhar.** Comando: `--filter EmissorTests`. Esperado: erro de compilação.
- [ ] **Step 3: Implemente.**
  - O `Emissor` segue o `emissor.ts`:
    - recusa ação quando `!ligado()`;
    - o registro mais novo fica primeiro, com no máximo 20;
    - grava log `Info "Comando enviado"`, com `id`, `t`, `resumo` e `origem`, ou `"Comando simulado"` quando o postador devolve `Simulado`.
  - O `PostadorSimulacao` despacha a leitura sem bloquear: `_ = Task.Run(async () => { var r = await enviarLeitura(c); noLaco(() => Resultado?.Invoke(id, r.Enviado, r.Motivo?.ToString())); })`. Uma exceção nesse caminho vira `Resultado(id, false, "erro")` e um log ERROR com a exceção.
- [ ] **Step 4: Rode de novo.** Esperado: PASS.
- [ ] **Step 5: Commit** com `feat: emissor da automação com postador de simulação`.

### Task 3: Viagem e rotação

**Files:**
- Create: `PokeIdleDeck.Painel/Automacao/Viagem.cs`
- Create: `PokeIdleDeck.Painel/Automacao/Rotacao.cs`
- Test: `PokeIdleDeck.Painel.Tests/Automacao/ViagemRotacaoTests.cs`

**Interfaces:**
- Consumes: `IContextoAutomacao` e `CriterioRotacao`.
- Produces:
  - `enum FimViagem { Chegou, TempoEsgotado, Cancelada, TrocaManual }`;
  - `record StatusViagem(string Alvo, long Desde, int Tentativas)`;
  - `record ResultadoViagem(string Alvo, FimViagem Fim, long Em, int Tentativas)`;
  - `class Viagem(IContextoAutomacao ctx, long intervaloMs = 1000, long limiteMs = 60000)`, com `StatusViagem? Status`, `ResultadoViagem? Ultimo`, `Iniciar(string)`, `Cancelar()` e `Tique()`;
  - `enum Confianca { Alta, Media, Baixa }`;
  - `record CandidataRotacao(string Slug, double Nivel, double? LucroH, double XpH, double GoldH, Confianca? Confianca)`;
  - `static CandidataRotacao? Rotacao.EscolherHunt(IReadOnlyList<CandidataRotacao>, double nivelTreinador, CriterioRotacao, double margem = 0, string? atual = null, bool aceitarBaixa = false)`;
  - `class Rotacao(IContextoAutomacao, OpcoesRotacao)`, com `Reiniciar()` e `string? Tique()`;
  - `record OpcoesRotacao(Func<CriterioRotacao> Criterio, Func<IReadOnlyList<CandidataRotacao>> Candidatas, Action<string> Viajar, Func<bool>? Ocupada, Func<long>? IntervaloMs, Func<double>? Margem)`.

- [ ] **Step 1: Porte `describe('viagem')`** (`automacao.test.ts:138-182`) e `describe('rotação de hunts')` com a reavaliação periódica (`421-569`).
- [ ] **Step 2: Rode e veja falhar.** Comando: `--filter ViagemRotacaoTests`. Esperado: erro de compilação.
- [ ] **Step 3: Implemente igual ao `viagem.ts` e ao `rotacao.ts`.**
  - Os logs `Info`/`Warn` usam as mesmas mensagens.
  - O desempate é `Xp→Lucro`, `Lucro→Xp`, `Nivel→Lucro`.
  - Com `maiorPor`, quem chega primeiro vence o empate, ou seja, o `>` é estrito.
- [ ] **Step 4: Rode de novo.** Esperado: PASS.
- [ ] **Step 5: Commit** com `feat: viagem e rotação da automação nativa`.

### Task 4: AutoBall/Dex e captura nos caídos

**Files:**
- Create: `PokeIdleDeck.Painel/Automacao/AutoBallDex.cs`
- Create: `PokeIdleDeck.Painel/Automacao/CapturaCaidos.cs`
- Test: `PokeIdleDeck.Painel.Tests/Automacao/CapturaTests.cs`

**Interfaces:**
- Consumes: `IContextoAutomacao`, `AutomacaoJogo` e `Comando.AutoSet(...)`.
- Produces:
  - `static Comando? AutoBallDex.PacoteAutoSet(AutomacaoJogo atual, bool? autoBallAteCapturar = null, bool? autoBallSemParar = null, IReadOnlyList<long>? ballIds = null)`. Leva todos os campos de `atual`, sobrescritos só pelos que forem passados.
  - `enum DecisaoAutoBall { Ligou, JaCapturada, JaLigado, SemVip, SemBola, Espera }`.
  - `class AutoBallDex(IContextoAutomacao)` com `DecisaoAutoBall? AoSpawn(int speciesId)`.
  - `static long? CapturaCaidos.EscolherBola(Jogador j, long? preferida, Func<long, double?> precoBola)`.
  - `class CapturaCaidos(IContextoAutomacao, Func<string, int?> especiePorNome, Func<long?> bola)`, com `AoEventos(IEnumerable<JsonNode?>)` e `string? Tique(bool todas = false)`.

- [ ] **Step 1: Porte três `describe` do `automacao.test.ts`:**
  - `'auto-ball em espécie fora da pokédex'` (`183-226`);
  - `'captura pelos caídos sem a tela do jogo'` (`227-333`);
  - `'escolha da bola dos caídos'` (`334-361`).

  Acrescente `PacoteAutoSet_preserva_campos_de_revive_e_pocao`: com `atual` tendo `AutoRevive = true`, `ReviveIds = [3]` e `HpLimiar = 0.4`, o pacote leva esses três valores.
- [ ] **Step 2: Rode e veja falhar.** Comando: `--filter CapturaTests`. Esperado: erro de compilação.
- [ ] **Step 3: Implemente com as constantes do TS:**
  - `EsperaReenvioMs = 5000`;
  - `IntervaloCliqueMs = 1100`;
  - `MaximoCliquesPorCaido = 15`;
  - `TempoNoChaoMs = 30000`.

  Os eventos de batalha chegam como `JsonNode` (o mesmo `ev` que a `AplicacaoConta` já recebe), e campos com tipo errado são ignorados, como no TS.
- [ ] **Step 4: Rode de novo.** Esperado: PASS.
- [ ] **Step 5: Commit** com `feat: auto-ball da pokédex e captura nos caídos nativos`.

### Task 5: Reposição, melhor ativo e itens compráveis

**Files:**
- Create: `PokeIdleDeck.Painel/Automacao/Reposicao.cs`
- Create: `PokeIdleDeck.Painel/Automacao/MelhorAtivo.cs`
- Create: `PokeIdleDeck.Painel/Automacao/ItensCompraveis.cs`
- Test: `PokeIdleDeck.Painel.Tests/Automacao/ReposicaoAtivoTests.cs`

**Interfaces:**
- Consumes: `IContextoAutomacao`, `RegraReposicao`, `EstadoJogo` (`Bolas`, `ItensJogo`) e `CatalogoItens`.
- Produces:
  - `static long Reposicao.EstoqueDe(Jogador j, KindCompra kind, long id)`.
  - `record Compra(KindCompra Kind, long Id, long Qty, double Custo)`.
  - `class Reposicao(IContextoAutomacao, Func<IReadOnlyList<RegraReposicao>> regras, Func<double> reservaGold, Func<KindCompra, long, double?> preco)`, com `Compra? Tique()` e `EsperaEntreComprasMs = 30000`.
  - `class MelhorAtivo(IContextoAutomacao, Func<string, string?> melhorDaHunt)`, com `string? Tique()`, `EsperaTrocaAtivoMs = 3500` e `TentativasTroca = 3`.
  - `record ItemCompravel(KindCompra Kind, long Id, string Nome, double Preco, long Estoque)`.
  - `static IReadOnlyList<ItemCompravel> ItensCompraveis.De(EstadoJogo estado, CatalogoItens catalogo)`, com `CategoriasCompraveis = { "heal", "revive" }`.

- [ ] **Step 1: Porte três blocos do `automacao.test.ts`:**
  - `describe('reposição')` (`362-394`);
  - `describe('melhor ativo')` (`395-420`);
  - os `it` de `describe('itens compráveis e ações do painel')` (`758-fim`) que testam `itensCompraveis`.

  Os `it` que só testam `montarAcoesAutomacao` ficam de fora e vão listados no ledger.
- [ ] **Step 2: Rode e veja falhar.** Comando: `--filter ReposicaoAtivoTests`. Esperado: erro de compilação.
- [ ] **Step 3: Implemente igual ao `reposicao.ts`, ao `melhorAtivo.ts` e ao `itensCompraveis` de `acoesAutomacao.ts:19-50`.**
  - A ordem é bolas primeiro, depois preço crescente.
  - Um item que aparece em `ItensJogo` e no catálogo conta uma vez, e vale o de `ItensJogo`.
- [ ] **Step 4: Rode de novo.** Esperado: PASS.
- [ ] **Step 5: Commit** com `feat: reposição e melhor ativo nativos`.

### Task 6: Mapa de drops para o farm e FarmItem

**Files:**
- Create: `PokeIdleDeck.Painel/Analise/MapaDrops.cs`
- Create: `PokeIdleDeck.Painel/Automacao/FarmItem.cs`
- Test: `PokeIdleDeck.Painel.Tests/Analise/MapaDropsTests.cs`
- Test: `PokeIdleDeck.Painel.Tests/Automacao/FarmItemTests.cs`

**Interfaces:**
- Consumes:
  - `ParametrosDrops`, `TierOutland` e `Drops.*` (`Dominio/Drops.cs`);
  - `Hunt`, `CatalogoEspecies` e `CatalogoItens`.
- Produces:
  - `record ContextoDrops(CatalogoEspecies Especies, Func<string, Item?> ItemPorNome, ParametrosDrops Parametros, TierOutland? Tier)`;
  - `record DropNaHunt(...)`, `record DropPorHora(...)` e `record LinhaMapaHunt(...)`, com os campos de `drops.ts:23-45` em PascalCase;
  - `static class MapaDrops`, com:
    - `EhOutland(Hunt)`;
    - `ChaveDoItem(long? itemId, string nome)`;
    - `ChanceOvoShiny(Hunt)`;
    - `TierOutland? TierEfetivo(IReadOnlyList<TierOutland>, int? escolha, double? nivel)`, em que `escolha == null` é `"maximo"`;
    - `DropsDaHunt(Hunt, ContextoDrops)`;
    - `MapaPorHunt(IReadOnlyList<Hunt>, IReadOnlyDictionary<string, double> abatesH, double? nivel, ContextoDrops)`;
    - `(LinhaMapaHunt Linha, double PorHora)? MelhorHuntParaItem(string chave, IReadOnlyList<LinhaMapaHunt>)`.
  - `record DestinoFarm(string Slug, int? Tier)`.
  - `class FarmItem(IContextoAutomacao, OpcoesFarmItem)`, com `DestinoFarm? Destino`, `Reiniciar()`, `Tique()` e `EsperaReenvioTierMs = 5000`.
  - `record OpcoesFarmItem(Func<string?> Item, Func<string, DestinoFarm?> Destino, Func<long> IntervaloMs, Action<string> Viajar, Func<bool> Ocupada)`.

- [ ] **Step 1: Porte os testes.**
  - Em `MapaDropsTests`, entram os `it` de `EXT/tests/unit/drops.test.ts` a partir da linha 123 que exercitam `dropsDaHunt`, `tierEfetivo`, `mapaPorHunt` ou `melhorHuntParaItem`. Os que só usam `mapaPorItem`/`itensDoMapa` ficam para a fase 4 e vão listados no ledger.
  - Em `FarmItemTests`, entra `describe('farmar item')` (`automacao.test.ts:570-650`).
- [ ] **Step 2: Rode e veja falhar.** Comando: `--filter "MapaDropsTests|FarmItemTests"`. Esperado: erro de compilação.
- [ ] **Step 3: Implemente igual ao `drops.ts:70-183`, `245-257` e ao `farmItem.ts`.**
- [ ] **Step 4: Rode de novo.** Esperado: PASS.
- [ ] **Step 5: Commit** com `feat: mapa de drops e farm de item nativos`.

### Task 7: Domínio e alvos do Top Catch, e shinies

**Files:**
- Create: `PokeIdleDeck.Painel/Dominio/TopCatch.cs`
- Create: `PokeIdleDeck.Painel/Analise/AlvosTopCatch.cs`
- Create: `PokeIdleDeck.Painel/Analise/Shinies.cs`
- Test: `PokeIdleDeck.Painel.Tests/Dominio/TopCatchTests.cs`
- Test: `PokeIdleDeck.Painel.Tests/Analise/ShiniesTests.cs`

**Interfaces:**
- Produces, em `TopCatch`:
  - constantes `FusoBrasiliaMs`, `MaxEspeciesSemana = 3000`, `MaxLinhasRanking = 500` e `PremiadosTopCatch = 100`;
  - `MarcosTopCatch` e `FaixasTopCatch`, com os mesmos valores de `topCatch.ts:26-43`;
  - `string SemanaDe(long t)`, `long InicioDaSemana(string)`, `long FimDaSemana(string)` e `bool EhSemana(string?)`;
  - `(int Marco, IReadOnlyList<PremioMarco> Premios)? ProximoMarco(int n)` e `int? PremioDaPosicao(int pos)`;
  - `PosicaoTopCatch? PosicaoNoRanking(int n, IReadOnlyList<LinhaRankingCapturas>, string? nick, double nivel)`.
- Produces, tipos e o rastreador:
  - `record LinhaRankingCapturas(...)`, `record PosicaoTopCatch(...)`, `record RankingTopCatch(string Semana, IReadOnlyList<LinhaRankingCapturas> Linhas, long Em)`;
  - `record SituacaoTopCatch(string Semana, int N, int MarcoPago, bool Estreia, IReadOnlySet<string>? Especies, RankingTopCatch? Ranking, long? AtualizadoEm)`;
  - `class RastreadorTopCatch`, com `bool AoEstado(JsonNode?, long)`, `AoResposta(JsonNode?, long)`, `AoCapturaNova(JsonNode?, long)`, `AoRanking(JsonNode?, long)`, `VerificarVirada(long)` e `SituacaoTopCatch? Situacao()`.
- Produces, alvos:
  - `record AlvoTopCatch(string Slug, string Nome, double Nivel, IReadOnlyList<int> Faltam)`;
  - `static IReadOnlyList<AlvoTopCatch> AlvosTopCatch.Calcular(IReadOnlyList<Hunt>, double? nivel, IReadOnlySet<string> capturadas, IReadOnlySet<string>? ignorar = null)`;
  - `static int AlvosTopCatch.Alcancaveis(IReadOnlyList<Hunt>, double? nivel)`.
- Produces, shinies: o porte de `EXT/src/analysis/shinies.ts`, com `Shinies.DasSessoes(...)`, `LerShinyDex(JsonNode?)` e `NuncaCapturados(...)`, e os nomes e campos do TS em PascalCase.

- [ ] **Step 1: Porte os testes.**
  - Os 13 `it` de `EXT/tests/unit/topCatch.test.ts` cobrem semana, marcos, posição, rastreador e alvos.
  - Os 2 de `shinies.test.ts`.
  - Os valores de semana são os do fuso de Brasília, como no TS.
- [ ] **Step 2: Rode e veja falhar.** Comando: `--filter "TopCatchTests|ShiniesTests"`. Esperado: erro de compilação.
- [ ] **Step 3: Implemente.**
  - A comparação de semanas é ordinal sobre `"yyyy-MM-dd"`, como o `<` de string do TS.
  - A ordem dos alvos é nível crescente e, no empate, `string.CompareOrdinal` do slug.
  - O `localeCompare` do TS dá o mesmo resultado nos slugs ASCII. Registre essa premissa no ledger.
- [ ] **Step 4: Rode de novo.** Esperado: PASS.
- [ ] **Step 5: Commit** com `feat: domínio do Top Catch e shinies nativos`.

### Task 8: Caça do Top Catch

**Files:**
- Create: `PokeIdleDeck.Painel/Automacao/CacaTopCatch.cs`
- Test: `PokeIdleDeck.Painel.Tests/Automacao/CacaTopCatchTests.cs`

**Interfaces:**
- Consumes: `IContextoAutomacao`, `AlvoTopCatch`, `ResultadoViagem` e `AutoBallDex.PacoteAutoSet`.
- Produces:
  - `enum FaseCaca { AguardandoLista, Indo, Cacando, Concluido, SemVip }`;
  - `record StatusCaca(FaseCaca Fase, AlvoTopCatch? Alvo, long? Desde, int Restantes, IReadOnlyList<string> Pulados)`;
  - `record OpcoesCaca(Func<string?> Semana, Func<IReadOnlySet<string>, IReadOnlyList<AlvoTopCatch>?> Alvos, Func<long> LimiteMs, Action<string> Viajar, Func<bool> Ocupada, Func<ResultadoViagem?> UltimaViagem)`;
  - `class CacaTopCatch(IContextoAutomacao, OpcoesCaca)`, com `StatusCaca? Status`, `bool Ativa()`, `Reiniciar()`, `Pular(string)` e `Tique()`;
  - as constantes `EsperaReenvioBolaMs = 5000` e `FalhasParaPular = 2`.

- [ ] **Step 1: Porte os 9 `it` de `EXT/tests/unit/cacaTopCatch.test.ts`.**
- [ ] **Step 2: Rode e veja falhar.** Comando: `--filter CacaTopCatchTests`. Esperado: erro de compilação.
- [ ] **Step 3: Implemente igual ao `cacaTopCatch.ts`.** Para comparar `ResultadoViagem` (`v === this.viagemVista`), use `ReferenceEquals`, porque o record tem igualdade por valor.
- [ ] **Step 4: Rode de novo.** Esperado: PASS.
- [ ] **Step 5: Commit** com `feat: caça automática do Top Catch nativa`.

### Task 9: Serviço de automação

**Files:**
- Create: `PokeIdleDeck.Painel/Automacao/ServicoAutomacao.cs`
- Test: `PokeIdleDeck.Painel.Tests/Automacao/ServicoAutomacaoTests.cs`

**Interfaces:**
- Consumes: tudo o que as Tasks 1 a 8 produzem.
- Produces:
  - `record DependenciasAutomacao(...)`, com:
    - `Func<PreferenciasAutomacao> Preferencias`;
    - `Func<Jogador?> Jogador`;
    - `Postar Postar`;
    - `Func<KindCompra, long, double?> Preco`;
    - `Func<string, string?> MelhorDaHunt`;
    - `Func<IReadOnlyList<CandidataRotacao>> CandidatasRotacao`;
    - `Func<string, int?> EspeciePorNome`;
    - `Func<string, DestinoFarm?>? DestinoFarm`;
    - `Func<string?>? SemanaTopCatch`;
    - `Func<IReadOnlySet<string>, IReadOnlyList<AlvoTopCatch>?>? AlvosTopCatch`;
    - `Func<long> Agora`;
    - `ILogPainel Log`.
  - `record ModeloAutomacao(bool Ligada, bool Vip, StatusViagem? Viagem, ResultadoViagem? UltimaViagem, IReadOnlyList<RegistroComando> Comandos, DestinoFarm? Farm, StatusCaca? TopCatch)`.
  - `class ServicoAutomacao(DependenciasAutomacao)`, com:
    - `Emissor Emissor`;
    - `PedirTopCatch(bool ranking = false)`;
    - `PularHuntTopCatch(string)`;
    - `bool Viajar(string)` e `CancelarViagem()`;
    - `Tique()`;
    - `AoEventosBatalha(IEnumerable<JsonNode?>)`;
    - `AoResultado(int id, bool enviado, string? motivo)`;
    - `ModeloAutomacao Modelo()`.

- [ ] **Step 1: Porte `describe('serviço de automação')`** (`automacao.test.ts:651-757`). Acrescente `Excecao_num_modulo_nao_para_os_outros`:
  - `CandidatasRotacao` lança `InvalidOperationException`, com a rotação ligada, a reposição ligada e uma regra abaixo do mínimo;
  - depois de `Tique()`, existe um registro `shop.buy` e o log tem uma entrada `Erro` com a exceção e o contexto `modulo = "rotacao"`;
  - um segundo `Tique()` não lança.
- [ ] **Step 2: Rode e veja falhar.** Comando: `--filter ServicoAutomacaoTests`. Esperado: erro de compilação.
- [ ] **Step 3: Implemente o `Tique` na mesma ordem do `servicoAutomacao.ts:142-172`.**
  - Cada chamada de módulo vai num `Proteger(string modulo, Action a)`, que captura a exceção, registra ERROR com a exceção e segue.
  - O aviso da Torre sai uma vez por entrada.
  - `ModeloAutomacao.Vip` é `Jogador()?.Vip ?? false`.
- [ ] **Step 4: Rode de novo.** Esperado: PASS.
- [ ] **Step 5: Commit** com `feat: serviço de automação nativo`.

### Task 10: Automação e Top Catch em cada conta

**Files:**
- Modify: `PokeIdleDeck.Painel/Conta/AplicacaoConta.cs`
- Modify: `PokeIdleDeck.Painel/Conta/ServicoConta.cs`
- Modify: `PokeIdleDeck.Painel/Conta/ModeloConta.cs`
- Test: `PokeIdleDeck.Painel.Tests/Conta/AplicacaoContaAutomacaoTests.cs`
- Test: `PokeIdleDeck.Painel.Tests/Conta/ServicoContaAutomacaoTests.cs`

**Interfaces:**
- Consumes:
  - `ServicoAutomacao`, `PostadorSimulacao`, `RastreadorTopCatch`, `AlvosTopCatch`, `MapaDrops` e `Shinies`;
  - `Recomendacao.Estimar`, `LinhaRanking.MelhorPokemon` e `BancoConta.LerMeta`/`GravarMeta`.
- Produces, em `ModeloConta` (opcionais, padrão `null`):
  - `ModeloAutomacao? Automacao`;
  - `ModeloTopCatch? TopCatch`;
  - `ModeloShinies? Shinies`;
  - `PreferenciasAutomacao? PreferenciasAutomacao`;
  - `IReadOnlyList<ItemCompravel>? ItensCompraveis`.
- Produces, os tipos do Top Catch:
  - `record ModeloTopCatch(string Semana, int N, bool Estreia, long FimMs, (int Marco, int Faltam, IReadOnlyList<PremioMarco> Premios)? Proximo, PosicaoTopCatch? Posicao, long? RankingEm, bool ListaConhecida, IReadOnlyList<AlvoComNomes> Alvos, int Alcancaveis, double? NivelTreinador)`;
  - `record AlvoComNomes(AlvoTopCatch Alvo, IReadOnlyList<string> Nomes)`.
- Produces, em `AplicacaoConta`:
  - `ServicoAutomacao Automacao`;
  - `DestinoFarm? DestinoFarm(string item, int? tier)`;
  - `string? SemanaTopCatch()`;
  - `IReadOnlyList<AlvoTopCatch>? AlvosTopCatch(IReadOnlySet<string> pulados)`.
- Produces, em `ServicoConta` (cada ação enfileirada em `_acoes`, chamando `PublicarModelo()` no fim):
  - `SalvarPreferenciasAutomacao(PreferenciasAutomacao)`;
  - `Viajar(string slug)`;
  - `CancelarViagem()`;
  - `PedirTopCatch(bool ranking)`;
  - `PularHuntTopCatch(string slug)`.

- [ ] **Step 1: Escreva os testes.**
  - Em `AplicacaoContaAutomacaoTests`:
    - porte o `it('monta o mapa com o tier escolhido e acha a hunt para farmar um item')` (`EXT/tests/unit/aplicacao.test.ts:469`);
    - `TopCatch_vem_das_mensagens_topCatch_ranking_e_batalha`: um welcome com `topCatch: {s:"2026-11-29",n:2,r:0}` e level 50, mais uma resposta `topCatch` com `e: [["69",5],["1",9]]`, mais um `ranking` com uma linha `valor 30`, dão `Modelo().TopCatch` com `N == 2`, `Posicao.Pos == 2`, `ListaConhecida` e 2 alvos (os mesmos dados de `EXT/tests/unit/ui.test.tsx:960-1010`);
    - `Sem_jogador_nao_decide_nem_grava`: antes do welcome, `Automacao.Tique()` não lança e o histórico fica vazio.
  - Em `ServicoContaAutomacaoTests`, com o relógio falso e `Tique` como no 3a:
    - `Modo_simulacao_nunca_posta_comando_de_acao`: depois de ligar as preferências com rotação, reposição com regra, `BolaSemParar` e Top Catch, e dar welcome, eventos `morte` e 5 tiques, `postarNaPagina` só recebeu frames cujo `comando.t` está em `Comandos.DeLeitura`, e `Modelo.Automacao.Comandos` tem pelo menos um `Simulado`;
    - `Preferencias_gravadas_por_nick_no_meta`: salvar e reabrir a conta com o mesmo nick devolve as mesmas preferências;
    - `Troca_de_nick_recarrega_preferencias_e_reinicia_automacao`: o nick A tem `Ligada = true` gravado; quando entra o nick B, o modelo mostra `Ligada == false`, o histórico de comandos fica vazio e a viagem `null`;
    - `Salvar_sem_nick_nao_grava`.
- [ ] **Step 2: Rode e veja falhar.** Comando: `--filter "AplicacaoContaAutomacaoTests|ServicoContaAutomacaoTests"`. Esperado: erro de compilação.
- [ ] **Step 3: Ligue as dependências com as mesmas fontes de `EXT/src/content/index.tsx:243-273`.**
  - `Preco`: para bola, `Bolas[id].PriceGold`; para item, `ItensJogo[id].NpcPrice` e, sem ele, `CatalogoItens.Obter(id).NpcPrice`.
  - `MelhorDaHunt`: a linha do ranking do cache, pelo `MelhorPokemon.Id`.
  - `CandidatasRotacao`: as linhas do ranking com `Recomendacao.Estimar(l)` (valores e confiança).
  - `EspeciePorNome`: `CatalogoEspecies.IdPorNome`.
  - `DestinoFarm`: `DestinoFarm(item, prefs.OutlandTier)`.
- [ ] **Step 4: Ligue os eventos.**
  - `AoMudarEstado` chama `RastreadorTopCatch.AoEstado(estado.TopCatchBruto, …)`.
  - Mensagem `Ignorada` com `t` `topCatch` ou `ranking` vai para `AoResposta`/`AoRanking`.
  - Batalha chama `AoCapturaNova` para cada evento e `Automacao.AoEventosBatalha(ev)`.
- [ ] **Step 5: Ligue o `ServicoConta`.**
  - O tique de 1 s já existente chama `Automacao.Tique()`.
  - O `Postar` é um `PostadorSimulacao`, cujo `enviarLeitura` é `c => EnviarAsync(c)`, cujo `noLaco` é `a => _acoes.Writer.TryWrite(a)` e cujo `Resultado` vai para `Automacao.AoResultado`.
  - As preferências são lidas da `meta` quando o nick aparece ou muda; nesse momento a `AplicacaoConta` recria o `ServicoAutomacao`.
- [ ] **Step 6: Rode de novo.** Esperado: PASS. Rode também a suíte inteira: `dotnet test PokeIdleMulti.sln -c Release`. Esperado: 0 falhas.
- [ ] **Step 7: Commit** com `feat: automação nativa em simulação em cada conta`.

### Task 11: Aba Top Catch e "caçando X" na faixa

**Files:**
- Create: `PokeIdleDeck.Painel/Apresentacao/VistaTopCatch.cs`
- Create: `PokeIdleMulti/Painel/AbaTopCatch.cs`
- Modify: `PokeIdleMulti/Painel/FaixaResumo.cs`
- Modify: `PokeIdleMulti/PainelLateral.cs`
- Test: `PokeIdleDeck.Painel.Tests/Apresentacao/VistaTopCatchTests.cs`

**Interfaces:**
- Consumes: `ModeloConta.TopCatch`, `.Shinies` e `.Automacao.TopCatch`, além das ações `PedirTopCatch`, `PularHuntTopCatch` e `SalvarPreferenciasAutomacao` do `ServicoConta`.
- Produces:
  - `static string VistaTopCatch.TextoPremio(IReadOnlyList<PremioMarco>)`, porte de `AbaTopCatch.tsx:18-41`;
  - `static VistaTopCatch Montar(ModeloConta m, long agora)`, com quatro seções:
    - `Placar`, com as linhas de texto;
    - `Automacao`, com o estado da chave, o texto do status e se mostra "Pular esta";
    - `OndePegar`, com as linhas espécie, hunt e nível;
    - `Shinies`;
  - `static string? VistaTopCatch.Cacando(ModeloAutomacao?)`, que devolve o nome do alvo nas fases `Indo` e `Cacando` e `null` nas outras.

- [ ] **Step 1: Escreva os testes de `VistaTopCatchTests`, com o mesmo cenário da Task 10:**
  - os textos contêm `"2 espécies na semana"`, `"Próximo marco: 10 (faltam 8)"` e `"2º lugar"`;
  - antes da resposta `topCatch`, contêm `"Carregando do jogo a lista"`;
  - `OndePegar` tem uma linha que começa com `"Oddish"` e outra com `"Geodude"`;
  - `Cacando` devolve o nome do alvo na fase `Indo` e `null` em `Concluido`;
  - `Ligar_caca_desliga_farm`: a preferência gerada pela chave tem `TopCatch.Ligado == true` e `Farm.Ligado == false`, como no `ui.test.tsx:1012`.
- [ ] **Step 2: Rode e veja falhar.** Comando: `--filter VistaTopCatchTests`. Esperado: erro de compilação.
- [ ] **Step 3: Implemente a `VistaTopCatch` com os textos de `AbaTopCatch.tsx`.** Implemente a `AbaTopCatch` WinForms com `Pilha`/`Rotulo`/`Titulo` de `ControlesPainel.cs`:
  - "Atualizar" chama `PedirTopCatch(true)`;
  - a chave "Rodar as hunts até pegar cada espécie" salva as preferências;
  - "Pular esta" chama `PularHuntTopCatch`.
- [ ] **Step 4: Mostre "caçando X" na `FaixaResumo`** quando `VistaTopCatch.Cacando(...)` não for nulo, no mesmo lugar que a extensão (`Resumo.tsx:97-101`). Registre a aba em `PainelLateral` com a chave `"topcatch"`.
- [ ] **Step 5: Rode de novo.** Esperado: PASS. Depois, o build: `dotnet build PokeIdleMulti.sln -c Release`. Esperado: só os 3 avisos que já existiam.
- [ ] **Step 6: Commit** com `feat: aba Top Catch nativa`.

### Task 12: Aba Automação

**Files:**
- Create: `PokeIdleDeck.Painel/Apresentacao/VistaAutomacao.cs`
- Create: `PokeIdleMulti/Painel/AbaAutomacao.cs`
- Modify: `PokeIdleMulti/PainelLateral.cs`
- Test: `PokeIdleDeck.Painel.Tests/Apresentacao/VistaAutomacaoTests.cs`

**Interfaces:**
- Consumes: `ModeloConta.Automacao`, `.PreferenciasAutomacao` e `.ItensCompraveis`, além de `ServicoConta.SalvarPreferenciasAutomacao` e `CancelarViagem`.
- Produces:
  - `static VistaAutomacao Montar(ModeloConta m, long agora)`, com:
    - `AvisoSimulacao`, o texto fixo `"Modo simulação: a automação decide e registra, mas nada é enviado ao jogo até a próxima versão do Deck."`;
    - `SemVip`;
    - `TextoViagem`;
    - `OpcoesBolaCaidos`, com o primeiro item `"A mais barata que você tiver"` e depois `"{nome} ({preço})"`;
    - `LinhasReposicao`;
    - `Criterios`;
    - `Comandos`, com hora, resumo, origem e situação.
  - `static PreferenciasAutomacao Alternar(PreferenciasAutomacao p, string chave, bool valor)`, para as chaves `ligada`, `viagem`, `autoBallDex`, `bolaSemParar`, `melhorAtivo`, `reposicao`, `rotacao`, `farm` e `topCatch`.
  - `static PreferenciasAutomacao AlternarRegra(PreferenciasAutomacao p, KindCompra kind, long id, bool ligada)`, que acrescenta `RegraPadrao` ou remove a regra.
  - `static int Inteiro(string texto, int padrao)` e `double Decimal(string texto, double padrao)`, portes de `AbaAutomacao.tsx:84-93`.

- [ ] **Step 1: Escreva os testes.** Porte as asserções de `EXT/tests/unit/ui.test.tsx:267-…` (`it('liga a automação, viaja ao clicar numa hunt e configura a reposição')`) que tratam de texto e de preferência:
  - `"Sem VIP"` aparece com `Vip == false`;
  - `Alternar(p, "ligada", true).Ligada`;
  - `Alternar(p, "bolaSemParar", true)` faz a vista mostrar `"Lançar sem Parar"` e `"modo economia"`;
  - as opções da bola dos caídos são `["A mais barata que você tiver", "Poke Ball (150)"]`.

  Acrescente:
  - `Aviso_de_simulacao_sempre_presente`;
  - `Comando_simulado_aparece_como_simulado`;
  - `Ligar_farm_desliga_topcatch` e o inverso, com as mesmas regras de exclusão da extensão.
- [ ] **Step 2: Rode e veja falhar.** Comando: `--filter VistaAutomacaoTests`. Esperado: erro de compilação.
- [ ] **Step 3: Implemente a vista com os rótulos de `AbaAutomacao.tsx`.**
  - "Ligar automações".
  - "Viajar ao clicar numa hunt (aba Hunts)".
  - "Capturar espécies que faltam na pokédex".
  - "Arremessar sem parar".
  - "Trocar o ativo pelo melhor da hunt ao chegar".
  - "Ir para a melhor hunt liberada", com critério, reavaliar e margem.
  - "Comprar balls, poções e revives automaticamente", com a lista de itens compráveis, mínimo, alvo e reserva de gold.
  - Farm de item e tier da Outland.
  - O histórico dos 20 comandos.
- [ ] **Step 4: Implemente a `AbaAutomacao` WinForms.**
  - Cada mudança chama `SalvarPreferenciasAutomacao(Alternar(...))`.
  - Os campos numéricos validam com `Inteiro`/`Decimal` ao perder o foco.
  - O aviso de simulação fica no topo, com o tom de alerta.
  - Registre a aba em `PainelLateral` com a chave `"automacao"`.
- [ ] **Step 5: Rode de novo.** Esperado: PASS. Depois, o build. Esperado: só os 3 avisos que já existiam.
- [ ] **Step 6: Commit** com `feat: aba Automação nativa`.

### Task 13: Hunts com viagem e preferências

**Files:**
- Modify: `PokeIdleDeck.Painel/Apresentacao/VistaHunts.cs`
- Modify: `PokeIdleMulti/Painel/AbaHunts.cs`
- Test: `PokeIdleDeck.Painel.Tests/Apresentacao/VistaHuntsTests.cs`

**Interfaces:**
- Consumes: `ModeloConta.PreferenciasAutomacao`, `ModeloConta.Automacao.Viagem` e `ServicoConta.Viajar`.
- Produces:
  - `VistaHunts` deixa de usar a constante `MargemRecomendacao`. A margem passa a ser `Rotacao.MargemPct / 100`, e o critério da faixa e do card passa a ser `Rotacao.Criterio`. Sem preferências, valem os padrões (`Lucro`, 5).
  - `bool VistaHunts.PodeViajar`, verdadeiro quando `Ligada && Viagem && !NaTorre`.
  - `string? VistaHunts.TextoViagem`: `"Indo para {alvo} · tentativa {n}"` enquanto viaja.

- [ ] **Step 1: Escreva os testes.**
  - `Margem_vem_das_preferencias`: com `MargemPct = 50`, o card não recomenda trocar num cenário em que 5% recomendaria.
  - `Criterio_da_faixa_vem_das_preferencias`: com `Criterio = Xp`, a "Melhor hunt" usa XP/h.
  - `Ir_agora_desabilitado_sem_automacao_ligada`.
  - `Ir_agora_habilitado_com_automacao_e_viagem`.
- [ ] **Step 2: Rode e veja falhar.** Comando: `--filter VistaHuntsTests`. Esperado: os 4 novos falham, e os antigos continuam passando.
- [ ] **Step 3: Implemente.**
  - Na `AbaHunts`, "Ir agora" e o duplo clique numa linha chamam `ServicoConta.Viajar(slug)` quando `PodeViajar`.
  - A dica do botão desabilitado passa a ser `"Ligue a automação e a viagem na aba Automação"`.
  - `TextoViagem` aparece abaixo do card.
- [ ] **Step 4: Rode de novo.** Esperado: PASS.
- [ ] **Step 5: Commit** com `feat: viagem pela aba Hunts e critério da automação`.

### Task 14: Self-test, CHANGELOG e verificação final

**Files:**
- Modify: `PokeIdleMulti/DeckForm.Painel.cs`
- Modify: `CHANGELOG.md`

**Interfaces:**
- Consumes: as abas das Tasks 11 a 13.

- [ ] **Step 1: Acrescente `SelfTestTopCatchAsync` e `SelfTestAutomacaoAsync` ao self-test**, encadeados depois de `SelfTestHuntsAsync`. Eles:
  - abrem cada aba;
  - salvam `%TEMP%\PokeIdleDeck-topcatch.png` e `PokeIdleDeck-automacao.png`;
  - registram `OK`/`FALHOU` para:
    - a aba Top Catch desenhou o placar;
    - a aba Automação mostra o aviso de simulação;
    - nenhum frame de ação foi postado em nenhuma conta, contando os `postarNaPagina` com `t` fora de `Comandos.DeLeitura`.
- [ ] **Step 2: Rode o self-test.** Comando: `./PokeIdleMulti/bin/Release/net8.0-windows/PokeIdleMulti.exe --self-test`. Esperado: no relatório, as novas linhas em `OK`, e nenhum `FALHOU` além dos 2 de cabeçalho que já existiam. Abra as duas imagens e confira a forma das abas.
- [ ] **Step 3: Atualize o CHANGELOG** em "Não lançado", com a aba Top Catch, a aba Automação, o motor de automação em modo simulação e a viagem pela aba Hunts.
- [ ] **Step 4: Faça a verificação final.**
  - `dotnet test PokeIdleMulti.sln -c Release`: 0 falhas.
  - `dotnet format ... --verify-no-changes`, com a lista `--include` do 3a mais `PokeIdleDeck.Painel/Automacao/`: sem mudanças.
  - O build: só os 3 avisos que já existiam.
- [ ] **Step 5: Commit** com `docs: changelog e self-test da fase 3b`.
