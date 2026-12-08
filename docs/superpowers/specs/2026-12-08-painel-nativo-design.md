# Painel nativo no PokeIdle Deck — design

Data: 2026-12-08
Repositório: `PokeIdleMulti` (branch de trabalho `feature/deck-pessoal`)
Origem das funções: extensão `pokeidle-helper` (repositório irmão, TypeScript, ~17,6 mil linhas, 584 testes vitest)

## 1. Intenção

O usuário não quer mais instalar e atualizar a extensão `pokeidle-helper` dentro do Deck. Todas as funções dela passam a existir dentro do próprio `.exe`, reescritas em C# nativo.

Junto com isso, a interface do Deck muda:

- a barra de ferramentas de cima vira uma **barra lateral à esquerda**;
- as funções da extensão ficam num **painel à direita**.

O Deck passa a ser o **único lugar** dessas funções. A extensão fica congelada na versão atual e não recebe mais funções novas.

## 2. Objetivos, não-objetivos e anti-objetivos

### Objetivos

- Paridade de funções com a extensão, nas 12 abas:
  - Sessão, Hunts e Top Catch (as principais);
  - Progresso, Time, Economia, Drops, Bestiário, Histórico, Automação, Mercado e Opções;
  - mais o resumo do topo do painel.
- Uma conta por vez no painel, escolhida num seletor no topo.
- Nada para instalar: tudo vai embutido no `.exe` single-file, como já acontece com `bonus.js`, `pvp.js` e `recompra.js`.
- O usuário nunca fica sem uma função no meio da migração.

### Não-objetivos

- Manter a extensão evoluindo em paralelo. Ela fica congelada, com uma única exceção, descrita na fase 3.
- Mudar regras de negócio, fórmulas ou recomendações durante a portabilidade. A primeira versão é uma tradução fiel; melhorias vêm depois.
- Suportar navegador fora do Deck.

### Anti-objetivos (falham o projeto mesmo que "funcione")

- Duas automações mandando comandos para a mesma conta ao mesmo tempo, uma da extensão e outra nativa.
- Perder o histórico, as sessões ou os dados de Mercado que a extensão já acumulou.
- Um painel que trava a interface do Deck. O processamento do protocolo não pode rodar na thread de UI.
- Automação que para quando o painel mostra outra conta. Ela roda para todas as contas, sempre.

## 3. Restrições

- Plataforma: .NET 8, WinForms e WebView2 (`Microsoft.Web.WebView2` 1.0.2903.40), igual ao Deck atual.
- O protocolo do jogo continua sendo lido do WebSocket dentro da página. Por isso continua existindo um script pequeno injetado em cada conta, com `AddScriptToExecuteOnDocumentCreatedAsync`, como o `bonus.js`.
- O jogo atualiza com frequência: hoje está na versão 1.528.12, e a extensão foi validada até a 1.496.0. A camada que interpreta o protocolo precisa continuar isolada e testável, como é hoje em `domain/schemas.ts` e `domain/estadoJogo.ts`.
- Regras do checklist do usuário (`~/.claude/CLAUDE.md`):
  - TDD;
  - camadas separadas;
  - dependências com versão fixada;
  - logs estruturados com rotação e sem dados sensíveis (token de sessão, cookies);
  - configuração externa;
  - CHANGELOG;
  - nada de commit sem pedido expresso.

## 4. Abordagens consideradas

| Abordagem | Como seria | Ganha | Perde |
|---|---|---|---|
| **A. Reescrever em C# nativo** (escolhida) | Domínio, análise, automação e persistência em C#; UI em WinForms; script injetado só para o WebSocket e os comandos | Um código só, na linguagem do Deck; nada para instalar; testes em C# | Portar cerca de 17,6 mil linhas e 584 testes; UI nativa mais trabalhosa que Preact |
| B. Embutir a extensão no `.exe` | Mesmo código TypeScript, empacotado como recurso e carregado pelo Deck automaticamente | Pouco trabalho; nada muda no comportamento | Continua sendo uma extensão, só que escondida; o painel continua dentro da página, e não ao lado |
| C. Portar o TypeScript para um painel WebView2 | O bundle da extensão roda num WebView2 lateral, conversando com o Deck | Reaproveita a UI | Duas linguagens para sempre; ponte complexa entre o WebView lateral e o de cada conta |

