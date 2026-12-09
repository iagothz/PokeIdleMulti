# Painel nativo — Fase 2 (Sessão e resumo) Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** O painel nativo passa a medir a sessão de caça de cada conta, como a extensão faz, e a mostrar:

- a aba **Sessão**;
- a **faixa de resumo** no topo do painel, com XP/h, Lucro/h, Autonomia e Meta;
- as sessões gravadas no banco da conta.

**Architecture:**

- Na biblioteca `PokeIdleDeck.Painel` entram três grupos de porte:
  - domínio da sessão: eventos de batalha, `RastreadorSessao`, fases e coleta detalhada;
  - análises que a aba usa: taxas, autonomia, metas, progressão, multiplicadores, tipos e dano recebido;
  - formatação e tons de nota.
- Uma `AplicacaoConta` porta o pedaço da `Aplicacao` da extensão que cuida da sessão: o ciclo de vida, a gravação e o modelo. O `ServicoConta` a dirige no seu laço, fora da thread de UI, e publica o modelo no `Instantaneo`.
- No WinForms entram a `FaixaResumo` e a `AbaSessao`, que só leem o modelo pronto.

**Tech Stack:** igual à fase 1 (.NET 8, WinForms, WebView2 1.0.2903.40, `Microsoft.Data.Sqlite` 8.0.11, xUnit 2.9.2, `Microsoft.Extensions.TimeProvider.Testing` 8.10.0). Nenhum pacote novo.

**Spec:** `docs/superpowers/specs/2026-12-08-painel-nativo-design.md`, seção "Fase 2".

**Fonte do porte:** `C:\Users\iagoz\source\repos\iagothz\pokeidle-helper`, chamada de `EXT/`, como na fase 1:

- `EXT/tests/unit/*.test.ts` são o oráculo;
- cada `it(...)` portado vira um `[Fact]` com o mesmo nome, em `Snake_Case` sem acento, e com os mesmos valores.

## Recorte da fase (decisão do usuário, 2026-12-08)

Ficam para a **fase 3**, porque dependem do simulador de combate e do ranking, que são o núcleo dela:

- o "Melhor hunt" e o "caçando X" do Top Catch na faixa de resumo;
- a comparação com outras hunts nas notas dinâmicas (`referencia.outras` fica vazia nesta fase);
- a dica "Hoje é dia X: seu Fulano…" (`ModeloSazonal.doTipo`) e a sugestão de pokémon pela simulação. A sugestão por tipo (`melhorDoTime`) entra agora;
- o log "Resumo da sessão" ao fechar a sessão (`montarResumoSessao`);
- o ritmo "simulado" quando ainda não há sessão. Nesta fase o ritmo vem só da sessão medida.

Passam para a **fase 4**, por escolha minha, porque só aparecem na aba Histórico: `analysis/detalheSessao.ts` com `ui/DetalheSessao.tsx`, `analysis/projecao.ts` e `analysis/historico.ts`. A spec os lista na fase 2.

## Global Constraints

- Todas as Global Constraints da fase 1 continuam valendo, em `docs/superpowers/plans/2026-12-08-painel-fase1-base.md`: sem comentários, commit só com pedido expresso, nomes em português, sem dados sensíveis, nada pesado na thread de UI e build sem warnings novos.
- **Sessão compatível com a extensão.** O JSON gravado na coluna `sessoes.json` tem os mesmos nomes de campo e os mesmos valores do `Sessao` da extensão, com `schemaVersion` 5 (`VERSAO_SESSAO`). Campos opcionais ausentes não aparecem no JSON. A fase 5 importa as sessões da extensão para esta tabela.
- **Raridade no JSON:** `"comum"`, `"incomum"`, `"rara"`, `"mitica"` e `"lendaria"`.
- **Tempos da sessão:** vêm do `ConfigPainel`, com os padrões `sessaoMinimaMs` 180000, `pausaMaximaMs` 60000 e `amostraMinimaMs` 900000.
- **Checkpoint:** da sessão aberta a cada 30 s, como em `EXT/src/content/index.tsx:330`.
- **Formatação pt-BR**, igual à do `Intl` da extensão:
  - sufixos compactos `mil`, `mi`, `bi` e `tri`, separados do número por U+00A0;
  - vírgula decimal e ponto de milhar;
  - arredondamento "metade para longe do zero";
  - "—" para valor nulo ou não finito.
