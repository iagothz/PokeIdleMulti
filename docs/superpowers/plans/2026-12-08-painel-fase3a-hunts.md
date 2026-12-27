# Painel nativo — Fase 3a (Hunts e simulação) Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** O painel nativo ganha:

- a aba **Hunts**, com o ranking por XP/h ou Lucro/h e o card de recomendação;
- o simulador de combate e a calibração pelo ritmo real.

Junto, fecha o que a fase 2 deixou para depois:

- o item "Melhor hunt" na faixa de resumo;
- as notas da Sessão comparando com as outras hunts;
- a sugestão de pokémon pela simulação;
- a dica e o aviso do dia sazonal;
- o ritmo simulado na Meta antes de 5 min;
- o log "Resumo da sessão".

**Architecture:**

- Na biblioteca entram o simulador e as análises que dependem dele, portados um a um de `EXT/src/analysis/`, e o `ServicoSimulacao`, portado de `EXT/src/content/servicoSimulacao.ts`.
- A `AplicacaoConta` ganha o cache de análises da `Aplicacao` da extensão (`recalcularAnalises`): ranking, time simulado, melhor do tipo do dia e projeções. O modelo passa a levar o ranking.
- Um apresentador `VistaHunts` na biblioteca monta os textos da aba. A `AbaHunts` WinForms só desenha, como a `AbaSessao`.

**Tech Stack:** igual à fase 2. Nenhum pacote novo.

**Spec:** `docs/superpowers/specs/2026-12-08-painel-nativo-design.md`, seção "Fase 3".

**Fonte do porte:** `C:\Users\iagoz\source\repos\iagothz\pokeidle-helper`, chamada de `EXT/`.

- `EXT/tests/unit/*.test.ts` são o oráculo.
- Cada `it(...)` portado vira um `[Fact]` com o mesmo nome, em `Snake_Case` sem acento, e com os mesmos valores.

## Recorte da fase 3 (decisão do usuário, 2026-12-08)

A fase 3 da spec virou três planos:

- **3a (este):** Hunts, simulador e as pendências da fase 2.
- **3b:** Top Catch e o motor de automação completo, testado mas sem mandar comandos ao jogo.
- **3c:** o corte. Inclui a última versão da extensão, a trava por versão, a remoção da recompra do Deck e a importação das preferências. No fim do 3c, a automação nativa é ligada.

Neste plano, o que depende da automação fica de fora:

- **Clique numa hunt e "Ir agora" para viajar:** a linha e o botão aparecem, mas sem ação. O botão fica desabilitado, com a dica "Chega com a automação nativa". A viagem entra no 3b.
- **Critério e margem da recomendação:** vêm das preferências de automação (`rotacao.criterio` e `rotacao.margemPct`). Até o 3b, valem os padrões da extensão: critério `lucro` para a faixa e margem de 5%.
- **"caçando X" do Top Catch na faixa:** fica para o 3b.

Ficam para a fase 4, porque só aparecem nas abas Progresso e Economia:

- a curva por nível (`curvaNivel.ts`);
- o autocatch (`autocatch.ts`);
- os testes de `aplicacao.test.ts` que dependem deles (linhas 122, 154, 166 e 184).

O log "Resumo da sessão" sai sem o campo `curvaNivel`, que volta na fase 4.

## Global Constraints

- Todas as Global Constraints das fases 1 e 2 continuam valendo (`docs/superpowers/plans/2026-12-08-painel-fase1-base.md` e `…-fase2-sessao.md`).
- **Paridade de números:** o porte é fiel. As constantes são copiadas do TS, com os mesmos nomes em PascalCase:
  - `PODER_INVESTIDA` 30, `PODER_Z` 2800, `RECARGA_Z_MS` 60000, `INTERVALO_SELVAGEM_MS` 1400, `MULT_SAZONAL` 2 e `MAX_MOBS` 16;
  - `IV_MEDIO` 16.5, `MULT_HP_COMBATE` 12, `HP_COMBATE_MINIMO` 24, `STAB` 1.5, `MULT_SHINY` 3, `BONUS_POTENCIA` e `BANDAS_QUALIDADE`;
  - `AMOSTRA_CALIBRACAO_MS` 300000, `FATOR_MINIMO` 0.05 e `FATOR_MAXIMO` 20;
  - `MEIA_VIDA_PROJECAO_MS` e `AMOSTRA_CONFIANCA_ALTA_MS` 7200000, `DIVERGENCIA_ALTA` 0.15 e `DIVERGENCIA_MEDIA` 0.3;
  - `MEIA_VIDA_SESSAO_MS` 21600000, `MAX_CANDIDATOS_DO_DIA` 3 e `FOLGA_NIVEL_POKEMON` 5 (de `EXT/src/analysis/progressao.ts`).
