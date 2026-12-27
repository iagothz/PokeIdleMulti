# Painel nativo — Fase 1 (Base) Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** O Deck ganha:

- a barra lateral à esquerda;
- o painel da direita com o seletor de conta;
- o script `painel.js`, que captura o WebSocket e envia comandos;
- o domínio base em C# (protocolo, estado do jogo, catálogos), o banco SQLite por nick e os logs com rotação.

O painel mostra, da conta selecionada, se está conectada, o nick e a hunt atual.

**Architecture:**

- Uma biblioteca nova, `PokeIdleDeck.Painel` (net8.0, sem WinForms), tem a lógica portada da extensão `pokeidle-helper`, e um projeto xUnit tem os testes portados.
- O `PokeIdleMulti` (WinForms) injeta o `painel.js` em cada conta e repassa as mensagens para um `ServicoConta` por conta, que processa fora da thread de UI.
- O `PainelLateral` mostra só a conta escolhida no seletor.

**Tech Stack:**

- .NET 8, WinForms, `Microsoft.Web.WebView2` 1.0.2903.40;
- `Microsoft.Data.Sqlite` 8.0.11;
- xUnit 2.9.2, `xunit.runner.visualstudio` 2.8.2, `Microsoft.NET.Test.Sdk` 17.11.1;
- `System.Text.Json`, da BCL.

**Spec:** `docs/superpowers/specs/2026-12-08-painel-nativo-design.md`

**Fonte do porte:** `C:\Users\iagoz\source\repos\iagothz\pokeidle-helper` (chamada abaixo de `EXT/`). Os testes `EXT/tests/unit/*.test.ts` são o oráculo:

- cada `it(...)` portado vira um `[Fact]` com o mesmo nome em português (traduzido para `Snake_Case` sem acento) e com os mesmos valores de entrada e saída;
- as fixtures `EXT/tests/fixtures/*.json` são copiadas para `PokeIdleDeck.Painel.Tests/Fixtures/`.

## Global Constraints

- **Comentários:** nenhum no código, salvo pedido expresso do usuário.
- **Git:**
  - não fazer commit sem pedido expresso do usuário: os passos "Commit" abaixo só rodam se o usuário tiver autorizado commits para este plano; sem autorização, o passo vira "deixar staged e seguir";
  - mensagens no padrão Conventional Commits, terminando com `Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>`.
- **Branch:** `feature/deck-pessoal`. Antes da Task 1, o trabalho não commitado das "lives do jogo" (`OfficialStreamers.cs`, `DeckForm.cs`, `ChannelsDialog.cs`) precisa estar commitado ou guardado. Se o usuário não autorizar commit, pergunte a ele antes de começar.
- **Versões de pacote:** fixadas exatamente como no Tech Stack. Se alguma não existir no nuget.org, use a última do mesmo major e registre a troca no ledger como `Ruling`.
- **Nomes:** identificadores em português, como na extensão, em PascalCase. Namespace raiz: `PokeIdleDeck.Painel`.
- **Dados sensíveis:** nunca registrar no log, gravar no banco nem repassar do `painel.js` as chaves que casam com `^(token|tokens?Sessao|email|e-?mail|senha|password|cpf|carteira|wallet|endereco|enderecoSolana|ip|dispositivo|idDispositivo|cookie|segredo|secret)$`, sem diferenciar maiúsculas, em qualquer profundidade até 12 níveis. Isso é o `removerSensiveis` da extensão.
- **Protocolo do jogo:**
  - tipos repassados: `welcome`, `estado`, `batalha`, `topCatch`, `ranking`, `market`;
  - prefixos ignorados sem fazer parse: `campo`, `chat`, `pong`, `vivo`, `praca.salas`;
  - fila de captura: limite de 2000, lote de 200 por ciclo.
- **Limites de comando:** no máximo 1 comando a cada 900 ms por tipo e 90 por minuto no total, valores de `LIMITES_PADRAO`.
- **Mensagens da página:**
  - página → C#: texto com o prefixo `painel:`;
  - C# → página: `PostWebMessageAsJson` com `origem: "deck-painel.comando"`.
- **Thread de UI:** nada de parse, banco ou rede na thread de UI. A UI só lê o `Instantaneo` publicado pelo `ServicoConta`.
- **Build:** `dotnet build -c Release` sem warnings novos; os warnings CS8600 e CS8602 que já existem no `DeckForm` continuam iguais.

## Review Focus

1. **Extensão carregada ao mesmo tempo.** A extensão `pokeidle-helper` fica carregada na mesma conta, com o próprio hook de WebSocket. O jogo, a extensão e o painel continuam recebendo todas as mensagens. É o teste de autoteste da Task 11.
2. **Troca de login na mesma conta.** O login muda no mesmo pane, de nick A para nick B. O `ServicoConta` fecha o banco de A e abre o de B, e nada de B vai para o banco de A. É o teste do `ServicoConta` na Task 9.
3. **Nick com caracteres inválidos para arquivo** (`/`, `..`, `:`, espaço, acento). O arquivo fica dentro da pasta do painel, com nome estável e sem colisão entre nicks diferentes. É o teste do `BancoConta` na Task 7.
4. **Rajada de mensagens de batalha.** Com mensagens chegando mais rápido do que o serviço processa, a UI não trava, o serviço descarta o excesso contando os descartes, e o estado converge. É o teste do `ServicoConta` na Task 9.
5. **Página recarregada ou socket reaberto.** O `painel.js` passa a acompanhar o socket novo, e os comandos vão por ele. Um comando enviado sem socket aberto volta como `sem-conexao`, e não como timeout. São os testes da Task 9 e o autoteste da Task 11.