O usuário escolheu a **A**, porque quer um único código, nativo, e nenhuma instalação.

## 5. Decisões do usuário

- A barra de cima vira barra lateral à esquerda, com todos os itens atuais:
  - layout: Grade, Colunas e Foco;
  - contas: Conta 1 a Conta 4;
  - Eco, Zoom e +;
  - Pontos da Twitch e da Kick;
  - Lives, Extensões, ULTRA e Tela cheia.
- O painel da direita mostra uma conta por vez, com o seletor no topo.
- A reescrita é em C# nativo, e o Deck passa a ser o único lugar das funções.
- As abas principais são Sessão, Hunts e Top Catch, e elas definem a ordem das fases.
- A Reposição nativa substitui a recompra própria do Deck.

## 6. Fases

Cada fase entrega algo usável sozinho. Até o fim da fase 5, a extensão continua carregada no Deck como hoje, e cada área só sai dela quando a versão nativa daquela área está pronta.

### Fase 1 — Base

- **Barra lateral:** substitui a barra de cima, sem perder nenhum item nem atalho. O que hoje é texto vira ícone com tooltip e texto curto.
- **Painel da direita:**
  - largura ajustável e salva;
  - botão na barra lateral para mostrar e esconder;
  - seletor de conta no topo;
  - abas ainda vazias.
- **Script injetado (`painel.js`, recurso embutido)**, portado de `src/capture/hook.ts` e `src/capture/comandos.ts`:
  - intercepta o WebSocket do jogo;
  - manda os frames para o C# com `chrome.webview.postMessage`, usando um prefixo próprio para não colidir com as mensagens que o `AccountPane` já trata;
  - recebe comandos do C# e os envia pelo socket.
- **Camada de domínio em C#:**
  - interpretação do protocolo e estado do jogo, portados de `domain/schemas.ts` e `domain/estadoJogo.ts`;
  - catálogos (`domain/catalogo.ts`, `content/carregarCatalogos.ts`), baixados dos mesmos assets do jogo.
- **Persistência:** um banco SQLite por conta.
- **Logs** do painel, com rotação.
- **Critério de aceite:**
  - com 4 contas abertas, o painel mostra que recebe o estado do jogo da conta selecionada (conectado, nick, mapa atual);
  - trocar a conta no seletor troca o que aparece, sem afetar o jogo.

### Fase 2 — Sessão e resumo

- **O que entra:**
  - aba Sessão (`ui/AbaSessao.tsx`, `ui/DetalheSessao.tsx`);
  - resumo do topo (`ui/Resumo.tsx`);
  - análises de que elas dependem: `domain/sessao.ts`, `content/resumoSessao.ts`, `analysis/detalheSessao.ts`, `analysis/projecao.ts`, `analysis/taxas.ts` e o que mais for importado.
- **Critério de aceite:**
  - os números da Sessão nativa batem com os da extensão na mesma conta e no mesmo período (verificação lado a lado, com as duas ligadas);
  - os testes vitest dessas áreas têm equivalentes em xUnit com os mesmos valores.

### Fase 3 — Hunts, Top Catch e automação inteira

- **O que entra:**
  - aba Hunts (função `AbaHunts` em `ui/Painel.tsx`, `analysis/ranking.ts`, `analysis/recomendacao.ts`, `analysis/simulador.ts`, entre outros);
  - aba Top Catch (`ui/AbaTopCatch.tsx`, `domain/topCatch.ts`, `analysis/topCatch.ts`);
  - **o motor de automação completo** (`content/automacao/*`, cerca de 1,1 mil linhas): viagem, rotação, Top Catch, captura nos caídos, AutoBall/Dex, farm de item e reposição.