- **Arredondamento:** `Math.round` do JS é `Js.Round` (metade para +∞), nunca `Math.Round` do .NET.
- **Ordenação:** `toSorted` do JS é estável, então o C# usa `OrderBy`/`ThenBy` do LINQ, que também é estável, nunca `List.Sort`.
- **Custo da análise:** o ranking simula todas as hunts e recalibra com todas as sessões. Ele roda no laço da conta, nunca na thread de UI.
  - Ele é recalculado quando chega um welcome, quando uma sessão é salva, quando a hunt muda e quando um bônus vence.
  - Um delta de `estado` só invalida o cache se o último cálculo tiver mais de 10 s.
  - A extensão recalcula a cada delta. Com 4 contas abertas, isso custaria CPU à toa. *(Escolha minha.)*
- **Filtros da aba Hunts:** ficam no `DeckConfig`, com os padrões de `EXT/src/shared/preferencias.ts`:
  - `PainelHuntsCriterio = "lucro"`, `PainelHuntsSoLiberadas = false`, `PainelHuntsComBonus = false`;
  - `PainelHuntsFonte = "estimativa"`, `PainelHuntsAvancado = false`.
- **Aviso sazonal confirmado:** "Entendi" grava o `desde` na `meta` do banco da conta, na chave `painel.sazonalVisto`.

## Review Focus

1. **Catálogo de espécies ausente ou atrasado.** Sem catálogo não há simulação. O ranking cai para "estimado" ou "teórico", e a aba mostra as hunts mesmo assim. Quando o catálogo chega, o próximo modelo já simula. Teste na Task 6.
2. **Sessão de pokémon que não está mais no time,** ou de hunt que sumiu do welcome. A projeção e a calibração pulam essa sessão sem lançar exceção. As outras sessões seguem contando. Teste na Task 4.
3. **Hunt com `especies` vazio, ou todas as espécies sem `bases` no catálogo.** O simulador devolve `null`, e a linha usa estimado ou teórico. A divisão por zero nunca vira `NaN` ou `Infinity` na tela. Teste na Task 1.
4. **Recalcular a cada delta de estado.** Durante a caça, os deltas chegam várias vezes por segundo. A análise não pode rodar a cada um. Teste na Task 6: 50 deltas em 5 s geram um cálculo só.
5. **Jogador sem nível ou sem pokémon ativo** (logo depois do welcome, ou com a conta no centro). Não há recomendação de "liberadas", a dica do tipo do dia não aparece, e nada lança exceção. Teste na Task 6.

---

### Task 1: Combate e simulador

**Files:**
- Create em `PokeIdleDeck.Painel/Analise/`, cada um portado do `.ts` de mesmo nome:
  - `Combate.cs`;
  - `Calibracao.cs`;
  - `Atacante.cs`;
  - `Simulador.cs`.
- Test: `PokeIdleDeck.Painel.Tests/Analise/CombateSimuladorTests.cs`.

**Interfaces:**
- Consumes:
  - `Especie`, `Golpe`, `Bases`, `CatalogoEspecies`, `Hunt`, `PokemonJogador` e `ParametrosCombate` (fases 1 e 2);
  - `Cadencia` (fase 1);
  - `Tipos.Efetividade` e `Taxas.Mediana` (fase 2).