- **Amostras mínimas:**
  - a faixa de resumo e as notas dinâmicas mostram "medindo…" com menos de 2 min ativos (`AMOSTRA_FAIXA_MS` e `AMOSTRA_PARA_COMPARAR_MS` = 120000);
  - a autonomia precisa de 5 min ativos e 3 usos (`AMOSTRA_MINIMA_MS` e `USOS_MINIMOS`).

## Review Focus

1. **Troca de nick com sessão aberta.** A sessão de A é encerrada e gravada no banco de A antes de o banco de B abrir. Nada de B vai para o banco de A. Teste na Task 7.
2. **Deck fechado com sessão aberta.** O `DisposeAsync` faz o checkpoint da sessão aberta antes de fechar o banco, como a extensão faz no `pagehide`. A sessão volta no histórico na próxima abertura. Teste na Task 7.
3. **Página recarregada no meio da caça.** O `ReiniciarPagina` zera o estado do jogo, mas não encerra a sessão. Se o welcome novo voltar para a mesma hunt, a mesma sessão continua, e o intervalo conta só até a pausa máxima. Teste na Task 7.
4. **Catálogos ainda não carregados**, por estar sem internet ou com o download lento. A Sessão continua medindo e mostrando números. O nome de um item sem catálogo vem do `itensNossos` do jogo ou vira `Item {id}`, e o preço vira 0. Quando os catálogos chegam, o próximo modelo já usa os nomes. Teste na Task 6.
5. **Linha corrompida na tabela `sessoes`**, com JSON inválido ou de outra versão. A linha é ignorada com um aviso no log, e as outras carregam. Teste na Task 5.

---

### Task 1: Formatação e tons

**Files:**
- Create: `PokeIdleDeck.Painel/Apresentacao/Formatar.cs`, port de `EXT/src/ui/formatar.ts`.
- Create: `PokeIdleDeck.Painel/Apresentacao/Tons.cs`, port de `EXT/src/ui/tons.ts`.
- Test: `PokeIdleDeck.Painel.Tests/Apresentacao/FormatarTests.cs`, `TonsTests.cs`.

**Interfaces:**
- Produces:
  - `public static class Formatar`, com:
    - `string Numero(double?)`, `Fracao(double?)`, `Duracao(double ms)`, `Curto(double?)`, `ComSinal(double)`, `Chance(double?)` e `Quantidade(double?)`;
    - `const char Espaco = '\u00A0'`.
  - `public static class Tons`, com:
    - `double? NotaSinal(double?)`, `NotaRelativa(double, double?)`, `NotaAutonomia(double?)`, `NotaSuperEfetivos(double)`, `NotaContagem(double)` e `NotaPercentil(double, IReadOnlyList<double>)`;
    - `NotaDinamica NotaDinamica(double valor, IReadOnlyList<double> outras, double? historico)` e `Categoria Categoria(double?)`;
    - `sealed record NotaDinamica(double Nota, double? Percentil, double? VsHistorico)`;
    - `enum Categoria { Bom, Neutro, Ruim, Apagado }`.
  - Também entram as demais funções de `tons.ts` que os 15 testes cobrem.

- [ ] **Step 1: Testes.**
  - Portar os 15 `it` de `EXT/tests/unit/tons.test.ts`.
  - Para o `Formatar`, que não tem teste na extensão, um `[Theory]` com os valores que o `Intl` pt-BR gerou no node (U+00A0 escrito como `\u00A0`):
    - `Curto`: 9999 → `"9.999"`; 10000 → `"10 mil"`; 12345 → `"12,3 mil"`; 99950 → `"100 mil"`; 123456 → `"123,5 mil"`; 999999 → `"1 mi"`; 1234567 → `"1,2 mi"`; -45678 → `"-45,7 mil"`; 2500000000 → `"2,5 bi"`; 1.5e12 → `"1,5 tri"`.
    - `Numero`: 1234 → `"1.234"`; 99999 → `"99.999"`; 0.5 → `"1"`; 2.5 → `"3"`; -0.4 → `"-0"`; 123456 → `"123,5 mil"`; null → `"—"`; `double.NaN` → `"—"`.
    - `Fracao`: 0.125 → `"0,13"`; 1234.5678 → `"1.234,57"`; 3 → `"3"`.
    - `Duracao`: 0 → `"0s"`; 59_000 → `"59s"`; 61_000 → `"1min 01s"`; 600_000 → `"10min"`; 3_660_000 → `"1h 01min"`; 90_000_000 → `"1d 01h"`; -5 → `"0s"`.
    - `ComSinal`: 1500 → `"+1.500"`; 0.4 → `"0"`; -10 → `"-10"`.
  - Para o `Fracao`, conferir no node, antes de fixar o teste, o caso 1.005 (o binário pode dar `"1"` ou `"1,01"`) e usar o que o node der.