---

### Task 1: Solução, projetos e verificação de formatação

**Files:**
- Create: `PokeIdleMulti.sln` na raiz do repositório, com os 3 projetos.
- Create: `.editorconfig` na raiz: C# com 4 espaços e `file_scoped` namespaces; `dotnet_analyzer_diagnostic.category-Style.severity = suggestion`.
- Create: `PokeIdleDeck.Painel/PokeIdleDeck.Painel.csproj`: net8.0, Nullable enable, ImplicitUsings enable, `TreatWarningsAsErrors` true, `InternalsVisibleTo` para os testes.
- Create: `PokeIdleDeck.Painel.Tests/PokeIdleDeck.Painel.Tests.csproj`: net8.0, os pacotes xUnit fixados e as Fixtures copiadas para a saída.
- Modify: `PokeIdleMulti/PokeIdleMulti.csproj`: acrescentar o `ProjectReference` para `..\PokeIdleDeck.Painel\PokeIdleDeck.Painel.csproj`.
- Test: `PokeIdleDeck.Painel.Tests/ProjetoTests.cs`

**Interfaces:**
- Produces: a solução que compila os 3 projetos; o comando de teste `dotnet test PokeIdleMulti.sln -c Release`.

- [ ] **Step 1: Teste de fumaça**

```csharp
public class ProjetoTests
{
    [Fact]
    public void Biblioteca_do_painel_carrega() =>
        Assert.Equal("PokeIdleDeck.Painel", typeof(PokeIdleDeck.Painel.Marcador).Assembly.GetName().Name);
}
```

- [ ] **Step 2: Rodar e ver falhar**
  - Run: `dotnet test PokeIdleMulti.sln -c Release`
  - Expected: falha de compilação, `Marcador` não existe.
- [ ] **Step 3: Criar `PokeIdleDeck.Painel/Marcador.cs`** com `public static class Marcador { }`.
- [ ] **Step 4: Rodar os testes e o build**
  - Run: `dotnet test PokeIdleMulti.sln -c Release` e `dotnet build PokeIdleMulti.sln -c Release`
  - Expected: 1 teste passando; build sem warnings novos.
- [ ] **Step 5: Rodar o formatador**
  - Run: `dotnet format PokeIdleMulti.sln --verify-no-changes --include PokeIdleDeck.Painel PokeIdleDeck.Painel.Tests`
  - Expected: código de saída 0.
- [ ] **Step 6: Commit:** `chore: solução e projetos do painel nativo`

### Task 2: Log com rotação e remoção de sensíveis

**Files:**
- Create: `PokeIdleDeck.Painel/Registro/ILogPainel.cs`, `LogArquivoRotativo.cs`, `Sensiveis.cs`
- Test: `PokeIdleDeck.Painel.Tests/Registro/LogTests.cs`, `SensiveisTests.cs`

**Interfaces:**
- Produces:
  - `enum NivelLog { Debug, Info, Warn, Error }`
  - `interface ILogPainel { void Registrar(NivelLog nivel, string modulo, string mensagem, IReadOnlyDictionary<string, object?>? contexto = null, Exception? erro = null); ILogPainel ComModulo(string modulo); }`
  - extensões `Debug`, `Info`, `Warn`, `Error(this ILogPainel, string msg, ...)`
  - `sealed class LogArquivoRotativo(string pasta, NivelLog minimo, long maxBytesPorSegmento = 5_242_880, int maxSegmentos = 3) : ILogPainel, IDisposable`
    - grava JSON Lines em `painel.log`, com os campos `em` (ISO 8601 com fuso), `nivel`, `modulo`, `conta`, `msg`, `ctx` e `erro` (com stack trace);
    - ao passar do limite, rotaciona `painel.log` → `painel.1.log` → `painel.2.log`;
    - thread-safe;
    - nunca lança: uma falha de escrita vai para `Trace`.
  - `static class Sensiveis { static JsonNode? Remover(JsonNode? no); static bool EhSensivel(string chave); }`
  - `class LogMemoria : ILogPainel` (nos testes), com `List<(NivelLog, string modulo, string msg, IReadOnlyDictionary<string, object?>? ctx)> Linhas`.

- [ ] **Step 1: Portar os testes**
  - De `EXT/tests/unit/shared.test.ts`: `filtra por nível, propaga módulo e isola destinos com falha` e `remove chaves sensíveis em qualquer profundidade e mantém o resto`.
  - Testes novos de rotação:
    - `Rotaciona_ao_passar_do_limite_e_mantem_no_maximo_os_segmentos`: limite de 200 bytes, 3 segmentos, 50 linhas → existem exatamente `painel.log`, `painel.1.log` e `painel.2.log`;
    - `Contexto_com_chave_sensivel_sai_sem_o_valor`: `ctx { token = "abc", nick = "x" }` → a linha gravada não contém `abc` e contém `"nick":"x"`.
