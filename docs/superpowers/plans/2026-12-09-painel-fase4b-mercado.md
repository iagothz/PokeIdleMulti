# Painel nativo, fase 4b (Mercado) — plano de implementação

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** aba Mercado nativa, com a varredura do Mercado, as oportunidades por preço justo e os anúncios sumidos, em paridade com a extensão.

**Architecture:** porte direto dos módulos da extensão (oráculo em `C:\Users\iagoz\source\repos\iagothz\pokeidle-helper`, chamado EXT) para `PokeIdleDeck.Painel`, com os testes dela portados para xUnit. O serviço do Mercado vive dentro do `ServicoConta` (um por conta), recebe as mensagens `market` pelo mesmo laço e manda `market.listar` e `market.historicoGlobal`, que já são comandos de leitura liberados no modo simulação. A aba WinForms segue o padrão `AbaRolavel` da fase 4a.

**Tech Stack:** .NET 8, WinForms, Microsoft.Data.Sqlite, xUnit.

**Spec:** `docs/superpowers/specs/2026-12-08-painel-nativo-design.md` (fase 4: "Mercado, incluindo a varredura").

## Global Constraints

- Textos da interface iguais aos da extensão (pt-BR), copiados de `EXT/src/ui/AbaMercado.tsx` e `EXT/src/content/servicoMercado.ts`.
- Tabelas `anunciosMercado` e `vendasMercado` já existem no `BancoConta`; o JSON gravado segue o formato do IndexedDB da extensão (a fase 5 importa direto).
- Preferências do Mercado por nick na tabela `meta` (chave `pokeidleHelper.mercado`), lidas com as mesmas faixas de `EXT/src/shared/preferenciasMercado.ts`.
- Sem comentários no código; sem dados sensíveis nos logs.

## Review Focus

- Resposta `market` chegando com o nick ainda desconhecido: a vitrine é ignorada, sem gravar `meu` errado.
- Recusa de comando (limite por minuto) no meio da varredura: a varredura espera e retoma, sem travar em "vendas".
- Banco com falha: aviso `AVISO_BANCO` na aba, sem exceção subir ao laço da conta.
- Preferências fora da faixa no `meta`: lidas com os limites, nunca quebram o painel.
- Troca de conta no painel durante a varredura: a varredura é da conta, não do painel, e continua.

---

### Task 1: Domínio e análises puras

**Files:** `Dominio/Mercado.cs`, `Dominio/PreferenciasMercado.cs`, `Analise/PrecoJusto.cs`, `Analise/OportunidadesMercado.cs`; testes em `Tests/Dominio/MercadoTests.cs`, `Tests/Dominio/PreferenciasMercadoTests.cs`, `Tests/Analise/PrecoJustoTests.cs`, `Tests/Analise/OportunidadesMercadoTests.cs`.

- [ ] Portar os `it` de `EXT/tests/unit/{mercado,preferenciasMercado,precoJusto,oportunidadesMercado}.test.ts` (RED).
- [ ] Portar `domain/mercado.ts` (`LerRespostaMercado(JsonNode, long agora, string? nick)`), `shared/preferenciasMercado.ts`, `analysis/precoJusto.ts`, `analysis/oportunidadesMercado.ts` (GREEN).

### Task 2: Varredura

**Files:** `Mercado/VarreduraMercado.cs`; teste `Tests/Mercado/VarreduraMercadoTests.cs`.

- [ ] Portar `EXT/tests/unit/varreduraMercado.test.ts` e `EXT/src/content/varreduraMercado.ts`; o `enviar` recebe `Comando` (`Comando.MarketListar`/`Comando.MarketHistoricoGlobal`) e devolve bool.

### Task 3: Repositório

**Files:** `Persistencia/RepositorioMercado.cs`; teste `Tests/Persistencia/RepositorioMercadoTests.cs` (banco SQLite temporário, como os testes do `BancoConta`).

- [ ] Portar `EXT/tests/unit/repositorioMercado.test.ts` e `persistence/repositorioMercado.ts` sobre as tabelas existentes; `inicioUltimaVarredura` na `meta`.

### Task 4: Serviço e ligação na conta

**Files:** `Mercado/ServicoMercado.cs`; `Conta/ServicoConta.cs` (mensagem `market`, tique, resultado de comando), `Conta/AplicacaoConta*.cs` se preciso; teste `Tests/Mercado/ServicoMercadoTests.cs`.

- [ ] Portar `EXT/tests/unit/servicoMercado.test.ts` e `content/servicoMercado.ts`. `ModeloMercado` exposto por `IConsultaConta` / ações `Varrer`, `Parar`, `SalvarPreferenciasMercado` no `ServicoConta`.

### Task 5: Vista e aba

**Files:** `Apresentacao/VistaMercado.cs`, `PokeIdleMulti/Painel/AbaMercado.cs`, `PainelLateral.cs`; teste `Tests/Conta/MercadoContaTests.cs`.

- [ ] Portar os `it` de `describe('aba Mercado')` em `EXT/tests/unit/ui.test.tsx` para a vista; aba com botões Varrer/Parar, campos de preferências, tabela de oportunidades e de sumidos; registrar `"mercado"`.

### Task 6: Self-test, CHANGELOG e commit

- [ ] Self-test: uma resposta `market` fingida grava anúncios e a aba Mercado desenha; `%TEMP%\PokeIdleDeck-mercado.png`.
- [ ] CHANGELOG; testes, format, build; commit `feat: painel nativo fase 4b com Mercado e varredura`.