- Produces:
  - `Combate.IvMedio`, `QualidadeMediaSelvagem`, `MultDeNascenca(double?, bool?)`, `StatsNoNivel(Bases, Ivs, double nivel, double qualidade, double mult)`, `HpDeCombate`, `EfetividadeNaHunt` e `DanoMedio(EntradaDano)`. `Ivs` é um record com os 6 stats anuláveis, ou um valor único.
  - `Atacante` (record com os campos do TS), `GolpeAlocavel`, `ResultadoEspecie` e `ResultadoSimulacao(double AbatesH, double TAbateMedioS, double AcoesPorAbateMedio, double? SegundosParaDesmaiar, IReadOnlyList<ResultadoEspecie> PorEspecie)`.
  - `Simulador.AlocarDps(...)` e `Simulador.SimularHunt(Atacante, Hunt, CatalogoEspecies, TabelaTipos, ParametrosCombate)`, que devolve `ResultadoSimulacao?`.
  - `Calibracao(double Fator, int Sessoes, Componentes? Componentes, AjustesCombate? Ajustes)`, mais `Calibracoes.Calibrar` e `Calibracoes.CalibrarComponentes`.
  - `AjustesCombate`: record só com os campos anuláveis do `Partial<ParametrosCombate>` usados aqui (`MultDanoExtra`, `DeslocamentoPorAbateS`, `EsperaPorOndaS`, `TipoSazonal` como `Talvez<string?>` e `EscudoSazonal`), com `Aplicar(ParametrosCombate)`.
  - `Atacantes.De(PokemonJogador, CatalogoEspecies)`, que devolve `Atacante?`.

- [ ] **Step 1: Portar os testes:** `combate.test.ts` (9), `simulador.test.ts` (11), `calibracao.test.ts` (5) e `atacante.test.ts` (3). Mais um teste novo:
  - `Hunt_sem_especies_ou_sem_bases_nao_simula` (Review Focus 3): para `especies: []` e para uma espécie fora do catálogo, `SimularHunt` devolve `null`.
- [ ] **Step 2:** rodar com `--filter "FullyQualifiedName~CombateSimulador"`. Expected: falha de compilação.
- [ ] **Step 3: Implementar.**
- [ ] **Step 4:** rodar. Expected: PASS.
- [ ] **Step 5: Commit:** `feat(painel): simulador de combate e calibração`

### Task 2: Projeção, dia sazonal e bike

**Files:**
- Create: `PokeIdleDeck.Painel/Analise/Projecao.cs` e `PokeIdleDeck.Painel/Analise/DiaSazonal.cs`.
- Modify:
  - `PokeIdleDeck.Painel/Analise/Bicicleta.cs`: ganha o `AjustarSessaoABike`.
  - `PokeIdleDeck.Painel/Conta/AplicacaoConta.cs`: o `FichaDe` privado passa a ser o `Projecao.FichaDe`.
- Test: `PokeIdleDeck.Painel.Tests/Analise/ProjecaoDiaSazonalTests.cs`.

**Interfaces:**
- Produces:
  - `ProjecaoSessao` e `ProjecaoHunt`, records com os campos do TS;
  - `Projecao.FichaDe`, `PokemonNaEpoca(Sessao, PokemonJogador?)`, `ProjetarSessao`, `PesoPorIdade` e `AgregarProjecoes`;
  - `MudancaSazonal(string De, string Para, long Desde)` e `EfeitoSazonal { Ganhou, Perdeu }`;
  - `DiaSazonal.Mudanca(IReadOnlyList<Sessao>, string? tipoAtual, long? fimDia)` e `DiaSazonal.EfeitoNoAtivo(IReadOnlyList<string>, MudancaSazonal)`;
  - `Bicicleta.AjustarSessaoABike(Sessao, double fatorAtual)`, que devolve uma cópia rasa e nunca altera a original.

- [ ] **Step 1: Portar os testes:** `projecao.test.ts` (6) e `diaSazonal.test.ts` (4). Mais um teste novo:
  - `Ajustar_a_bike_nao_altera_a_sessao_original`.