- [ ] **Step 2:** `dotnet test PokeIdleMulti.sln -c Release --filter "FullyQualifiedName~Apresentacao"`. Expected: falha de compilação (tipos ausentes).
- [ ] **Step 3: Implementar.**
  - A notação compacta é manual: escolher a escala (1e3, 1e6, 1e9, 1e12), arredondar com `MidpointRounding.AwayFromZero` para 1 casa, e, se o arredondado chegar a 1000, subir de escala.
  - O inteiro usa `CultureInfo("pt-BR")`, com arredondamento `AwayFromZero` antes de formatar.
- [ ] **Step 4:** a mesma linha de teste. Expected: PASS.
- [ ] **Step 5: Commit:** `feat(painel): formatação pt-BR e tons de nota`

### Task 2: Eventos de batalha

**Files:**
- Create: `PokeIdleDeck.Painel/Dominio/Eventos.cs`, port de `lerEvento` e `esquemasEvento` em `EXT/src/domain/schemas.ts` (linhas ~220–343). Na fase 1 ficou adiado.
- Test: `PokeIdleDeck.Painel.Tests/Dominio/EventosTests.cs`.

**Interfaces:**
- Produces:
  - `abstract record Evento(string K)`, com um record derivado por tipo e os campos opcionais como `double?`, `long?`, `bool?` e `string?`:
    - `Spawn`, `Morte`, `BossMorto`, `Bola`, `Capturado`, `Ataque`, `BossEntrou`, `XpPerdido`, `Fugiu`, `Cura`, `Revive`;
    - mais os demais tipos que o `esquemasEvento` tiver.
  - `static class Eventos`, com `LerResultado Ler(JsonNode? bruto)`.
  - `abstract record LerResultado`, com os casos `Lido(Evento)`, `Desconhecido` (o `null` do TS) e `Invalido`.
  - A semântica de `.catch(undefined)` e de `numero` (`z.coerce.number`) segue os helpers `Json.Coagir`/`Opcional` da fase 1.

- [ ] **Step 1: Testes.**
  - Um `[Fact]` por tipo, com um caso válido e outro com campo fora do formato: campo opcional com `.catch` vira nulo; campo obrigatório inválido vira `Invalido`.
  - `Tipo_desconhecido_volta_Desconhecido`.
  - `Nao_objeto_volta_Invalido`.
  - `Todos_os_eventos_da_fixture_batalha_sao_lidos`: todos os eventos de `Fixtures/batalha-bellsprout.json` dão `Lido`.
- [ ] **Step 2:** rodar com `--filter "FullyQualifiedName~Eventos"`. Expected: falha de compilação.
- [ ] **Step 3: Implementar.**
- [ ] **Step 4:** rodar. Expected: PASS.
- [ ] **Step 5: Commit:** `feat(painel): leitura dos eventos de batalha`

### Task 3: Sessão, fases e rastreador

**Files:**
- Create em `PokeIdleDeck.Painel/Dominio/Sessao/`:
  - `Fases.cs` e `MedidorFases.cs` (`medidorFases.ts`);
  - `ColetaDetalhada.cs` (`coletaDetalhada.ts`);
  - `Sessao.cs`, com `Sessao`, `FichaCombate`, `BonusDaSessao`, `SazonalDaSessao`, `PokemonDaSessao`, `Trecho`, `AbateRegistrado` e `ConsumoRegistrado`;
  - `RastreadorSessao.cs` (`sessao.ts`);
  - `JsonSessao.cs`, com as opções de serialização.
- Test: `PokeIdleDeck.Painel.Tests/Dominio/Sessao/MedidorFasesTests.cs`, `RastreadorSessaoTests.cs`, `JsonSessaoTests.cs`.
- Fixture: `PokeIdleDeck.Painel.Tests/Fixtures/sessao-extensao.json`, gerada pela própria extensão (Step 1).