- [ ] **Step 2: Rodar e ver falhar**
  - Run: `dotnet test PokeIdleMulti.sln -c Release --filter FullyQualifiedName~Registro`
  - Expected: falha de compilação.
- [ ] **Step 3: Implementar** os tipos acima. O contexto passa por `Sensiveis` antes de ser gravado.
- [ ] **Step 4: Rodar os testes**
  - Run: o mesmo comando do Step 2.
  - Expected: todos passando.
- [ ] **Step 5: Commit:** `feat: log do painel com rotação e sem dados sensíveis`

### Task 3: Mensagens da página e comandos

**Files:**
- Create: `PokeIdleDeck.Painel/Protocolo/MensagemPagina.cs`, `Comandos.cs`, `LimitadorComandos.cs`, `EnvelopeComando.cs`
- Test: `PokeIdleDeck.Painel.Tests/Protocolo/MensagemPaginaTests.cs`, `ComandosTests.cs`

**Interfaces:**
- Produces:
  - **Mensagem da página:**
    - `enum TipoMensagemPagina { Mensagem, Diagnostico, ResultadoComando }`
    - `sealed record MensagemPagina(TipoMensagemPagina Tipo, long RecebidoEm, JsonElement Dados)`, com `const string Prefixo = "painel:"` e `static MensagemPagina? Ler(string? bruto)`. Devolve `null` se o texto não tiver o prefixo, se o JSON for inválido, se o `tipo` for desconhecido ou se faltar `recebidoEm` numérico.
  - **Comandos:**
    - `abstract record Comando { abstract string T { get; } }`
    - um record por tipo de `EXT/src/shared/comandos.ts`: `HuntSelect`, `AutoSet`, `ShopBuy`, `BallThrow`, `TeamActive`, `OutlandTier`, `TopCatchPedir`, `RankingPedir`, `MarketListar`, `MarketHistoricoGlobal`. Os campos e as faixas são exatamente os dos esquemas zod; os campos opcionais do `AutoSet` são nullable e omitidos no JSON quando nulos.
    - `static class Comandos`:
      - `bool Valido(Comando c)`, com as mesmas regras dos esquemas zod (`slug`, `idPositivo` ≤ 1e9, listas ≤ 64, `qty` 1..10000, `tier` 101..200, `pagina` 0..500, `numeroTexto`);
      - `string? ParaJson(Comando c)`, que devolve null se o comando for inválido;
      - `IReadOnlySet<string> DeLeitura`;
      - `IReadOnlyList<string> Tipos`.
  - **Limitador:**
    - `sealed record LimitesComando(int IntervaloPorTipoMs = 900, int MaximoPorMinuto = 90)`
    - `sealed class LimitadorComandos(LimitesComando? limites = null) { bool Permitir(string tipo, long agoraMs); }`
  - **Envelope e resultado:**
    - `static class EnvelopeComando { const string Origem = "deck-painel.comando"; static string Montar(int id, string comandoJson); }`
    - `enum MotivoRecusa { Invalido, Limite, SemConexao, Erro, Timeout }`
    - `sealed record ResultadoComando(int Id, string T, bool Enviado, MotivoRecusa? Motivo)`, com `static ResultadoComando? Ler(JsonElement dados)`.

- [ ] **Step 1: Portar os testes**
  - De `EXT/tests/unit/comandos.test.ts`, os 6 primeiros `it`: lista branca, `ball.throw`, `market.listar`/`historicoGlobal` exatos, recusas do mercado, leitura e limitador. Os outros 5 testam o receptor dentro da página, que agora é o `painel.js`, coberto na Task 11.
  - Testes novos de `MensagemPagina.Ler`:
    - `painel:{"tipo":"mensagem","recebidoEm":5,"dados":{"t":"estado"}}` → `Tipo` Mensagem e `RecebidoEm` 5;
    - `F11`, `painel:{`, `painel:{"tipo":"x","recebidoEm":1}` → todos null.
- [ ] **Step 2: Rodar e ver falhar**
  - Run: `dotnet test PokeIdleMulti.sln -c Release --filter FullyQualifiedName~Protocolo`
  - Expected: falha de compilação.
- [ ] **Step 3: Implementar.** O `ParaJson` usa `JsonSerializer` com nomes em camelCase e `DefaultIgnoreCondition = WhenWritingNull`. O campo `t` vem primeiro no JSON.
- [ ] **Step 4: Rodar os testes**
  - Run: o mesmo comando do Step 2.
  - Expected: todos passando.
- [ ] **Step 5: Commit:** `feat: mensagens da página e comandos validados do painel`

### Task 4: Domínio folha — parâmetros, casas e bikes, drops e mesclador

**Files:**
- Create: `PokeIdleDeck.Painel/Dominio/Parametros.cs` (de `EXT/src/domain/parametros.ts`), `CasasBikes.cs` (`casasBikes.ts`), `Drops.cs` (`drops.ts`) e `MescladorEstado.cs` (`mescladorEstado.ts`)
- Test: `PokeIdleDeck.Painel.Tests/Dominio/CasasBikesTests.cs`, `DropsTests.cs`, `MescladorEstadoTests.cs`