- [ ] **Step 2:** rodar com `--filter "FullyQualifiedName~ProjecaoDiaSazonal"`. Expected: falha de compilação.
- [ ] **Step 3: Implementar.**
- [ ] **Step 4:** rodar. Expected: PASS.
- [ ] **Step 5: Commit:** `feat(painel): projeção do histórico e dia sazonal`

### Task 3: Ranking e recomendação

**Files:**
- Create: `PokeIdleDeck.Painel/Analise/Ranking.cs` e `PokeIdleDeck.Painel/Analise/Recomendacao.cs`.
- Test: `PokeIdleDeck.Painel.Tests/Analise/RankingRecomendacaoTests.cs`.

**Interfaces:**
- Consumes: Tasks 1 e 2; `Taxas`, `Multiplicadores`, `DicasTipo` e `FormulasJogo` (fase 2).
- Produces:
  - `enum Fonte { Real, RealPoucaAmostra, Simulado, Estimado, Teorico }`, `enum Criterio { Lucro, Xp }` e `enum BaseRanking { Simulacao, Medido, Projecao }`.
  - `ValoresRanking(double XpH, double XpTimeH, double GoldH, double? LucroH)`. O nome difere do `ValoresHunt` que já existe no `ModeloConta`.
  - `LinhaRanking`, `Medido`, `ProjecaoLinha`, `ResumoSimulacao`, `EntradaRanking` e `ResultadoRanking`, records com os campos do TS. Os simuladores da entrada são `Func<Hunt, ResultadoSimulacao?>?`.
  - `Ranking.Montar(EntradaRanking)`, `ValoresDaLinha`, `ValorDaLinha` e `Ordenar`.
  - `Confianca { Alta, Media, Baixa }`, `Estimativa` e `RecomendacaoHunt`, que é o `Recomendacao` do TS.
  - `Recomendacoes.Estimar`, `ValorEstimado` e `Recomendar(IReadOnlyList<LinhaRanking>, string? huntAtual, Criterio, double? nivelTreinador, double margem, bool comBonus = true)`.
- **Motivos:** os textos em `motivosDe` usam o `Formatar` da fase 2. Para o `toLocaleString('pt-BR', { maximumFractionDigits: 1 })` entra um `Formatar.AteUmaCasa(double)` novo, com teste: 1.25 → "1,3", 2 → "2" e 1234.5 → "1.234,5". O `Formatar.Fracao` existente tem 2 casas fixas e não serve.

- [ ] **Step 1: Portar os testes:** o `describe('ranking de hunts')` de `analise.test.ts` (11) e `recomendacao.test.ts` (7).
- [ ] **Step 2:** rodar com `--filter "FullyQualifiedName~RankingRecomendacao"`. Expected: falha de compilação.
- [ ] **Step 3: Implementar.**
- [ ] **Step 4:** rodar. Expected: PASS.
- [ ] **Step 5: Commit:** `feat(painel): ranking de hunts e recomendação`

### Task 4: ServicoSimulacao

**Files:**
- Create: `PokeIdleDeck.Painel/Conta/ServicoSimulacao.cs`.
- Test: `PokeIdleDeck.Painel.Tests/Conta/ServicoSimulacaoTests.cs`.

**Interfaces:**
- Consumes: Tasks 1–3; `EstadoJogo` (fase 1).
- Produces: `sealed class ServicoSimulacao(Func<EstadoJogo> estado, Func<CatalogoEspecies?> especies)`. Os dois são `Func` porque a `AplicacaoConta` troca o estado no `ReiniciarPagina` e recebe os catálogos depois. Métodos:
  - `Func<Hunt, ResultadoSimulacao?>? SimuladorPara(PokemonJogador, AjustesCombate? = null)`;
  - `double FatorBikeAtual()`;
  - `Calibracao? Calibracao(IReadOnlyList<Sessao>)`;
  - `ProjecaoSessao? Projetar(Sessao, Calibracao?, PokemonJogador? para = null)`;
  - `IReadOnlyList<AnaliseDeHunt> MelhoresHunts(PokemonJogador, IReadOnlyList<Hunt>, string criterio, int limite, Calibracao?, Multiplicadores)`, com `criterio` igual a `"xp"` ou `"gold"`;
  - `IReadOnlyList<PokemonJogador> Equipe(Jogador)`;
  - `IReadOnlyList<AnaliseDoPokemon> AnalisarTime(Hunt, IReadOnlyList<PokemonJogador>, Calibracao?, Multiplicadores)`.