**Interfaces:**
- Consumes: `Eventos.Ler` (Task 2); `Raridade` (fase 1); `ILogPainel`.
- Produces:
  - `sealed class Sessao`, mutável como no TS, com propriedades no nome do TS em PascalCase e `[JsonPropertyName]` em camelCase. Os mapas `bolas`, `pocoes`, `revives`, `tokens`, `spawns` e `drops` são `Dictionary<string, …>`.
  - `const int VersaoSessao = 5`.
  - `static Sessao NovaSessao(string slug, string nome, long inicio)` e `static Sessao Normalizar(Sessao s)`.
  - `sealed class RastreadorSessao(OpcoesRastreador opcoes, ILogPainel log)`, com:
    - `Sessao? SessaoAtual` e `int EventosInvalidos`;
    - `void DefinirHunt(string? slug, string? nome = null, long? em = null)` e `void ProcessarEventos(IReadOnlyList<JsonNode?> brutos, long em)`;
    - `Sessao? SessaoAoVivo(long agora)`;
    - `void RegistrarSazonal(SazonalDaSessao)`, `RegistrarBicicleta(Raridade?)`, `RegistrarBonus(BonusDaSessao)`, `RegistrarPokemon(PokemonDaSessao)` e `RegistrarFicha(FichaCombate)`;
    - `void Checkpoint()` e `void Encerrar(string motivo, long? em = null)`.
  - `sealed record OpcoesRastreador(long PausaMaximaMs, long SessaoMinimaMs, Func<long> Agora, Action<Sessao> AoSalvar, Func<string, string?> NomeDaHunt)`.
  - `static class JsonSessao`, com `JsonSerializerOptions Opcoes`, `string Serializar(Sessao)` e `Sessao? Desserializar(string)`. As opções omitem nulos (`WhenWritingNull`) e escrevem a raridade em minúsculas.

- [ ] **Step 1: Gerar a fixture de compatibilidade.**
  - Na pasta `EXT`, um script descartável no scratchpad, rodado com `npx tsx`:
    - cria um `RastreadorSessao` com `agora` fixo em 1795730000000;
    - define a hunt `bellsprout`;
    - registra sazonal, bike `rara`, bônus, pokémon e ficha;
    - processa os eventos de `tests/fixtures/batalha-bellsprout.json` em instantes de 1 s;
    - faz `encerrar('teste')`;
    - grava o JSON salvo em `PokeIdleDeck.Painel.Tests/Fixtures/sessao-extensao.json`.
  - O script não fica em nenhum dos dois repositórios.
  - Registrar no ledger o comando usado.
- [ ] **Step 2: Testes.**
  - Portar os 6 `it` de `medidorFases.test.ts` e os 20 de `sessao.test.ts`.
  - `Mesma_entrada_da_fixture_gera_o_mesmo_json_da_extensao`: repetir no C# o roteiro do Step 1 e comparar com a fixture via `JsonNode.DeepEquals`.
  - `Json_da_extensao_volta_igual_depois_de_ler_e_gravar`: round-trip da fixture.
- [ ] **Step 3:** rodar com `--filter "FullyQualifiedName~Dominio.Sessao"`. Expected: falha de compilação.
- [ ] **Step 4: Implementar.** Tradução fiel de `sessao.ts`, `medidorFases.ts` e `coletaDetalhada.ts`, inclusive:
  - os limites `MAX_CHAVES` 256 e `MAX_REGISTROS_DETALHE` 50000;
  - a regra do `somar`: quantidade inteira entre 1 e 1000, id pelo `IdPositivo`.
- [ ] **Step 5:** rodar. Expected: PASS.
- [ ] **Step 6: Commit:** `feat(painel): rastreador de sessão compatível com a extensão`

### Task 4: Análises da sessão

**Files:**
- Create em `PokeIdleDeck.Painel/Analise/`, cada um portado do `.ts` de mesmo nome em `EXT/src/analysis/`:
  - `FormulasJogo.cs`, `Tipos.cs`, `DicasTipo.cs`, `Taxas.cs`, `DanoRecebido.cs`, `Autonomia.cs`, `Metas.cs`, `Multiplicadores.cs`, `XpShare.cs`;
  - `Progressao.cs`, só com `xpTotalDoNivel`, `nivelDoXpTotal`, `xpDoNivelSeguinte`, `etaParaNivel`, `horasParaGanhar`, `etaComBonus`, `RitmoXp` e `Eta`;
  - `Bicicleta.cs`, só com `fatorBike`.
- Test: `PokeIdleDeck.Painel.Tests/Analise/*Tests.cs`.