- **Aba Automação (configuração)**, antecipada da fase 4: sem ela não haveria como ligar, desligar ou ajustar a automação nativa entre as fases 3 e 4. *(Escolha minha.)*
- **Corte da automação:** a automação passa da extensão para o Deck **de uma vez**. Sai uma **última versão da extensão**, a única mudança na extensão congelada, que faz duas coisas quando a página expõe `window.__deckPainel` (marca definida pelo `painel.js`):
  - desliga a própria automação;
  - publica as preferências que guarda em `chrome.storage.local` (config, painel, automação, Mercado) numa chave de `localStorage` da origem pokeidle.io, para o Deck ler. O `chrome.storage` não é alcançável de outro jeito.
- **Trava** *(escolha minha)*: o Deck lê a versão da extensão instalada em cada perfil (`ExtensionStore`) e só liga a automação nativa numa conta se essa versão for igual ou posterior à última. Senão, avisa no painel e a automação nativa fica desligada naquela conta. Essa regra tem teste.
- **Recompra** *(decisão do usuário)*: a Reposição nativa substitui a recompra própria do Deck (`recompra.js`, `Restock.cs`, `RestockWindow.cs`), que é removida nesta fase. Assim só um código manda `shop.buy`. As configurações da recompra do Deck são migradas para a Reposição nativa quando houver equivalente. O `pvp.js` continua, mas o `auto.set` dele e o do AutoBall/Dex nativo precisam combinar o estado: um não pode sobrescrever os campos do outro.
- **A automação roda para as 4 contas** o tempo todo, independente da conta mostrada no painel. O painel só muda o que se vê.
- As preferências de cada conta são importadas na primeira execução desta fase, a partir da chave publicada pela última versão da extensão.
- **Critério de aceite:**
  - a automação nativa faz as mesmas ações que a da extensão faria nos cenários cobertos pelos testes portados;
  - nenhuma conta recebe comandos duplicados (verificar no log de comandos enviados).

### Fase 4 — Restante das abas

- **O que entra:** Progresso, Time, Economia, Drops, Bestiário, Histórico e Mercado, incluindo a varredura do Mercado (`content/varreduraMercado.ts`, `content/servicoMercado.ts`).
- **Critério de aceite:** paridade lado a lado com a extensão em cada aba, e testes portados.

### Fase 5 — Fechamento

- **O que entra:**
  - aba Opções;
  - backup automático por conta (hoje feito pelo service worker da extensão via `chrome.downloads`), que passa a gravar direto em arquivo;
  - importação dos dados da extensão;
  - retirada da extensão do Deck.
- **Importação** *(escolha minha)*: os arquivos de backup da extensão só trazem sessões (`domain/backup.ts`), então não bastam. O Deck lê o IndexedDB da extensão direto na página de cada conta, com `ExecuteScriptAsync`. O content script grava na origem pokeidle.io, então a página alcança esse banco. Entram:
  - sessões;
  - logs;
  - `meta`;
  - anúncios e vendas do Mercado.

  As preferências já vieram na fase 3. A importação roda uma vez por conta, antes de a extensão ser retirada, e só marca a conta como importada se as contagens de registros baterem.
- **Retirada:** a extensão deixa de ser carregada pelo Deck. A tela de Extensões continua existindo para outras extensões.
- **Critério de aceite:** depois de importar, o Histórico e o Mercado nativos mostram os mesmos registros que a extensão mostrava.

## 7. Arquitetura proposta

*Escolhas minhas, que o usuário pode corrigir.*