- `AnaliseDoPokemon` e `AnaliseDeHunt` são records com os campos do TS.

- [ ] **Step 1: Portar os testes:** `servicoSimulacao.test.ts` (9). Mais um teste novo:
  - `Sessao_de_pokemon_fora_do_time_ou_de_hunt_sumida_e_pulada` (Review Focus 2). Três sessões: uma de pokémon fora do time, uma de hunt fora do welcome e uma válida. `Calibracao` usa só a válida. `Projetar` devolve `null` nas duas primeiras, sem exceção.
- [ ] **Step 2:** rodar com `--filter "FullyQualifiedName~ServicoSimulacao"`. Expected: falha de compilação.
- [ ] **Step 3: Implementar.**
- [ ] **Step 4:** rodar. Expected: PASS.
- [ ] **Step 5: Commit:** `feat(painel): serviço de simulação da conta`

### Task 5: Fixture de paridade do ranking

**Files:**
- Create:
  - `PokeIdleDeck.Painel.Tests/Fixtures/ranking-extensao.json`;
  - `PokeIdleDeck.Painel.Tests/Fixtures/ranking-sessoes.json`, com 4 sessões salvas, entre elas uma de outro pokémon e uma em dia sazonal diferente.
- O script gerador fica no scratchpad da sessão, como na fase 2, e não é versionado.

**Interfaces:**
- Produces: o JSON esperado, saído da `Aplicacao` real da extensão. Entrada:
  - o `welcome.json` e a `batalha-bellsprout.json` de `Fixtures/`, mais `ranking-sessoes.json` como histórico;
  - o catálogo de teste (`CatalogoTests.Catalogos()`);
  - `agora` fixo.
- O JSON tem:
  - `ranking`: para cada linha, `slug`, `fonte`, `xpH`, `lucroH`, `abatesH`, `sessoes`, `medido.msAtivo` e `projecao.abatesH`;
  - `fatorEficiencia` e `calibracao.fator`;
  - `sessao.referencia.outras` e `sessao.sugestao.id`;
  - `sazonal.doTipo` e `sazonal.mudanca`;
  - `recomendacao`, de `recomendar` com critério `lucro` e margem 0.05: `melhor.slug`, `ganho` e `vale`.

- [ ] **Step 1:** montar o gerador com esbuild e `--alias:ext=…/pokeidle-helper/src`, rodar e gravar os dois arquivos.
- [ ] **Step 2:** conferir à mão que o JSON tem pelo menos uma linha de cada fonte presente: `real` ou `real-pouca-amostra`, `simulado` e uma com `projecao`. Senão, ajustar as sessões e gerar de novo.
- [ ] **Step 3: Commit:** `test(painel): fixture de paridade do ranking gerada pela extensão`

### Task 6: AplicacaoConta com análises em cache

**Files:**
- Modify:
  - `PokeIdleDeck.Painel/Conta/AplicacaoConta.cs`;
  - `PokeIdleDeck.Painel/Conta/ModeloConta.cs`.
- Test: `PokeIdleDeck.Painel.Tests/Conta/AplicacaoContaAnalisesTests.cs`.

**Interfaces:**
- Consumes: Tasks 1–5.
- Port de `EXT/src/content/aplicacao.ts`:
  - `recalcularAnalises`, `calcularProjecoes`, `melhorDoTipoDoDia`, `rankingAtual`, `referenciaDaHunt` (agora com `outras`) e `logarResumo`;
  - o trecho `sugestao` do `modelo()`;
  - o ritmo `simulado` do `montarProgresso`, usado pela Meta do treinador abaixo de 5 min;
  - `mudanca`, `efeitoAtivo` e `doTipo` do `montarSazonal`.
