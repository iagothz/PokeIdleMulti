# Painel nativo, fase 5 (fechamento) — Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Fechar o painel nativo com a aba Opções, o backup automático por conta em arquivo, a importação dos dados da extensão (IndexedDB) e a retirada da extensão PokeIdle Helper de cada conta importada.

**Architecture:** O domínio do backup é um porte de `domain/backup.ts` e `content/backupArquivo.ts`. A gravação vai direto para o disco, numa classe de persistência. A importação lê o IndexedDB `pokeidle-helper` da página de cada conta, uma página de registros por vez, com `Runtime.evaluate` (`awaitPromise`). Cada lote chega ao laço da conta, que grava no banco sem sobrescrever o que é nativo. No fim, confere se toda chave importada existe no banco e marca a conta no `meta`. A extensão é desligada só no perfil da conta importada, com `EnableAsync(false)`, e pode ser religada na tela de Extensões.

**Tech Stack:** .NET 8, WinForms, WebView2, Microsoft.Data.Sqlite, xUnit.

**Spec:** docs/superpowers/specs/2026-12-08-painel-nativo-design.md (seção "Fase 5 — Fechamento").

## Global Constraints

- Formato do backup idêntico ao da extensão: `formato: "pokeidle-helper-backup"`, `versao`, `geradoEm`, `sessoes`, mais `parte` e `partes`. Partes de até 1 400 000 bytes.
- Caminho: `Downloads\pokeidle-helper\<pastaDaConta(nick)>\pokeidle-helper-backup.json`, e `-parte-N.json` da segunda em diante. Sobrescreve.
- `pastaDaConta`: troca o que não for `[A-Za-z0-9_-]` por `_` e corta em 32 caracteres.
- Backup automático: a cada 5 min, com sessão aberta, e ao fechar cada sessão. Ligado por padrão.
- A importação roda uma vez por conta. Só marca a conta como importada se toda chave lida estiver no banco.
- Nunca criar o IndexedDB: se `indexedDB.databases()` não listar `pokeidle-helper`, a conta é marcada com zero registros. Um `open` sem banco criaria a versão 1 vazia e quebraria a migração da extensão.
- Sem comentários no código; nada de nick no log; queries parametrizadas.

## Review Focus

1. Conta sem a extensão instalada: marcada como importada com zero registros, sem criar banco na origem.
2. Sessão já existente no nativo com mais `msAtivo` que a da extensão: fica a nativa (regra de `mesclarSessoes`).
3. Página que recarrega no meio da importação: a falha não marca nada, e a importação tenta de novo no próximo welcome.
4. Disco sem permissão em Downloads: a mensagem aparece na aba, sem exceção no laço.
5. Backup importado de arquivo com sessões inválidas: conta as inválidas e grava só as boas.

---

### Task 1: Domínio do backup

**Files:** Create `PokeIdleDeck.Painel/Dominio/Backup.cs`; Test `PokeIdleDeck.Painel.Tests/Dominio/BackupTests.cs`

**Interfaces — Produces:**
- `Backup.Formato = "pokeidle-helper-backup"`
- `Backup.MaxBytesPorParte = 1_400_000`
- `Backup.Partes(IReadOnlyList<Sessao>, string versao, long agora, int maxBytes = MaxBytesPorParte) : IReadOnlyList<string>`
- `Backup.Ler(JsonNode?) : LeituraBackup(IReadOnlyList<Sessao> Sessoes, int Invalidas, bool FormatoValido)`
- `Backup.Mesclar(IDictionary<string,Sessao>, IEnumerable<Sessao>) : ResultadoMescla(int Novas, int Atualizadas, int Mantidas)`
- `Backup.PastaDaConta(string? nick) : string?`
- `Backup.NomeDaParte(int indice) : string`

- [ ] Testes portados de `tests/unit/backup.test.ts` e `backupArquivo.test.ts`: leitura de array ou de `{sessoes}`, inválidas contadas, mescla por `msAtivo`, partição, nomes de parte, pasta da conta. Ver o RED.
- [ ] Implementar e ver o GREEN.

### Task 2: Backup na conta e gravação em arquivo

**Files:** Create `PokeIdleDeck.Painel/Persistencia/GravadorBackup.cs`, `PokeIdleDeck.Painel/Conta/AplicacaoConta.Backup.cs`; Modify `ServicoConta.cs`, `ModeloConta.cs`; Test `Tests/Persistencia/GravadorBackupTests.cs`, `Tests/Conta/BackupContaTests.cs`