**Interfaces:**
- Consumes: `Sessao` (Task 3); `Hunt`, `PokemonJogador`, `TabelaTipos`, `BonusJogador`, `TipoBoost`, `ParteBonusXp`, `Raridade`, `CasaJogo`, `CatalogoEspecies` e `CatalogoItens` (fase 1).
- Produces, com os nomes do TS em PascalCase e os mesmos campos:
  - `Precos(Func<long, double> Bola, Func<long, double> Item)`;
  - `Taxas` e `Taxas.De(IContadores, Precos)`, `Taxas.Agregar(IReadOnlyList<Sessao>)`;
  - `Autonomia`, `LinhaAutonomia` e `Autonomia.Calcular(EntradaAutonomia)`, `Autonomia.ReservasDoAuto(...)`, `Autonomia.IdTotal`;
  - `PrevisaoNivel` e `Metas.PrevisaoDeNivel(ProgressoXp?, RitmoXp)`;
  - `Multiplicadores` e `Multiplicadores.Calcular(EntradaMultiplicadores)`, `FaixasDeBonus`, `TextoBonus`, com `FaixaBonus.Neutra`;
  - `RitmoXp(double XpHBase, IReadOnlyList<FaixaBonus> Faixas, QuemGanhaXp Quem)` e `Progressao.EtaComBonus(double xpAtual, int nivelAlvo, RitmoXp)`;
  - `AvaliacaoTipo`, `DicasTipo.TiposDoPokemon`, `AvaliarHunt`, `PontuarParaHunt` e `MelhorDoTime`;
  - `AvaliacaoDano` e `DanoRecebido.Avaliar(ContadoresDano)`;
  - `XpShare.ReceptoresXp(Jogador)` e `FatorXpTime`;
  - `Bicicleta.FatorBike(Raridade?)` e `FormulasJogo.XpDoNivel(int)`.
- Os tipos de entrada (`EntradaMultiplicadores`, `EntradaAutonomia`, `ContadoresDano`) aceitam o que a `AplicacaoConta` da Task 6 tem à mão: a `Sessao` implementa `IContadores` e `ContadoresDano`, e o `BonusJogador` vira `EntradaMultiplicadores` mais `agora`.

- [ ] **Step 1: Portar os testes:**
  - os `describe` `'fórmulas do jogo'`, `'tabela de tipos'`, `'taxas e custos'` e `'dicas de tipo'` de `analise.test.ts`;
  - `danoRecebido.test.ts` (3), `autonomia.test.ts` (9), `metas.test.ts` (5) e `multiplicadores.test.ts` (14);
  - de `progressao.test.ts`, os 9 `it` das linhas 27–80 (XP por nível, ETA, bônus, Atrasados).
- [ ] **Step 2:** rodar com `--filter "FullyQualifiedName~Analise"`. Expected: falha de compilação.
- [ ] **Step 3: Implementar.**
- [ ] **Step 4:** rodar. Expected: PASS.
- [ ] **Step 5: Commit:** `feat(painel): análises da sessão (taxas, autonomia, metas, bônus, tipos)`

### Task 5: Repositório de sessões

**Files:**
- Create: `PokeIdleDeck.Painel/Persistencia/RepositorioSessoes.cs`.
- Test: `PokeIdleDeck.Painel.Tests/Persistencia/RepositorioSessoesTests.cs`.

**Interfaces:**
- Consumes: `BancoConta` (fase 1), `JsonSessao` (Task 3).
- Produces: `sealed class RepositorioSessoes(BancoConta banco, ILogPainel log)`, com:
  - `void Salvar(Sessao)`: upsert por `id` em `sessoes(id, huntSlug, inicio, json)`, com SQL parametrizado;
  - `IReadOnlyList<Sessao> Listar()`: ordenado por `inicio`, cada uma passada pelo `Normalizar`;
  - `void Limpar()`.
- O `BancoConta` ganha um método `internal` de execução e leitura parametrizada, se o repositório precisar; nada de SQL concatenado.

- [ ] **Step 1: Testes.**
  - `Salva_e_lista_a_mesma_sessao`, por round-trip.
  - `Salvar_de_novo_atualiza_sem_duplicar`.
  - `Lista_em_ordem_de_inicio`.
  - `Linha_com_json_invalido_e_ignorada_com_aviso_e_as_outras_carregam`: insere uma linha corrompida direto no banco; o `LogMemoria` tem um `Warn` com o `id`.
  - `Sessao_da_versao_1_volta_normalizada`, usando a entrada do teste `'completa sessões da versão 1…'` de `sessao.test.ts`.
  - `Limpar_apaga_tudo`.
- [ ] **Step 2:** rodar com `--filter "FullyQualifiedName~RepositorioSessoes"`. Expected: falha de compilação.
- [ ] **Step 3: Implementar.**
- [ ] **Step 4:** rodar. Expected: PASS.
- [ ] **Step 5: Commit:** `feat(painel): sessões gravadas no banco da conta`

