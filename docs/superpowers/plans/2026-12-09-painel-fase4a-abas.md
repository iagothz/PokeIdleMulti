# Painel nativo, fase 4a: Progresso, Time, Economia, Drops, Bestiário e Histórico — plano de implementação

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Portar para o Deck as seis abas analíticas que ainda estão só na extensão, com as análises e os testes delas.

**Architecture:** Cada análise TypeScript vira uma classe estática em `PokeIdleDeck.Painel/Analise`, com os testes vitest portados para xUnit com os mesmos valores. A `AplicacaoConta` monta um modelo por aba dentro de `ModeloConta` (propriedades `init`, como na 3b). Cada aba tem uma `Vista*` testável em `Apresentacao` e um controle WinForms fino em `PokeIdleMulti/Painel`.

**Tech Stack:** .NET 8, WinForms, xUnit, Microsoft.Data.Sqlite (já fixados).

**Spec:** `docs/superpowers/specs/2026-12-08-painel-nativo-design.md`, seção "Fase 4". O oráculo de cada regra é o código e os testes da extensão em `EXT = C:\Users\iagoz\source\repos\iagothz\pokeidle-helper`.

## Global Constraints

- Tradução fiel: mesmas fórmulas, textos e limites da extensão; melhorias ficam para depois (spec, "Não-objetivos").
- Nada de processamento na thread de UI: os modelos são montados no laço da conta e a UI só desenha (spec, "Anti-objetivos").
- Sem comentários no código; logs sem dados sensíveis; TDD.
- `TreatWarningsAsErrors` na biblioteca; build do app só com os 3 avisos que já existiam; `dotnet format --verify-no-changes` limpo.
- Análises pesadas (bestiário, histórico, drops) são calculadas sob demanda pela aba aberta, com cache invalidado como o `_cacheRanking` (spec, "Desempenho com 4 contas").

## Review Focus

1. **Conta sem nenhuma sessão gravada e antes do welcome:** cada aba mostra o texto de vazio da extensão, sem exceção. Testes `*_sem_welcome_mostra_vazio` em cada `Vista*Tests`.
2. **Ritmos zero, NaN ou infinitos** (sessão de 0 ms, hunt sem abates): textos viram "—", nada de "NaN" ou "∞". Testes nas vistas de Progresso e Economia.
3. **Listas grandes** (centenas de sessões e de espécies): as vistas limitam as linhas como a extensão (`slice`), e a montagem roda fora da UI.
4. **Controles WinForms disparando eventos ao serem preenchidos** (ComboBox, CheckBox): ignorados durante o preenchimento, como nas abas da 3b.
5. **Farm de item pela aba Drops** liga o farm nas preferências da automação e respeita a exclusão com o Top Catch.

---

### Task 1: Progressão e curva de nível

**Files:** Create `PokeIdleDeck.Painel/Analise/CurvaNivel.cs`; modify `Analise/Progressao.cs`; tests `PokeIdleDeck.Painel.Tests/Analise/CurvaNivelTests.cs` e `ProgressaoTests.cs`.

**Interfaces:**
- Produces: `Progressao.PokemonsTravados`, `Progressao.ProgressoEvolucao`, `Progressao.CustoRefino` (porte de `EXT/src/analysis/progressao.ts:108-162`); `CurvaNivel.TrechosDaHunt`, `CurvaNivel.AjustarCurvaNivel`, `CurvaNivel.EtaPelaCurva` e o resto do que `EXT/src/analysis/curvaNivel.ts` exporta.

- [ ] Porte os `it` de `EXT/tests/unit/progressao.test.ts` que cobrem essas funções e todo `EXT/tests/unit/curvaNivel.test.ts`; rode e veja falhar (compilação).
- [ ] Implemente; rode `--filter "CurvaNivelTests|ProgressaoTests"`: PASS.

### Task 2: Aba Progresso

**Files:** Create `Apresentacao/VistaProgresso.cs`, `PokeIdleMulti/Painel/AbaProgresso.cs`; modify `Conta/AplicacaoConta*.cs`, `Conta/ModeloConta.cs`, `PokeIdleMulti/PainelLateral.cs`; test `Apresentacao/VistaProgressoTests.cs`.

**Interfaces:**
- Produces: `ModeloConta.Progresso` (`ModeloProgresso`, porte de `EXT/src/content/aplicacao.ts:208-230` e `montarProgresso`/`curvaDaHunt`, linhas 729-800); `VistaProgresso.Montar(ModeloConta, long agora, IReadOnlyDictionary<string,int> metas)` com os textos de `EXT/src/ui/AbaProgresso.tsx`.

- [ ] Testes: porte os `it` de `EXT/tests/unit/ui.test.tsx` e `aplicacao.test.ts` sobre a aba Progresso (treinador, ativo, evolução, refino, travados, XP Share e curva); acrescente `Progresso_sem_welcome_mostra_vazio` e `Ritmo_zero_vira_traco`.
- [ ] Implemente o modelo, a vista e a aba; registre a chave `"progresso"`.
- [ ] Rode `--filter VistaProgressoTests` e a suíte: PASS.

### Task 3: Aba Time e time por elementos

**Files:** Create `Analise/TimeElementos.cs`, `Apresentacao/VistaTime.cs`, `PokeIdleMulti/Painel/AbaTime.cs`; tests `Analise/TimeElementosTests.cs`, `Apresentacao/VistaTimeTests.cs`.