- Produces:
  - `ModeloConta` ganha `ResultadoRanking? Ranking`, `double? NivelTreinador`, `RecomendacaoHunt? Recomendacao` e `MudancaSazonal? AvisoSazonal`.
    - `Recomendacao` usa critério `Lucro` e margem 0.05 até o 3b.
    - `AvisoSazonal` vem nulo se o `desde` dele já estiver em `painel.sazonalVisto`.
  - `ModeloSazonal` ganha `MudancaSazonal? Mudanca`, `EfeitoSazonal? EfeitoAtivo` e `DoTipoDoDia? DoTipo`. `DoTipoDoDia` é um record com os campos do TS.
  - `ModeloSessao.Sugestao` passa a seguir a regra completa do TS: a simulação do time primeiro e a do tipo como reserva.
  - `ResumoFaixa` ganha `RecomendacaoHunt? MelhorHunt`, que só vem preenchido quando `Vale` é verdadeiro.
  - `void ConfirmarAvisoSazonal(long desde)`: grava `painel.sazonalVisto`.
  - O log `"Resumo da sessão"` sai ao fechar a sessão, com os campos do `montarResumoSessao` menos `curvaNivel`. Ele sai em `Info`, sem nada sensível. Uma exceção ao montar o resumo vira `Error` com stack e não impede a gravação da sessão.
- **Cache:** é invalidado como em "Custo da análise", nas Global Constraints. O `agora` vem do `Func<long>` do construtor, para o teste controlar os 10 s.

- [ ] **Step 1: Testes.**
  - Portar de `aplicacao.test.ts`:
    - do `describe('Aplicacao com simulação de combate')`, os `it` das linhas 80, 92, 111 e 190;
    - do `describe('Aplicacao: logs para diagnóstico')`, o `it` da linha 209, sem o `curvaNivel`;
    - o `describe('Aplicacao: troca do dia sazonal')` inteiro (364, 390 e 413);
    - o `describe('Aplicacao: projeção do histórico')` inteiro (506 e 537).
  - Novos:
    - `Ranking_bate_com_a_extensao`: confere cada campo de `ranking-extensao.json` com tolerância de 1e-9 relativa.
    - `Sem_catalogo_o_ranking_usa_estimado_ou_teorico_e_simula_quando_o_catalogo_chega` (Review Focus 1).
    - `Deltas_de_estado_em_rajada_recalculam_uma_vez_a_cada_10s` (Review Focus 4). O teste conta os cálculos por um contador `internal int CalculosDeAnalise`.
    - `Sem_nivel_ou_sem_ativo_o_modelo_sai_sem_recomendacao_de_liberadas_nem_dica_do_tipo` (Review Focus 5).
    - `Aviso_sazonal_confirmado_nao_volta_e_fica_no_banco`.
    - `Meta_do_treinador_usa_o_ritmo_simulado_antes_de_5_min`. Antes de 5 min, `Meta.MsAte` vem do `cacheTime` do ativo, e não nulo. Este teste substitui a parte "abaixo de 5 min fica nulo" do teste `Eta_da_meta_so_usa_o_ritmo_da_sessao_depois_de_5_minutos_ativos` da fase 2, que é ajustado.
- [ ] **Step 2:** rodar com `--filter "FullyQualifiedName~AplicacaoConta"`. Expected: os novos falham.
- [ ] **Step 3: Implementar.**
- [ ] **Step 4:** rodar a suíte inteira. Expected: PASS.
- [ ] **Step 5: Commit:** `feat(painel): ranking, sugestão e dia sazonal no modelo da conta`

### Task 7: Apresentação da aba Hunts e pendências da Sessão

**Files:**
- Create: `PokeIdleDeck.Painel/Apresentacao/VistaHunts.cs`.
- Modify: `PokeIdleDeck.Painel/Apresentacao/VistaSessao.cs`.
- Test:
  - `PokeIdleDeck.Painel.Tests/Apresentacao/VistaHuntsTests.cs`;
  - `PokeIdleDeck.Painel.Tests/Apresentacao/VistaSessaoTests.cs`.