**Interfaces:**
- Produces:
  - **Parâmetros:** `ParametrosCombate`, `ParametrosCaptura` e as constantes `PARAMETROS_COMBATE_PADRAO` / `CAPTURA_PADRAO`, que viram `static readonly ... Padrao` em cada record.
  - **Casas e bike:** `CasaJogo`, `enum Raridade`, `static IReadOnlyList<CasaJogo> CasasBikes.LerCasas(JsonElement)`, `static Raridade? CasasBikes.LerBicicleta(JsonElement)`.
  - **Drops:** `ParametrosDrops` com `Padrao`, `static ParametrosDrops Drops.LerParametros(JsonElement)`, além das funções puras que `drops.test.ts` exercita.
  - **Mesclador:** `sealed class MescladorEstado`, com os mesmos métodos públicos da extensão, mesclando sobre `JsonObject`.
- Ruling já tomado: o zod sai e cada leitor valida o `JsonElement` à mão. Um campo inválido é ignorado, como o `safeParse` faz, e a leitura nunca lança exceção.

- [ ] **Step 1: Portar os testes**
  - Todos os `it` de `casasBikes.test.ts` (8), `drops.test.ts` (10) e `mescladorEstado.test.ts` (5).
- [ ] **Step 2: Rodar e ver falhar**
  - Run: `dotnet test PokeIdleMulti.sln -c Release --filter FullyQualifiedName~Dominio`
  - Expected: falha de compilação.
- [ ] **Step 3: Implementar** o porte 1:1.
- [ ] **Step 4: Rodar os testes**
  - Run: o mesmo comando do Step 2.
  - Expected: os 23 testes passando.
- [ ] **Step 5: Commit:** `feat: domínio base do painel (parâmetros, casas, drops, mesclador)`

### Task 5: Esquemas e EstadoJogo

**Files:**
- Create: `PokeIdleDeck.Painel/Dominio/Esquemas.cs` (de `schemas.ts`: `Hunt`, `Bola`, `Item`, `PokemonJogador`, `AutomacaoJogo`, `TabelaTipos`, `LerEspeciesCapturadas`, `LerAutomacao`, `LerQuantidades`, `LerEvento`, `IdPositivo`)
- Create: `PokeIdleDeck.Painel/Dominio/EstadoJogo.cs`
- Test: `PokeIdleDeck.Painel.Tests/Dominio/EstadoJogoTests.cs`

**Interfaces:**
- Consumes: a Task 4 inteira; `ILogPainel` da Task 2.
- Produces:
  - **Jogador:** `sealed record Jogador`, com os campos de `EXT/src/domain/estadoJogo.ts:36-56`. Os opcionais são nullable, `Itens`/`Bolas` são `IReadOnlyDictionary<string,long>` e `EspeciesCapturadas` é `IReadOnlySet<int>`.
  - **Bônus:** `sealed record BonusJogador`, `sealed record TipoBoost`.
  - **Estado:**
    - `enum ResultadoAplicacao { Welcome, Estado, Batalha, Ignorada }`
    - `sealed class EstadoJogo(ILogPainel log)`, com:
      - `ResultadoAplicacao AplicarMensagem(JsonElement msg)`, `Jogador? Jogador()`, `BonusJogador Bonus(long agoraMs)`, `PokemonJogador? PokemonAtivo()`, `Hunt? HuntPorSlug(string? slug)`;
      - as propriedades `RecebeuWelcome`, `Hunts`, `TopCatchBruto` (JsonElement?), `PokedexBruto`, `TabelaTipos`, `Bolas`, `ItensJogo`, `ParametrosCombate`, `FimDiaSazonal`, `Captura`, `Drops` e `ChanceShiny`;
      - o evento `event Action<ResultadoAplicacao>? Alterado`, no lugar de `inscrever`.
    - Não é thread-safe: só o `ServicoConta` mexe nele, numa única thread.

- [ ] **Step 1: Portar os testes**
  - Os 12 `it` de `estadoJogo.test.ts`, com `Fixtures/welcome.json` e `Fixtures/batalha-bellsprout.json`.
- [ ] **Step 2: Rodar e ver falhar**
  - Run: `dotnet test PokeIdleMulti.sln -c Release --filter FullyQualifiedName~EstadoJogo`
  - Expected: falha de compilação.
- [ ] **Step 3: Implementar** o porte 1:1.
- [ ] **Step 4: Rodar a suíte inteira**
  - Run: `dotnet test PokeIdleMulti.sln -c Release`
  - Expected: tudo passando.
- [ ] **Step 5: Commit:** `feat: estado do jogo do painel`

### Task 6: Catálogos e configuração do painel

**Files:**
- Create: `PokeIdleDeck.Painel/Dominio/Cadencia.cs`, `Catalogo.cs` (`CatalogoEspecies` e `CatalogoItens`, incluindo o `IdPorNome` novo, que pega o menor pokeId) e `GolpesPlanilhas.cs`
- Create: `PokeIdleDeck.Painel/Catalogos/CarregadorCatalogos.cs` e `FontesHttp.cs`
- Create: `PokeIdleDeck.Painel/Configuracao/ConfigPainel.cs`
- Create: `PokeIdleMulti/painel.example.json`, versionado, com os valores de `EXT/config.default.json`
- Test: `PokeIdleDeck.Painel.Tests/Dominio/CatalogoTests.cs`, `GolpesPlanilhasTests.cs`; `Catalogos/CarregadorCatalogosTests.cs`; `Configuracao/ConfigPainelTests.cs`