### Task 6: AplicacaoConta (ciclo da sessão e modelo)

**Files:**
- Create: `PokeIdleDeck.Painel/Conta/AplicacaoConta.cs`, port do recorte de `EXT/src/content/aplicacao.ts`:
  - `receber`, `aoMudarEstado`, `registrarPokemonAtivo`, `carimbarDiaSazonal`, `salvarSessao`, `carregarHistorico`, `checkpoint`, `precos`, `referenciaDaHunt` (só a parte `historico`) e `ritmosDeXp`;
  - o pedaço `sessao`, `sazonal` e `farm` do `modelo()`, mais o `metaDoTreinador` de `EXT/src/ui/Resumo.tsx`.
- Create: `PokeIdleDeck.Painel/Conta/ModeloConta.cs`.
- Test: `PokeIdleDeck.Painel.Tests/Conta/AplicacaoContaTests.cs`.

**Interfaces:**
- Consumes: Tasks 1–5; `EstadoJogo` e `ResultadoAplicacao` (fase 1); `ConfigPainel`.
- Produces:
  - `sealed class AplicacaoConta(EstadoJogo estado, ILogPainel log, ConfigPainel config, Func<long> agora)`, com:
    - `void DefinirCatalogos(CatalogoEspecies?, CatalogoItens?)`;
    - `void UsarRepositorio(RepositorioSessoes?)`: troca o destino; com um repositório novo, chama o `CarregarHistorico`;
    - `void Receber(TipoMensagemPagina tipo, ResultadoAplicacao resultado, JsonNode? dados, long recebidoEm)`: é chamado depois que o `EstadoJogo` aplicou a mensagem;
    - `void Checkpoint()`, `void Encerrar(string motivo)`, `void ReiniciarPagina()` e `void DefinirMetaTreinador(int? nivel)`;
    - `ModeloConta Modelo()`.
  - `sealed record ModeloConta(ModeloSessao? Sessao, ModeloSazonal? Sazonal, ModeloFarm? Farm, MetaResumo? Meta, ResumoFaixa Resumo, int SessoesSalvas, int EventosInvalidos)`.
  - `sealed record ModeloSessao`, com os campos do `ModeloSessao` do TS, exceto `sugestao`, que aqui vem só do `MelhorDoTime`. O `Referencia.Outras` fica vazio nesta fase.
  - `sealed record ModeloSazonal(string Tipo, long? Fim, bool AtivoDoTipo)`.
  - `sealed record ModeloFarm(Raridade? Bicicleta, double FatorBike, int Postos, int ComItem, double PctXpShare)`.
  - `sealed record MetaResumo(int Nivel, double? MsAte, bool Definida)`.
  - `sealed record ResumoFaixa(bool Medindo, double? XpPokemonH, double? LucroRealH, double? AutonomiaMs, MetaResumo? Meta)`.
- **Itens:** o `nome` e o `preco` usam, nesta ordem: o catálogo; o `ItensJogo` do welcome; `"Item {id}"` e 0.
- **Meta do treinador:** o alvo salvo fica na `meta` do banco, na chave `painel.metas`, como `{"Treinador": n}`. Sem alvo salvo ou com alvo ≤ nível atual, a meta é nível + 1.

- [ ] **Step 1: Testes.**
  - Portar de `EXT/tests/unit/aplicacao.test.ts` os `describe`:
    - `'Aplicacao: carimbo do dia sazonal nas sessões de hoje'`;
    - `'Aplicacao.carregarHistorico'`;
    - de `'Aplicacao: casas e bike'`, só os `it` sobre bike e XP Share na sessão e no farm.
  - Novos:
    - `Batalha_da_fixture_gera_modelo_com_abates_xp_e_lucro`: welcome mais a batalha `bellsprout`, conferindo `Abates`, `Taxas.XpPokemonH`, `Consumidos` e `Drops`, contra os valores que a extensão dá para a mesma entrada. Os valores saem do roteiro do Step 1 da Task 3, estendido com `taxasDe`.
    - `Sem_catalogo_os_nomes_vem_do_jogo_ou_viram_Item_id_e_o_preco_e_zero` (Review Focus 4).
    - `Catalogo_que_chega_depois_entra_no_proximo_modelo` (Review Focus 4).
    - `Ir_ao_centro_encerra_a_sessao_e_salva_no_repositorio`.
    - `Meta_salva_vale_se_maior_que_o_nivel_senao_proximo_nivel`.
    - `Resumo_mede_ate_2_minutos_ativos`.