**Interfaces:**
- Produces: `TimeElementos.Montar(...)` (porte de `EXT/src/analysis/timeElementos.ts`); `ModeloConta.Time` (`AnaliseTime` de `aplicacao.ts:194-200`, a partir do `_cacheTime` já existente); `AplicacaoConta.TimeElementos(int nivelMinimo)`; `ServicoConta` expõe `MelhoresHuntsPara` e `TimeElementos` por pedido assíncrono no laço da conta; `VistaTime` com os textos de `EXT/src/ui/AbaTime.tsx` e `TimePorElementos.tsx`.

- [ ] Porte `EXT/tests/unit/timeElementos.test.ts` e os `it` da aba Time de `ui.test.tsx`; acrescente `Time_sem_welcome_mostra_vazio`.
- [ ] Implemente; registre a chave `"time"`; rode os filtros e a suíte: PASS.

### Task 4: Economia, autocatch e calibração de captura

**Files:** Create `Analise/CalibracaoCaptura.cs`, `Analise/Economia.cs`, `Analise/Autocatch.cs`, `Conta/ServicoEconomia.cs`; tests correspondentes.

**Interfaces:**
- Produces: portes de `EXT/src/analysis/calibracaoCaptura.ts`, `economia.ts`, `autocatch.ts` e `EXT/src/content/servicoEconomia.ts`; `ModeloConta.Economia` montado como `montarEconomiaAtual` (`aplicacao.ts`, junto da linha 690).

- [ ] Porte `calibracaoCaptura.test.ts`, `economia.test.ts`, `autocatch.test.ts` e `servicoEconomia.test.ts`; veja falhar.
- [ ] Implemente; rode os filtros: PASS.

### Task 5: Aba Economia

**Files:** Create `Apresentacao/VistaEconomia.cs`, `PokeIdleMulti/Painel/AbaEconomia.cs`; test `Apresentacao/VistaEconomiaTests.cs`.

- [ ] Testes com os textos de `EXT/src/ui/AbaEconomia.tsx` (e os `it` de `ui.test.tsx` dessa aba), mais `Economia_sem_welcome_mostra_vazio` e `Taxa_nao_finita_vira_traco`.
- [ ] Implemente; registre a chave `"economia"`; PASS.

### Task 6: Aba Drops

**Files:** Modify `Analise/MapaDrops.cs`; create `Apresentacao/VistaDrops.cs`, `PokeIdleMulti/Painel/AbaDrops.cs`; tests `Analise/MapaDropsTests.cs`, `Apresentacao/VistaDropsTests.cs`.

**Interfaces:**
- Produces: `MapaDrops.MapaPorItem`, `MapaDrops.ItensDoMapa` e `VistaDrops.OrdenarOnde` (portes de `EXT/src/analysis/drops.ts:184-245` e `EXT/src/ui/AbaDrops.tsx:101`); `AplicacaoConta.Drops(int? tier)` → `ModeloDrops` (`aplicacao.ts:1128`); "Farmar este item" salva `Farm = (true, chave, nome)` e desliga o Top Catch, como `VistaAutomacao.Alternar(p, "farm", true)`.

- [ ] Porte os `it` de `drops.test.ts` adiados na 3b (`mapaPorItem`, `ordenarOnde`) e os da aba Drops de `ui.test.tsx`; acrescente `Farmar_item_desliga_topcatch`.
- [ ] Implemente; registre a chave `"drops"`; PASS.

### Task 7: Aba Bestiário

**Files:** Create `Analise/Bestiario.cs`, `Apresentacao/VistaBestiario.cs`, `PokeIdleMulti/Painel/AbaBestiario.cs`; tests.

- [ ] Porte `EXT/tests/unit/bestiario.test.ts` e os `it` da aba de `ui.test.tsx` (inclui `textoBp`); acrescente `Bestiario_sem_welcome_mostra_vazio`.
- [ ] Implemente (`AplicacaoConta.Bestiario()`, porte de `aplicacao.ts:1237`); registre a chave `"bestiario"`; PASS.

### Task 8: Aba Histórico

**Files:** Create `Analise/Historico.cs`, `Analise/DetalheSessao.cs`, `Apresentacao/VistaHistorico.cs`, `PokeIdleMulti/Painel/AbaHistorico.cs`; tests.

**Interfaces:**
- Produces: portes de `EXT/src/analysis/historico.ts` e `detalheSessao.ts`; `AplicacaoConta.Historico(string? slug, int? limite)` e `DetalheSessao(string id)` (`aplicacao.ts:1255-1297`); vista com os textos da função `AbaHistorico` de `EXT/src/ui/Painel.tsx:567-760` (filtro por hunt, tabela, detalhe da sessão).

- [ ] Porte `historico.test.ts`, `detalheSessao.test.ts` e os `it` do Histórico em `ui.test.tsx`; acrescente `Historico_sem_sessoes_mostra_vazio`.
- [ ] Implemente; registre a chave `"historico"`; PASS.

### Task 9: Self-test, CHANGELOG e verificação

- [ ] Acrescente ao self-test uma verificação por aba nova (abre a aba depois de um welcome e de uma batalha fingida, confere um texto-chave e salva `%TEMP%\PokeIdleDeck-<aba>.png`).
- [ ] CHANGELOG em "Não lançado".
- [ ] `dotnet test PokeIdleMulti.sln -c Release` com 0 falhas; `dotnet format` limpo (acrescente `PokeIdleMulti/Painel/` já incluso); build só com os avisos antigos; self-test sem `FALHOU` novos.
- [ ] Commit `feat: painel nativo fase 4a com Progresso, Time, Economia, Drops, Bestiário e Histórico`.