**Interfaces:**
- Consumes: `ModeloConta` (Task 6) e `Recomendacoes` (Task 3).
- Produces:
  - `FiltrosHunts(Criterio Criterio, bool SoLiberadas, bool ComBonus, string Fonte, bool Avancado)`. `Fonte` é `"estimativa"`, `"simulacao"`, `"medido"` ou `"projecao"`.
  - `VistaHunts.Montar(ModeloConta?, FiltrosHunts)`, que devolve um `VistaHunts` com:
    - `Vazio`: "O ranking aparece depois do login no jogo.";
    - `CardRecomendacao`: título, valores, selo de confiança, motivos e se `Vale`;
    - `Linhas`: até 60;
    - os textos do bloco Avançado;
    - o aviso "O nível do treinador ainda não foi identificado; mostrando todas as hunts.";
    - o rodapé "* gold bruto: sem dados de consumo para descontar ainda.";
    - `Texto()` para o autoteste.
  - `LinhaHuntVista(string Slug, string Nome, string Nivel, bool Atual, string Segunda, string Valor, double Nota, double FracaoBarra, string? Delta, bool DeltaPositivo, string Confianca, string? Time, string Dica, Classificacao Tipo, bool Perigo)`.
  - `VistaHunts.TextoGanho(double?)` e `VistaHunts.RotuloConfianca`.
  - `VistaSessao`:
    - `Faixa` ganha o 5º item, `"Melhor hunt"` com `"{nome} {ganho}"`, só quando `Resumo.MelhorHunt` vem preenchido;
    - as notas dinâmicas usam `Referencia.Outras`;
    - entra a dica do tipo do dia, com o texto de `AbaSessao.tsx:336-354`, sem o botão "Ver na aba Time", que é da fase 4;
    - entra `TextoAvisoSazonal(MudancaSazonal, EfeitoSazonal?, string? nomeAtivo)`, com o texto de `Painel.tsx:738-752`.
- **Textos:** são os do TSX (`Painel.tsx:197-449` e `Resumo.tsx:10-182`), com a mesma pontuação e os mesmos sufixos.

- [ ] **Step 1: Testes.**
  - Portar de `ui.test.tsx` as asserções de texto da aba Hunts do teste da linha 328 (ranking) e a parte Hunts do teste da linha 593 (XP Share no time).
  - Novos:
    - `Linhas_filtradas_por_fonte_e_ordenadas_com_desempate_por_nivel`;
    - `So_liberadas_esconde_acima_do_nivel_e_sem_nivel_mostra_aviso`;
    - `Card_diz_ja_esta_va_para_ou_empate`, com os três títulos;
    - `Faixa_mostra_melhor_hunt_so_quando_vale`;
    - `Nota_da_sessao_compara_com_as_outras_hunts`;
    - `Aviso_sazonal_com_efeito_ganhou_perdeu_e_neutro`.
- [ ] **Step 2:** rodar com `--filter "FullyQualifiedName~Apresentacao"`. Expected: falha de compilação.
- [ ] **Step 3: Implementar.**
- [ ] **Step 4:** rodar. Expected: PASS.
- [ ] **Step 5: Commit:** `feat(painel): textos da aba Hunts e pendências da Sessão`

### Task 8: Aba Hunts e ajustes da Sessão (WinForms)

**Files:**
- Create: `PokeIdleMulti/Painel/AbaHunts.cs`.
- Modify:
  - `PokeIdleMulti/Painel/FaixaResumo.cs`: 5º item, que só aparece com valor; com ele, as colunas passam de 4 para 5.
  - `PokeIdleMulti/Painel/AbaSessao.cs`: a dica do tipo do dia, um label reaproveitado.
  - `PokeIdleMulti/PainelLateral.cs`:
    - a aba `hunts` hospeda a `AbaHunts`;
    - um aviso sazonal entre o status e a faixa, com o botão "Entendi";
    - eventos `FiltrosHuntsAlterados` e `AvisoSazonalConfirmado`;
    - `TextoDaAbaHunts` para o autoteste.
  - `PokeIdleMulti/DeckForm.Painel.cs`: liga os filtros ao `DeckConfig` e o "Entendi" ao `ServicoConta.ConfirmarAvisoSazonal` da conta selecionada.
  - `PokeIdleDeck.Painel/Conta/ServicoConta.cs`: `ConfirmarAvisoSazonal(long desde)`, como ação na fila do laço.
  - `PokeIdleMulti/DeckConfig.cs`: os 5 filtros das Global Constraints.