**Interfaces:**
- Produces:
  - **Configuração:**
    - `sealed record ConfigJogo(Uri Origem, IReadOnlyList<string> AssetsEspecies, string AssetItens, string AssetOverrides, string AssetGolpes)`
    - `sealed record ConfigPainel(NivelLog NivelLog, long SessaoMinimaMs, long PausaMaximaMs, long AmostraMinimaMs, ConfigJogo Jogo)`, com `static ConfigPainel Padrao` e `static (ConfigPainel config, IReadOnlyList<string> avisos) Carregar(string? caminhoJson)`.
    - O `Carregar` replica o `mesclarConfig`:
      - arquivo ausente → padrão sem aviso;
      - campo inválido → aviso e valor padrão;
      - `jogo.origem` e `logs` nunca são sobrescritos.
  - **Fontes:** `interface IFontesCatalogo { Task<JsonElement> BaixarJsonAsync(string caminho, CancellationToken ct); Task<string> BaixarTextoAsync(string caminho, CancellationToken ct); }`. A implementação `FontesHttp(HttpClient http, Uri origem)` monta a URL a partir de `origem`.
  - **Carregador:** `static Task<(CatalogoEspecies especies, CatalogoItens itens)> CarregadorCatalogos.CarregarAsync(ConfigJogo jogo, IFontesCatalogo fontes, ILogPainel log, CancellationToken ct)`.

- [ ] **Step 1: Portar os testes**
  - Os `it` de `catalogo.test.ts` (6, incluindo `CatalogoEspecies por nome`), `golpesPlanilhas.test.ts` (3), `carregarCatalogos.test.ts` (2) e de `shared.test.ts`: `usa o padrão e aplica overrides válidos` e `rejeita overrides inválidos e não deixa mudar origem nem logs`.
  - Fixtures: `creatures.json` e `items.json`.
- [ ] **Step 2: Rodar e ver falhar**
  - Run: `dotnet test PokeIdleMulti.sln -c Release --filter "FullyQualifiedName~Catalog|FullyQualifiedName~Golpes|FullyQualifiedName~Config"`
  - Expected: falha de compilação.
- [ ] **Step 3: Implementar.**
- [ ] **Step 4: Rodar os testes**
  - Run: o mesmo comando do Step 2.
  - Expected: todos passando.
- [ ] **Step 5: Commit:** `feat: catálogos e configuração do painel`

### Task 7: Banco SQLite por nick

**Files:**
- Create: `PokeIdleDeck.Painel/Persistencia/BancoConta.cs`, `NomeArquivoConta.cs`
- Test: `PokeIdleDeck.Painel.Tests/Persistencia/BancoContaTests.cs`

**Interfaces:**
- Produces:
  - **Nome do arquivo:** `static string NomeArquivoConta.De(string nick)`.
    - Nick em minúsculas. `[a-z0-9_-]` ficam como estão; qualquer outro caractere vira `~` seguido do código UTF-16 em 4 dígitos hexa.
    - Entre 1 e 120 caracteres; nick vazio ou só com espaços lança `ArgumentException`.
    - Resultado: `{nome}.db`.
  - **Banco:** `sealed class BancoConta : IDisposable`, com:
    - `static BancoConta Abrir(string pasta, string nick)`: cria a pasta e o esquema e liga o WAL;
    - `string Nick { get; }`, `string? LerMeta(string chave)`, `void GravarMeta(string chave, string json)`;
    - `int VersaoEsquema { get; }`, igual a 1.
  - **Esquema, versão 1:**
    - `sessoes(id TEXT PRIMARY KEY, huntSlug TEXT, inicio INTEGER NOT NULL, json TEXT NOT NULL)`, com os índices `porHunt` e `porInicio`;
    - `logs(id INTEGER PRIMARY KEY AUTOINCREMENT, segmento INTEGER NOT NULL, json TEXT NOT NULL)`, com o índice `porSegmento`;
    - `meta(chave TEXT PRIMARY KEY, valor TEXT NOT NULL)`;
    - `anunciosMercado(id TEXT PRIMARY KEY, ultimaVez INTEGER, sumiuEm INTEGER, json TEXT NOT NULL)`, com os índices `porUltimaVez` e `porSumiuEm`;
    - `vendasMercado(chave TEXT PRIMARY KEY, em INTEGER, especieId INTEGER, json TEXT NOT NULL)`, com os índices `porEm` e `porEspecie`;
    - a versão do esquema fica em `PRAGMA user_version`.
  - Toda query é parametrizada.

- [ ] **Step 1: Escrever os testes**
  - `Cria_o_esquema_com_as_cinco_tabelas_e_indices`: lê `sqlite_master`.
  - `Meta_grava_e_le_de_volta_e_sobrescreve`.
  - `Nicks_diferentes_dao_arquivos_diferentes`: `"Ash"` / `"ash "` / `"a/sh"` / `"a~002fsh"` → 4 nomes distintos.
  - `Nick_com_barra_ponto_ponto_e_acento_fica_dentro_da_pasta`: `"../x"`, `"é"`, `"a:b"` → `Path.GetDirectoryName(caminho) == pasta`.
  - `Reabrir_mantem_os_dados`.