```
PokeIdleMulti/                       (WinForms: barra lateral, painel, abas, AccountPane)
PokeIdleDeck.Painel/                 (biblioteca sem WinForms)
  Protocolo/    frames → eventos tipados  (schemas.ts, protocolo.ts)
  Dominio/      estado do jogo, sessão, catálogos, top catch, backup
  Analise/      porte de src/analysis/*
  Automacao/    porte de src/content/automacao/*
  Persistencia/ SQLite por conta (Microsoft.Data.Sqlite, versão fixada)
PokeIdleDeck.Painel.Tests/           (xUnit, versão fixada; testes portados do vitest)
```

- **Testes:** o Deck hoje não tem projeto de testes, só o `--self-test` embutido. Por isso, a lógica do painel ganha um projeto xUnit, e as verificações de integração que precisam do WebView2 vão para o self-test existente.
- **Fluxo de dados:**
  1. O `painel.js` faz `postMessage`.
  2. O `AccountPane` repassa a mensagem para um serviço de conta (um por conta, fora da thread de UI).
  3. O serviço atualiza estado, sessão, persistência e automação.
  4. A UI do painel assina os eventos só da conta selecionada e redesenha via `BeginInvoke`, com limite de frequência.
- **Comandos:** a automação gera comandos. O serviço de conta os manda para o `painel.js` (`PostWebMessageAsJson` ou `ExecuteScriptAsync`), que os envia pelo socket. Todo comando enviado é registrado no log.
- **Volume:** o `painel.js` repassa só os tipos de mensagem que o domínio usa, para não inundar o canal com frames irrelevantes.
- **Identidade da conta** *(escolha minha)*: os dados pertencem à conta do jogo, não à posição no Deck. O banco é por nick (`%LOCALAPPDATA%\PokeIdleMulti\painel\{nick}.db`), do mesmo jeito que a extensão separa os backups (`pastaDaConta`). Se outro login entrar na Conta 2, ele usa o próprio banco. Antes de o jogo informar o nick, nada é gravado.
- **Dados:** um banco por nick, com as tabelas `sessoes`, `logs`, `meta`, `anunciosMercado` e `vendasMercado`, espelhando as stores do IndexedDB (`persistence/banco.ts`).
- **Configuração:**
  - a config global do painel (largura, visível, aba aberta) vai no `DeckConfig` existente;
  - as preferências por conta (automação, Mercado, painel) vão na tabela `meta` do banco da conta.
- **Logs:** o `Diag` atual grava em `deck.log` sem rotação. O painel usa um log próprio, com nível, timestamp, módulo e conta, e com rotação por tamanho, sem token de sessão nem cookies.
- **Coexistência com a extensão durante a migração:**
  - o hook do `painel.js` e o `capture.js` da extensão interceptam o mesmo WebSocket;
  - os dois precisam encadear, ou seja, embrulhar o construtor sem quebrar um ao outro;
  - isso é verificado na fase 1 com a extensão carregada.

## 8. Deixado para o construtor

- A forma exata de cada aba em WinForms (controles, owner-draw, DataGridView). A referência visual é a aba equivalente da extensão; não precisa ser pixel a pixel.
- A biblioteca de log com rotação (Serilog ou implementação simples), desde que a versão seja fixada.
- A ordem interna de porte dentro de cada fase.
- Como dividir o `DeckForm.cs` (5,4 mil linhas) ao mexer na barra. A barra lateral pode virar um controle próprio.

## 9. Riscos

- **Volume de porte:** cerca de 17,6 mil linhas. Mitigação: as fases são entregáveis, e os testes portados garantem a paridade.
- **O jogo mudar o protocolo no meio do porte:** a correção vai primeiro no C#. A extensão só é corrigida se a área ainda não tiver sido portada e o problema impedir o uso.
- **Dois hooks no mesmo WebSocket** durante a migração: verificar na fase 1.
- **Desempenho com 4 contas:** o processamento fica fora da thread de UI, e o painel redesenha só a conta visível.