**Interfaces:**
- Consumes: `VistaHunts` e `VistaSessao` (Task 7).
- A `AbaHunts` segue o padrão da `AbaSessao`:
  - controles reaproveitados e uma `Pilha` com ordem própria;
  - `ListView` owner-draw com uma barra de fração na coluna do valor, colorida por `CoresNota`;
  - a tabela só é repreenchida quando o conteúdo muda;
  - as larguras só são reatribuídas quando mudam, o que fecha o minor da fase 2 sobre cintilação nas tabelas.
- Os controles da aba:
  - segmentado XP/h e Lucro/h, em dois `RadioButton` com `Appearance.Button`;
  - checkbox "só as liberadas";
  - grupo "Avançado" recolhível, com o combo "Base" e o checkbox "simular com bônus ativos atualmente";
  - card de recomendação, com o botão "Ir agora" desabilitado.
- O `ServicoConta.ConfirmarAvisoSazonal` publica o modelo em seguida, como o `DefinirMetaTreinador`.

- [ ] **Step 1: Teste:** `Confirmar_aviso_sazonal_grava_no_banco_da_conta_e_publica_o_modelo`, em `ServicoContaTests`.
- [ ] **Step 2:** rodar. Expected: falha de compilação.
- [ ] **Step 3: Implementar o serviço e a UI.**
- [ ] **Step 4:** `dotnet build PokeIdleMulti.sln -c Release`. Expected: sem warnings novos. Depois, a suíte inteira. Expected: PASS.
- [ ] **Step 5: Commit:** `feat(painel): aba Hunts e aviso do dia sazonal`

### Task 9: Autoteste das Hunts

**Files:**
- Modify: `PokeIdleMulti/DeckForm.Painel.cs` (`SelfTestSessaoAsync` ou um `SelfTestHuntsAsync` novo).

Verificações novas:

- [ ] `painel: a aba Hunts lista as hunts do welcome, sem catálogo, com o card de recomendação`. O welcome fingido traz 3 hunts. O texto da aba tem os 3 nomes e "XP/h" ou "Lucro/h".
- [ ] `painel: trocar o critério para XP/h reordena a aba e fica salvo no deck.json`.
- [ ] `painel: o aviso do dia sazonal aparece e some com "Entendi"`. São dois welcomes com `diaSazonal` diferente e uma sessão salva no dia anterior.
- [ ] A imagem `%TEMP%\PokeIdleDeck-hunts.png` é salva para conferência visual, como a da Sessão.
- [ ] Rodar o autoteste. Expected: as 117 de antes mais as 3 novas OK, e só as 2 falhas antigas do cabeçalho.
- [ ] **Commit:** `test(painel): autoteste da aba Hunts`

### Task 10: Documentação, CHANGELOG e verificação lado a lado

**Files:**
- Modify:
  - `README.md`, seção "▤ Painel nativo": a aba Hunts e o que já mudou na Sessão;
  - `CHANGELOG.md`, em `[Não lançado]`.

- [ ] **Step 1: Escrever.**
- [ ] **Step 2: Rodar tudo:** testes, build, `dotnet format --verify-no-changes` (com `--include` nas pastas das bibliotecas e nos arquivos do Deck tocados) e o autoteste.
- [ ] **Step 3: Verificação lado a lado** (critério de aceite; quem faz é o usuário, com a extensão ligada).
  - Na mesma conta, comparar a aba Hunts da extensão com a nativa: as 5 primeiras hunts, o valor de cada uma e o card de recomendação.
  - Fazer isso em XP/h e em Lucro/h.
  - Diferenças só de arredondamento são aceitas.
- [ ] **Step 4: Commit:** `docs: painel nativo fase 3a no README e CHANGELOG`