- [ ] **Step 2: Rodar e ver falhar**
  - Run: `dotnet test PokeIdleMulti.sln -c Release --filter FullyQualifiedName~Persistencia`
  - Expected: falha de compilação.
- [ ] **Step 3: Implementar** com `Microsoft.Data.Sqlite` 8.0.11, referenciado só no `PokeIdleDeck.Painel`.
- [ ] **Step 4: Rodar os testes**
  - Run: o mesmo comando do Step 2.
  - Expected: todos passando.
- [ ] **Step 5: Commit:** `feat: banco SQLite do painel por nick`

### Task 8: painel.js

**Files:**
- Create: `PokeIdleMulti/painel.js`, embutido como recurso `painel.js` no `PokeIdleMulti.csproj`
- Create: `PokeIdleMulti/Painel.cs`, com `internal static class PainelScript { public static string Script { get; } }`, que lê o recurso como o `Bonus.Script` (`BonusGuard.cs:39`)

**Interfaces:**
- Produces, na página:
  - **Marca:** `window.__deckPainel = { versao: 1, estatisticas() }`, que devolve `{recebidas, publicadas, descartadas, erros}`. É a marca que a última versão da extensão vai procurar na fase 3.
  - **Hook:**
    - mesmo padrão `Proxy` de `recompra.js:51-62`: observa só o socket do mesmo host, guarda o último e é idempotente (se `__deckPainel` já existe, não instala de novo);
    - regras de `EXT/src/capture/hook.ts`: fila de 2000, lote de 200, `setTimeout(0)`, `PREFIXO_IGNORADO`, tipos repassados e `removerSensiveis`.
  - **Publicação:** `chrome.webview.postMessage('painel:' + JSON.stringify({tipo, recebidoEm, dados}))`, com `tipo` em `mensagem`, `diagnostico` (a cada 30 s, com as estatísticas) ou `resultadoComando`.
  - **Comandos:**
    - escuta `chrome.webview.addEventListener('message', ...)`;
    - aceita só `{origem:'deck-painel.comando', id:int, comando:{t:string,...}}` com `t` na lista de `Comandos.Tipos`;
    - sem socket aberto (`readyState !== 1`), responde `{id, t, enviado:false, motivo:'sem-conexao'}`;
    - se o `send` lançar, responde `motivo:'erro'`;
    - senão envia `JSON.stringify(comando)` e responde `enviado:true`.
  - **Erros:** qualquer exceção do script fica contida e nunca atinge o jogo.
- Ruling: o limitador e a validação completa ficam no C#, que é o único remetente. O JS só confere a lista de tipos e o socket.

- [ ] **Step 1: Escrever o `painel.js` e o `PainelScript`.** Os testes deste código são o autoteste da Task 11, porque o Deck não roda JS fora do WebView2.
- [ ] **Step 2: Build**
  - Run: `dotnet build PokeIdleMulti.sln -c Release`
  - Expected: sucesso, sem warnings novos.
- [ ] **Step 3: Commit:** `feat: script do painel que captura o socket e envia comandos`

### Task 9: ServicoConta

**Files:**
- Create: `PokeIdleDeck.Painel/Conta/ServicoConta.cs`, `Instantaneo.cs`
- Test: `PokeIdleDeck.Painel.Tests/Conta/ServicoContaTests.cs`

**Interfaces:**
- Consumes: `MensagemPagina`, `Comando`, `Comandos`, `LimitadorComandos`, `EnvelopeComando`, `ResultadoComando` (Task 3); `EstadoJogo` (Task 5); `BancoConta` (Task 7); `ILogPainel` (Task 2).
- Produces:
  - **Instantâneo:** `sealed record Instantaneo(int Conta, bool Conectado, string? Nick, string? HuntSlug, string? HuntNome, int? Level, long? Gold, DateTimeOffset? UltimaMensagemEm, long Descartadas)`.
  - **Serviço:** `sealed class ServicoConta : IAsyncDisposable`.
    - **Construtor:** `ServicoConta(int conta, string pastaBancos, ILogPainel log, Func<string, Task> postarNaPagina, TimeProvider? relogio = null, int capacidadeFila = 2000)`.
    - **Recepção:** `void ReceberDaPagina(string bruto)`.
      - É thread-safe e nunca bloqueia: põe a mensagem num `Channel` com capacidade limitada e `DropOldest`, contando os descartes.
      - Um único laço em segundo plano consome a fila e aplica no `EstadoJogo`.
    - **Instantâneo e evento:**
      - `Instantaneo Atual { get; }`, publicado por troca atômica de referência;
      - `event Action<Instantaneo>? Mudou`, disparado no laço de fundo, no máximo 4 vezes por segundo (coalescendo);
      - a UI faz o `BeginInvoke`.
    - **Banco por nick:**
      - quando o welcome traz o nick, abre `BancoConta.Abrir(pastaBancos, nick)`;
      - se o nick mudar, fecha o banco anterior e abre o do novo;
      - sem nick, não abre nada.
    - **Comandos:** `Task<ResultadoComando> EnviarAsync(Comando comando, CancellationToken ct = default)`.
      - Valida com `Comandos.ParaJson`; se for inválido, devolve `Invalido`.
      - Passa pelo `LimitadorComandos`; se bloquear, devolve `Limite`.
      - Se estiver OK: gera um id, chama `postarNaPagina(EnvelopeComando.Montar(id, json))`, espera o `resultadoComando` com o mesmo id por até 5 s e, sem resposta, devolve `Timeout`.
      - Todo comando e o resultado vão para o log em nível Info, com `t` e `motivo`, sem o conteúdo.
    - **Conectado:** é `true` depois de um `welcome` e enquanto chegarem mensagens ou diagnósticos com menos de 90 s.