- [ ] **Step 2:** rodar com `--filter "FullyQualifiedName~AplicacaoConta"`. Expected: falha de compilação.
- [ ] **Step 3: Implementar.**
- [ ] **Step 4:** rodar. Expected: PASS.
- [ ] **Step 5: Commit:** `feat(painel): ciclo da sessão e modelo da conta`

### Task 7: ServicoConta dirige a AplicacaoConta

**Files:**
- Modify:
  - `PokeIdleDeck.Painel/Conta/ServicoConta.cs`;
  - `PokeIdleDeck.Painel/Conta/Instantaneo.cs`, que ganha `ModeloConta? Modelo`.
- Test: `PokeIdleDeck.Painel.Tests/Conta/ServicoContaTests.cs`.

**Interfaces:**
- Consumes: `AplicacaoConta`, `RepositorioSessoes` e `ConfigPainel`.
- Produces:
  - O construtor muda para `ServicoConta(int conta, string pastaBancos, ILogPainel log, Func<string, Task> postarNaPagina, ConfigPainel? config = null, TimeProvider? relogio = null, int capacidadeFila = 2000)`.
  - `void DefinirCatalogos(CatalogoEspecies, CatalogoItens)`.
  - `void DefinirMetaTreinador(int? nivel)`.
- **Laço:** dois canais.
  - O de mensagens, limitado com `DropOldest`, continua como está.
  - O de ações (`Channel<Action>`) não tem limite e nunca descarta. Ele leva `ReiniciarPagina`, `DefinirCatalogos`, `DefinirMetaTreinador`, o tique e o fechamento.
  - O laço drena as ações antes de cada lote de mensagens. Isso também resolve o menor adiado da fase 1: o sinal de reinício não pode mais ser descartado.
- **Tique:** um `PeriodicTimer(TimeSpan.FromSeconds(1), relogio)` põe uma ação no canal. Ela faz o `Checkpoint` a cada 30 s, refaz o modelo e chama o `Emitir`.
- **Troca de nick:** encerra a sessão com o motivo `"troca de conta"` e grava no repositório antigo. Só depois fecha o banco antigo, abre o novo e chama `UsarRepositorio(novo)`.
- **`DisposeAsync`:** põe no canal de ações um `Checkpoint` mais o fechamento do banco, espera o laço e fecha. O `try/finally` cobre a falha do laço (menor adiado da fase 1).

- [ ] **Step 1: Testes.**
  - `Troca_de_nick_com_sessao_aberta_grava_a_sessao_no_banco_antigo` (Review Focus 1).
  - `Dispose_com_sessao_aberta_faz_checkpoint_e_ela_volta_ao_reabrir` (Review Focus 2).
  - `Recarregar_a_pagina_na_mesma_hunt_continua_a_mesma_sessao` (Review Focus 3).
  - `Checkpoint_a_cada_30s_grava_a_sessao_aberta`, com `FakeTimeProvider`.
  - `Reinicio_nao_se_perde_mesmo_com_a_fila_cheia`.
  - `Modelo_sai_no_instantaneo_depois_da_batalha`.
  - `Meta_definida_pela_UI_fica_no_banco_da_conta`.
  - Os 13 testes atuais continuam passando, só com o construtor ajustado.
- [ ] **Step 2:** rodar com `--filter "FullyQualifiedName~ServicoConta"`. Expected: os novos falham.
- [ ] **Step 3: Implementar.**
- [ ] **Step 4:** a suíte inteira, `dotnet test PokeIdleMulti.sln -c Release`. Expected: tudo verde.
- [ ] **Step 5: Commit:** `feat(painel): serviço da conta mede a sessão e publica o modelo`

### Task 8: Faixa de resumo e aba Sessão (WinForms)

**Files:**
- Create em `PokeIdleMulti/Painel/`:
  - `FaixaResumo.cs`: `UserControl` com 4 itens (XP/h, Lucro/h, Autonomia, Meta). Clicar abre a aba Sessão.
  - `AbaSessao.cs`: `UserControl` com rolagem, port visual de `EXT/src/ui/AbaSessao.tsx`. Entram:
    - linha da hunt;
    - linhas sazonal e de farm;
    - alertas de tipo, de dano e de sugestão;
    - placar com 4 KPIs, com a meta editável num `NumericUpDown`;
    - grupo "Detalhes da sessão", recolhível, com a grade de 11 métricas, a barra "Onde vai o tempo", "Próximo nível", o selo do tipo e as tabelas de consumíveis, autonomia e drops.
  - `CoresNota.cs`: o `corDaNota` de `tons.ts` mapeado para `Theme`.