**Interfaces — Produces:**
- `GravadorBackup(string raiz).Gravar(string conta, IReadOnlyList<string> partes) : IReadOnlyList<string>`: caminhos relativos com `\`; escreve num `.tmp` e depois move.
- `AplicacaoConta`:
  - `bool BackupAutomatico`;
  - `DefinirBackupAutomatico(bool)`, gravado no meta `painel.backupAutomatico`;
  - `ResultadoBackup FazerBackup(GravadorBackup)`, com `ResultadoBackup(bool Ok, IReadOnlyList<string> Arquivos, string? Erro)`;
  - `ResumoImportacaoBackup ImportarBackup(IReadOnlyList<string> textos)`;
  - `void LimparHistorico()`;
  - `event Action? SessaoEncerrada`.
- `ServicoConta`:
  - `FazerBackup()`, `ImportarBackup(textos)`, `DefinirBackupAutomatico(bool)`, `LimparHistorico()`;
  - um tique de 5 min para o backup automático;
  - o resultado vai para `ModeloConta.Backup` como `EstadoBackup(bool Automatico, string? Mensagem)`.

- [ ] RED/GREEN: gravar duas partes; a pasta da conta é criada; uma raiz inválida devolve erro sem lançar exceção; importar dois textos (um inválido) soma os resultados; limpar apaga sessões do banco e da memória; o preferido persiste entre aberturas.

### Task 3: Importação do IndexedDB da extensão

**Files:** Create `PokeIdleDeck.Painel/Importacao/ImportacaoExtensao.cs`, `AplicacaoConta.Importacao.cs`; Test `Tests/Importacao/ImportacaoExtensaoTests.cs`

**Interfaces — Produces:**
- `ImportacaoExtensao.Lojas = ["sessoes","logs","meta","anunciosMercado","vendasMercado"]`
- `ImportacaoExtensao.ScriptExiste : string`: devolve `true` ou `false` a partir de `indexedDB.databases()`.
- `ImportacaoExtensao.ScriptPagina(string loja, string? depoisDe, int limite) : string`: devolve `{registros:[{chave, valor}], fim}`; as chaves são JSON das chaves do IDB.
- `AplicacaoConta`:
  - `bool ImportacaoFeita`;
  - `void ImportarLote(string loja, JsonArray registros)`:
    - sessões: mescla por `msAtivo`;
    - logs: insere com o segmento;
    - meta: `INSERT OR IGNORE`;
    - anúncios e vendas: `INSERT OR IGNORE`;
  - `bool ConcluirImportacao(IReadOnlyDictionary<string,int> lidos)`: confere as chaves, grava o meta `painel.importacaoExtensao` e recarrega o histórico e o Mercado.
- `ServicoConta`:
  - `Task<bool> ImportacaoPendenteAsync()`;
  - `Task ImportarLoteAsync(loja, registros)`;
  - `Task<bool> ConcluirImportacaoAsync(lidos)`;
  - `event Action? BancoAberto`.

- [ ] RED/GREEN: lote de sessões mescla; meta não sobrescreve a chave nativa; anúncios e vendas entram com os índices; concluir com uma chave faltando não marca; concluir certo marca e o Histórico vê as sessões.

### Task 4: Orquestração no Deck e retirada da extensão

**Files:** Create `PokeIdleMulti/ImportadorExtensao.cs`; Modify `DeckForm.Painel.cs`

- Em `BancoAberto` de cada conta, se a importação estiver pendente:
  - checa se o banco existe na página (se não existir, conclui com tudo zero);
  - lê cada loja em páginas de 500 e manda os lotes;
  - conclui;
  - se deu certo, desliga a extensão "PokeIdle Helper" no perfil daquela conta.
- Falha (página recarregou, JS deu erro): registra no log e tenta de novo no próximo `BancoAberto`.
- Uma importação por conta de cada vez.

### Task 5: Aba Opções

**Files:** Create `PokeIdleDeck.Painel/Apresentacao/VistaOpcoes.cs`, `PokeIdleMulti/Painel/AbaOpcoes.cs`; Modify `PainelLateral.cs`, `DeckForm.Painel.cs`; Test `Tests/Apresentacao/VistaOpcoesTests.cs`

- Backup:
  - caixa "Baixar backup automaticamente (a cada 5 min e ao fechar cada sessão)";
  - "Fazer backup agora";
  - "Importar backup…" (OpenFileDialog com seleção múltipla);
  - "Abrir pasta do backup";
  - texto explicativo e a mensagem do resultado.
- Importação da extensão: estado (pendente, feita em dd/MM HH:mm com contagens, ou sem dados) e o botão "Importar de novo".
- "Limpar histórico" com a confirmação "Apagar todas as sessões salvas?" e os botões "Sim, apagar" e "Cancelar".
- Diagnóstico:
  - versão do Deck;
  - login capturado;
  - espécies no catálogo;
  - sessões salvas;
  - arquivo do banco;
  - "Abrir pasta de logs".

### Task 6: Autoteste, CHANGELOG, commit

- Autoteste:
  - a aba Opções mostra "Backup em arquivo";
  - "Fazer backup agora" grava o arquivo numa raiz temporária;
  - a importação de um IndexedDB falso (criado pelo teste numa origem de teste) leva as sessões ao Histórico.
- CHANGELOG, depois test, format e build.
- Commit `feat: painel nativo fase 5 com Opções, backup e importação da extensão`.