- [ ] **Step 1: Escrever os testes**, com `FakeTimeProvider` próprio e `LogMemoria`:
  - `Welcome_preenche_nick_hunt_e_conectado` (fixture `welcome.json`, embrulhada como `painel:` + envelope).
  - `Troca_de_nick_fecha_um_banco_e_abre_outro`: welcome A e depois welcome B → existem os 2 arquivos `.db`, e `meta` de A não recebe nada gravado depois da troca.
  - `Rajada_maior_que_a_fila_conta_descartes_e_nao_bloqueia`: 10.000 `ReceberDaPagina` com o laço pausado (um gancho interno de teste via `InternalsVisibleTo`) → retorna em menos de 200 ms, e `Descartadas` > 0 depois de soltar o laço.
  - `Comando_valido_vai_para_a_pagina_e_volta_enviado`.
  - `Comando_invalido_nao_chega_na_pagina`.
  - `Segundo_comando_do_mesmo_tipo_em_menos_de_900ms_e_recusado_por_limite`.
  - `Sem_resposta_em_5s_vira_timeout`.
  - `Resposta_sem_conexao_da_pagina_volta_como_SemConexao`.
  - `Sem_mensagem_ha_90s_fica_desconectado`.
- [ ] **Step 2: Rodar e ver falhar**
  - Run: `dotnet test PokeIdleMulti.sln -c Release --filter FullyQualifiedName~ServicoConta`
  - Expected: falha de compilação.
- [ ] **Step 3: Implementar.**
- [ ] **Step 4: Rodar a suíte inteira**
  - Run: `dotnet test PokeIdleMulti.sln -c Release`
  - Expected: tudo passando.
- [ ] **Step 5: Commit:** `feat: serviço por conta do painel`

### Task 10: Barra lateral e PainelLateral

**Files:**
- Modify: `PokeIdleMulti/DeckForm.cs` (`BuildBar` em :204-286, encaixe em :195-198 e `UpdateBar`)
- Create: `PokeIdleMulti/PainelLateral.cs`
- Modify: `PokeIdleMulti/DeckConfig.cs`: `PainelVisivel bool = true`, `PainelLargura int = 380`, `PainelConta int = 0`, `PainelAba string = "sessao"`
- Modify: `PokeIdleMulti/AccountPane.cs`:
  - injetar `PainelScript.Script` depois do `Bonus.Script` (:259);
  - no `WebMessageReceived` (:237), mensagens que começam com `MensagemPagina.Prefixo` disparam o evento novo `event Action<AccountPane, string>? PainelMensagem`;
  - método novo `Task PostarNoPainelAsync(string json)`, que chama `CoreWebView2.PostWebMessageAsJson` na thread de UI via `BeginInvoke`.

**Interfaces:**
- Consumes: `ServicoConta`, `Instantaneo` (Task 9); `ConfigPainel`, `CarregadorCatalogos` (Task 6); `LogArquivoRotativo` (Task 2).
- Produces:
  - **`PainelLateral`:** `sealed class PainelLateral : UserControl`, com:
    - `event Action<int>? ContaEscolhida`, `void MostrarContas(IReadOnlyList<string> nomes, int selecionada)`, `void Mostrar(Instantaneo i)`;
    - no topo, um `ComboBox` "Conta 1..4", com os nomes de `AccountNames`;
    - um `TabControl` com as abas Sessão, Hunts, Top Catch, Progresso, Time, Economia, Drops, Bestiário, Histórico, Automação, Mercado e Opções, vazias nesta fase;
    - acima das abas, uma linha de status: "● conectado / ○ sem conexão · {nick} · {hunt} · Nv {level}".
  - **`DeckForm`:**
    - cria 4 `ServicoConta`, com `pastaBancos = Path.Combine(_root, "painel")` e um log `LogArquivoRotativo(Path.Combine(_root, "painel", "logs"), ...)`;
    - liga `pane.PainelMensagem → servico.ReceberDaPagina` e `postarNaPagina → pane.PostarNoPainelAsync`;
    - mostra o `Instantaneo` da conta selecionada;
    - carrega `ConfigPainel` de `Path.Combine(_root, "painel.json")` e manda os avisos para o log;
    - carrega os catálogos em segundo plano. Nesta fase eles só são carregados e registrados em log, ainda sem uso.
  - **Barra lateral:**
    - `_bar` passa a usar `Dock = Left` e `LayoutStyle = VerticalStackWithOverflow`;
    - os itens alinhados à direita ficam no pé da barra;
    - nenhum item sai, e entra o botão novo `▤ Painel`, que mostra e esconde o painel;
    - os textos podem encurtar, desde que o tooltip continue completo.
  - **Encaixe:** `_grid` (Fill), `Splitter` e `PainelLateral` (Right), `_bar` (Left) e `_status` (Bottom). A largura vem de `PainelLargura`, e cada mudança é salva.
  - **Thread de UI:** o evento `ServicoConta.Mudou` só chega à UI por `BeginInvoke`, e só para a conta selecionada.