- Modify:
  - `PokeIdleMulti/PainelLateral.cs`: a faixa entre o status e as abas; a aba `sessao` hospeda a `AbaSessao`; novo `void MostrarModelo(ModeloConta?)`.
  - `PokeIdleMulti/DeckForm.Painel.cs`:
    - passa o `_configPainel` aos serviços;
    - entrega os catálogos a cada `ServicoConta.DefinirCatalogos` quando o `CarregarCatalogosAsync` termina;
    - liga a meta editada ao `DefinirMetaTreinador` da conta selecionada.
  - `PokeIdleMulti/DeckConfig.cs`: `bool PainelSessaoDetalhes = false`.

**Interfaces:**
- Consumes: `Instantaneo.Modelo` (Task 7), `Formatar` e `Tons` (Task 1).
- Produces:
  - `PainelLateral.MostrarModelo(ModeloConta?)`, que a `DeckForm` chama junto com o `Mostrar(Instantaneo)`;
  - `string TextoDaFaixa` e `string TextoDaAbaSessao`, `internal`, para o autoteste.
- **Desenho:** controles reaproveitados, sem recriar a cada tique, só com o texto e a cor atualizados. Sem `Controls.Clear()` a cada segundo.
- **Textos:** os mesmos da extensão, inclusive "medindo…", "Nenhuma hunt ativa. Entre numa hunt para começar a medir." e "Medindo o consumo: precisa de 5 min ativos e 3 usos.".

- [ ] **Step 1: Implementar.**
- [ ] **Step 2: Build e autoteste atual.**
  - `dotnet build PokeIdleMulti.sln -c Release`. Expected: sem warnings novos.
  - O `--self-test`. Expected: as 7 verificações "painel:" continuam OK, sem regressão. As 2 falhas antigas continuam, citadas por nome.
- [ ] **Step 3: Commit:** `feat(painel): aba Sessão e faixa de resumo`

### Task 9: Autoteste da sessão

**Files:**
- Modify: `PokeIdleMulti/DeckForm.Painel.cs` (`SelfTestPainelAsync`).

- [ ] **Step 1: Verificações novas**, com o socket fingido da fase 1:
  - `painel: uma batalha fingida abre a sessão, e a aba Sessão mostra a hunt, os abates e os consumíveis`. Welcome com a hunt mais 20 eventos de `morte` e `cura` → o `TextoDaAbaSessao` contém `Bellsprout`, `20 abates` e o nome da poção.
  - `painel: a faixa de resumo mostra "medindo…" antes de 2 min ativos`.
  - `painel: trocar de hunt grava a sessão no banco da conta`. Um `estado` com outra `huntSlug` → a tabela `sessoes` do `conta-teste.db` tem uma linha com `huntSlug` = `bellsprout`, `aberta` = false.
  - `painel: a sessão continua depois de recarregar a página na mesma hunt`.
- [ ] **Step 2:** o autoteste. Expected: as 4 novas OK, mais as 7 da fase 1. Só as 2 falhas antigas.
- [ ] **Step 3: Commit:** `test: autoteste da sessão no painel`

### Task 10: Documentação, CHANGELOG e verificação lado a lado

**Files:**
- Modify: `README.md`, na seção "▤ Painel nativo": o que a aba Sessão e a faixa mostram, e o que fica para a fase 3.
- Modify: `CHANGELOG.md`: entrada em `[Não lançado]`.

- [ ] **Step 1: Escrever.**
- [ ] **Step 2: Rodar tudo.**
  - `dotnet test PokeIdleMulti.sln -c Release` e `dotnet build PokeIdleMulti.sln -c Release`.
  - `dotnet format PokeIdleMulti.sln --verify-no-changes`, com `--include` nas pastas das duas bibliotecas e nos arquivos novos do Deck. Ler o código de saída do próprio `dotnet format`, sem pipe.
  - O autoteste.
- [ ] **Step 3: Verificação lado a lado** (critério de aceite da spec; quem faz é o usuário, numa conta de verdade com a extensão carregada).
  - Depois de 15 min numa mesma hunt, comparar a Sessão da extensão com a nativa: abates, XP/h, Lucro/h, Gold/h, consumíveis e drops.
  - Diferenças só de arredondamento são aceitas.
  - Registrar o resultado no ledger.
- [ ] **Step 4: Commit:** `docs: painel nativo fase 2 no README e CHANGELOG`