- [ ] **Step 1: Implementar** a barra lateral, o painel, as ligações e a configuração.
- [ ] **Step 2: Build e autoteste atual**
  - Run: `dotnet build PokeIdleMulti.sln -c Release`, depois `PokeIdleMulti\bin\Release\net8.0-windows\PokeIdleMulti.exe --self-test` e leitura de `%TEMP%\PokeIdleDeck-selftest.txt`.
  - Expected: build sem warnings novos.
  - No autoteste, nenhuma verificação que passava passa a falhar. Hoje há 2 falhas conhecidas, que vieram antes deste plano: "botão da extensão no cabeçalho da conta 1" e o "🧩" cortado em colunas. Elas aparecem por nome no ledger e no relatório final.
- [ ] **Step 3: Commit:** `feat: barra lateral e painel da direita com seletor de conta`

### Task 11: Autoteste do painel

**Files:**
- Modify: `PokeIdleMulti/DeckForm.cs`: verificações novas no `RunSelfTestAsync` (:3417), usando o mesmo socket fingido de :3651-3666.

**Interfaces:**
- Consumes: todo o resto.

- [ ] **Step 1: Escrever as verificações**, com o `Check(nome, ok, detalhe)` existente:
  - `painel: o welcome da conta 1 chega ao serviço; o painel mostra conectado, o nick e a hunt`. O socket fingido manda o welcome com `nick: 'teste'` e uma hunt; espera até 3 s por `Instantaneo.Nick == "teste"`, com o painel na conta 1.
  - `painel: trocar a conta no seletor troca o que aparece e não manda nada ao jogo`. A conta 2 recebe welcome com `nick: 'outra'`; escolhe a conta 2 → o status mostra "outra", e `window.__enviados` das duas contas continua vazio.
  - `painel: comando vai pelo socket e volta enviado; sem socket aberto volta sem-conexao`:
    - `EnviarAsync(new TopCatchPedir())` → `Enviado` e `__enviados` contém `{t:'topcatch.pedir'}`;
    - com `readyState` fingido em 3 → `SemConexao`.
  - `painel: com a extensão de teste carregada, o jogo, a extensão e o painel recebem a mesma mensagem`. Usar a extensão de teste do autoteste (:3327) ou um segundo hook `Proxy` instalado antes do `painel.js`, que conta as mensagens; o contador e o painel recebem as mesmas N mensagens.
  - `painel: recarregar a página troca o socket acompanhado`. Recarregar a conta 1, criar o socket fingido de novo → um comando vai pelo socket novo.
  - `painel: a barra lateral mostra todos os itens, sem overflow, com a janela em 1280x800`. Verifica `_bar.OverflowButton.Visible == false`, e cada item com `Visible` e `Bounds` dentro de `_bar.ClientRectangle`.
  - `painel: o banco da conta 1 foi criado com o nick e o log do painel não tem token`. O welcome fingido leva `token: 'segredo-painel'`. Existe `painel\teste.db`, e nenhum arquivo em `painel\logs` contém `segredo-painel`.
- [ ] **Step 2: Rodar e ver as novas verificações**
  - Run: `PokeIdleMulti\bin\Release\net8.0-windows\PokeIdleMulti.exe --self-test`, depois ler o relatório.
  - Expected:
    - as 7 verificações "painel:" com `OK`;
    - nenhuma regressão em relação ao Step 2 da Task 10.
  - Se alguma falhar, seguir `superpowers:systematic-debugging`.
- [ ] **Step 3: Commit:** `test: autoteste do painel nativo`

### Task 12: Documentação e CHANGELOG

**Files:**
- Create: `CHANGELOG.md` na raiz, se não existir, no formato Keep a Changelog. Entrada `[Não lançado]` com a barra lateral, o painel e a base do painel nativo.
- Modify: `README.md`, nova seção "Painel nativo":
  - o que a fase 1 entrega;
  - onde ficam `painel\*.db`, `painel\logs` e `painel.json`;
  - o `painel.example.json`;
  - como rodar `dotnet test PokeIdleMulti.sln -c Release` e o autoteste.

- [ ] **Step 1: Escrever.**
- [ ] **Step 2: Rodar tudo**
  - Run: `dotnet test PokeIdleMulti.sln -c Release`, `dotnet build PokeIdleMulti.sln -c Release`, `dotnet format PokeIdleMulti.sln --verify-no-changes --include PokeIdleDeck.Painel PokeIdleDeck.Painel.Tests` e o autoteste.
  - Expected: tudo verde, exceto as 2 falhas antigas do autoteste, citadas por nome.
- [ ] **Step 3: Commit:** `docs: painel nativo fase 1 no README e CHANGELOG`

---

## Próximos planos

Um plano por fase do design, escrito quando a fase anterior terminar:

- **Fase 2:** Sessão e resumo.
- **Fase 3:** Hunts, Top Catch, a automação inteira, a aba Automação, a Reposição no lugar da recompra do Deck e a última versão da extensão.
- **Fase 4:** as demais abas.
- **Fase 5:** Opções, backup, importação e a retirada da extensão.
