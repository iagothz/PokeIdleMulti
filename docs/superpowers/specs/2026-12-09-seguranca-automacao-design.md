# Segurança da automação e envio real — design

Data: 2026-12-09 · Projeto: PokeIdle Deck (`feature/deck-pessoal`)

## Intenção

A automação nativa do painel (fase 3b) decide tudo, mas só simula: o `PostadorSimulacao` deixa sair apenas os
comandos de leitura e marca o resto como "simulado". Este bloco libera o **envio real** ao jogo e, junto, os
mecanismos de segurança que tornam isso aceitável para quem deixa as contas rodando sozinhas: modos claros, uma
parada de emergência, cuidado com o HP e reconexão quando a conta cai. A ideia veio da comparação com o
pokeidle-deck do Xutezin (modos Manual/Recomendar/Automático, Esc, cura e "volta sozinho").

## Objetivos

1. **Modos por conta**: Manual, Recomendar e Automático, no topo da aba Automação.
2. **Envio real** no Automático, só das ações que o usuário marcou.
3. **Guardião central**: todo comando de escrita passa por uma única porta, que decide se ele sai, é simulado ou
   é segurado, e diz o motivo.
4. **Pausar tudo**: botão "⏸ Pausar tudo" na barra da esquerda e tecla **F8** (funciona com o foco dentro do jogo)
   pausam o envio de todas as contas por 30 min. O Esc continua sendo do jogo.
5. **Recuo sozinho**: 5 comandos recusados ou falhos seguidos numa conta → a conta volta para Recomendar e avisa.
6. **HP baixo pela automação do próprio jogo** (`auto.set`): poção automática com limiar, revive e voltar à hunt.
   Sem poção e com a compra falhando → pausa a automação da conta e avisa.
7. **Reconexão** (opção em Opções, ligada por padrão): conta que já tinha entrado e cuja conexão com o jogo caiu é
   recarregada, com espera crescente; "conta aberta em outro aparelho" retoma uma vez só, depois de 5 min.

## Fora do escopo (não-objetivos)

- Ir ao Centro Pokémon (não há comando no protocolo; o HP fica com o `auto.set`).
- Tecla de atalho global do Windows (o F8 só vale com o Deck em primeiro plano).
- Novas ações de automação (Passe de Batalha, Prey, Radar etc. são blocos seguintes).
- Mudar a lógica de decisão dos módulos atuais (Viagem, Captura, Auto Ball Dex, Reposição, Melhor ativo,
  Rotação, Farm, Top Catch).

## Anti-objetivos (o que seria fracasso mesmo funcionando)

- Um comando de escrita sair sem passar pelo guardião.
- Sair comando real da automação com a conta em Manual ou Recomendar, durante a pausa, sem conexão, na Torre
  Eterna (salvo os caídos, que já rodam lá hoje) ou de uma ação desmarcada.
- Reconexão brigando com o usuário (derrubar a sessão dele no celular a cada minuto).
- Gastar Coins ou Gemas: nada neste bloco pode comprar com moeda paga.
- Perder o nick nos logs (regra existente: nada sensível no log).

## Restrições

- .NET 8, WinForms + WebView2; biblioteca `PokeIdleDeck.Painel` testável sem UI (xUnit, `FakeTimeProvider`).
- Compatibilidade com as preferências importadas da extensão (`preferenciasAutomacao` no meta da conta): o campo
  novo de modo é opcional; ausente, deriva de `ligada` (`ligada: true` → Recomendar, nunca Automático, para que
  nenhuma conta passe a enviar sem o usuário escolher).
- Limites de envio já existentes continuam (no máximo um por segundo de cada tipo no `Emissor`; limite por minuto
  no `LimitadorComandos`, chamado por `ServicoConta.EnviarAsync`).
- TDD; logs estruturados sem dados sensíveis; textos em pt-BR.

## Abordagens consideradas

1. **Guardião central (escolhida).** Uma porta única por onde todo comando de escrita passa e que confere modo,
   pausa, conexão, Torre, falhas seguidas e ação marcada; os módulos não mudam. *Prós:* um ponto para
   testar e auditar; nenhum módulo esquecido envia sem proteção. *Contras:* o motivo do bloqueio precisa voltar à
   aba, porque o módulo não sabe por que foi segurado.
2. **Checagem em cada módulo.** Cada um explica o próprio motivo, mas a regra se repete em 8 lugares e um
   esquecido envia sem proteção.
3. **Só trocar o postador.** Menor mudança, mas a pausa e o recuo por erros ficam espalhados entre aplicação e UI.

Escolhida a 1 pelo usuário: o maior risco do bloco é comando real escapar, e um ponto único fecha isso.

## Decisões do usuário

- Envio real já neste bloco, só das ações marcadas.
- HP pela automação do jogo (`auto.set`), não pelo Centro.
- Guardião central.
- Regras aprovadas: modos por conta; confirmação na primeira vez em Automático; pausa de todas por 30 min com
  contagem e "Retomar"; 5 falhas seguidas → Recomendar + aviso; reconexão com espera 1, 2, 5 e 10 min.
- Pausa por botão "⏸ Pausar tudo" + F8, não por Esc (o Esc fecha janelas do jogo e pausaria tudo sem querer).
- "Aberta em outro aparelho": espera 5 min e retoma **uma vez**; se for tomada de novo, para e só avisa até o
  usuário clicar em "Retomar sessão".

## Decisões do agente (revisáveis)

- **Cliques do usuário** (Viajar em Hunts, Farmar em Drops, Cancelar viagem) passam pelo guardião só pelas
  checagens de conexão e Torre: ignoram modo e pausa, porque o pedido é do próprio usuário.
- **Interruptor por quem decidiu**, não pelo comando: um `hunt.select` pedido pela Rotação, pelo Farm ou pelo
  Top Catch vale pelo interruptor deles (o comando carrega a ação de origem além do rótulo "viagem").
- **Torre:** o `ball.throw` dos caídos continua liberado na Torre, como hoje.
- **Poções e revives:** pela categoria do item (`heal`, `revive`, como em `ItensCompraveis`), ordenados pelo
  preço do NPC.
- **Recuo:** o painel.js responde "enviado" assim que o socket envia; o jogo não devolve recusa. O recuo conta
  `Invalido`, `Erro` e `Timeout` (falhas de transporte/esquema), não `Limite` nem `SemConexao`. "Compra de poção
  falhou" = o estoque não subiu em 60 s depois do `shop.buy` da Reposição.
- **Sinal de queda:** o estado do socket do jogo (o painel.js passa a informá-lo no diagnóstico) e o estado que o
  `AccountPane` já lê, não silêncio de mensagens (conta parada na cidade fica calada sem estar caída).
- **Avisos da conta** (limite de contas no mesmo IP, sessão inválida, banimento): nunca recarregam, como hoje.
- **Um vigia só:** a reconexão estende o vigia de recarga que já existe no `AccountPane` (`StuckReloads`).
- `ServicoConta.EnviarAsync` deixa de ser público para escrita: toda escrita passa pelo guardião.

## Design

### Modos

`ModoAutomacao { Manual, Recomendar, Automatico }`, guardado em `PreferenciasAutomacao` (campo `modo`).
`Ligada` passa a ser derivado (`Modo != Manual`) para os módulos continuarem iguais.

- **Manual:** os módulos não decidem (como `Ligada = false` hoje).
- **Recomendar:** decidem e registram; o guardião devolve "simulado" para toda escrita (o modo simulação atual).
- **Automático:** o guardião deixa sair as escritas das ações marcadas, se nada mais as segurar.

A primeira vez que uma conta vai para Automático, a UI mostra uma confirmação (o que passa a ser enviado, como
parar com F8 ou "Pausar tudo"). A confirmação fica registrada no meta da conta e não aparece de novo.

### Guardião

Fica entre o `Emissor` e o postador (o `Emissor` já é por onde todo comando dos módulos passa). Para cada comando:

- leitura (`Comandos.DeLeitura`) → sai sempre, como hoje;
- escrita → avalia, nesta ordem, e devolve a primeira razão para segurar:
  1. modo Manual ou Recomendar → **simulado**;
  2. pausa ativa → **segurado: pausado** (com o fim da pausa);
  3. conta sem conexão ou página recarregando → **segurado: sem conexão**;
  4. Torre Eterna (exceto origem "caidos") → **segurado: na Torre**;
  5. ação de origem desmarcada (interruptor de quem decidiu) → **segurado: ação desligada**;
  6. senão → **enviado** (postador real).

Comandos pedidos por clique do usuário pulam as razões 1, 2 e 5.

O resultado aparece no histórico de comandos da aba (situação nova `Segurado` com o motivo) e no log, em Info.
O guardião é um objeto da biblioteca, sem UI, com relógio injetado.

### Recuo por falhas

O guardião conta resultados de escrita reais: recusado (resposta do painel.js) ou falha de envio. Ao chegar a 5
seguidos (sucesso zera), a conta muda para Recomendar, grava o modo e mostra um aviso na aba ("Voltei para
Recomendar depois de 5 comandos recusados seguidos; o último motivo foi …"). Contam `Invalido`, `Erro` e `Timeout`;
`Limite` e `SemConexao` não contam. O jogo não devolve recusa própria, então o recuo protege contra falha de
transporte e de esquema, não contra uma decisão ruim aceita pelo jogo.

### Pausar tudo (botão e F8)

Botão "⏸ Pausar tudo" na barra da esquerda e tecla F8: no `DeckForm` (com a janela em foco) e em cada WebView2
(`AcceleratorKeyPressed`, marcando a tecla como tratada para o jogo não recebê-la). Chama a pausa em todos os
`ServicoConta`. Pausa = instante de fim (agora + 30 min), na memória (fechar o Deck encerra a pausa: ao reabrir,
cada conta volta no modo gravado). O botão vira "▶ Retomar · 29 min"; a aba Automação mostra "Pausado · volta em
29 min" e "Retomar". F8 durante a pausa reinicia os 30 min.

### HP pela automação do jogo

Novo bloco nas preferências: `Cura { Ligada, HpLimiarPct (padrão 50), Revive (padrão sim) }`, com controles na
aba Automação. Com a conta em Automático e a cura ligada, a automação compara o `auto` atual do jogo (já lido no
estado: `AutoPotion`, `PotionIds`, `HpLimiar`, `AutoVoltarHunt`, revive) com o desejado e, se diferente, envia
um `auto.set` (origem "cura") com:

- `autoPotion: true`, `potionIds` = poções no estoque ordenadas pela mais barata que cura (preço do catálogo),
  `hpLimiar` = o limiar escolhido;
- `autoRevive` / `reviveIds` conforme a opção;
- `autoVoltarHunt: true`.

Só reenviado quando o estado do jogo diverge do desejado (no máximo um a cada 60 s). A Reposição continua sendo
quem compra poção (com a reserva de ouro dela). Se o estoque de poções da lista chegar a zero e a última compra
de poção da Reposição tiver falhado (ou a Reposição estiver desligada), a conta pausa (mesmo efeito do recuo:
volta para Recomendar) com o aviso "Sem poção e sem conseguir comprar".

### Reconexão

Opção `ReconectarSozinho` (padrão ligada) nas Opções do Deck (`deck.json`, não por conta), implementada
estendendo o vigia de recarga do `AccountPane`. Queda = a conta já tinha conectado nesta página e o socket do jogo
fechou e não voltou em 90 s (painel.js informa o estado do socket no diagnóstico; o `AccountPane` já distingue
"jogo", "aberta em outro lugar" e "aviso do jogo"). Então recarrega; se não reconectar, tenta de novo com espera
de 1, 2, 5 e 10 min (fica em 10). Conectou → zera.

"Aberta em outro lugar" (`#sessao-tomada`): espera 5 min e recarrega **uma vez**. Se a sessão for tomada de novo
depois disso, para, mostra "aberta em outro aparelho" e um botão "Retomar sessão" no status da conta; o clique
recarrega e zera a contagem. "Aviso do jogo" (IP, sessão inválida, banimento): nunca recarrega.
O status da conta mostra "reconectando em 2 min" ou "aberta em outro aparelho · retomo em 5 min".

Recarga não muda o modo; enquanto a conta não falar, o guardião segura por "sem conexão".

### UI

- Aba Automação: seletor de três posições (`UiSegment`) no lugar do interruptor "Ligar automações"; abaixo, a
  linha de estado (modo, pausa com "Retomar", recuo com o motivo); o aviso de simulação some e vira o texto
  do modo Recomendar; seção "Cura" com o limiar e o revive; histórico de comandos mostra "segurado: …".
- Opções: interruptor "Reconectar sozinho".
- Faixa de status do painel: mostra "Automático", "Recomendar" ou "Pausado" ao lado da conta.
- Barra da esquerda: botão "⏸ Pausar tudo" / "▶ Retomar · N min".

## O que fica para o construtor

- Nomes de tipos e arquivos, desde que o guardião seja a única porta para escritas.
- Como o painel.js informa "falha de envio" versus "recusado" (já existe o resultado do comando).
- Texto exato da confirmação e dos avisos, seguindo o tom das abas atuais.

## Critérios de aceite

1. Nenhuma escrita da automação sai em Manual/Recomendar, na pausa, sem conexão, na Torre (salvo caídos) ou com a
   ação desmarcada; cliques do usuário só param por conexão e Torre (testes do guardião para cada razão).
2. Em Automático, as escritas das ações marcadas saem pelo postador real e aparecem como enviadas/confirmadas.
3. Preferências da extensão sem `modo` abrem em Recomendar (ou Manual, se `ligada: false`).
4. 5 falhas seguidas (inválido/erro/tempo) → Recomendar + aviso; limite/sem conexão não contam; sucesso zera.
5. Botão e F8 (também com foco no jogo) pausam todas as contas por 30 min; "Retomar" encerra; reabrir o Deck não
   mantém a pausa; o Esc continua chegando ao jogo.
6. `auto.set` de cura só é enviado quando o estado do jogo diverge, no máximo a cada 60 s; sem poção e sem compra
   → Recomendar + aviso.
7. Reconexão: socket caído por 90 s → recarrega; esperas 1/2/5/10 min; conectar zera; "outro aparelho" retoma
   uma vez após 5 min e depois só com o clique; aviso do jogo nunca recarrega.
8. Self-test cobre: modo Automático envia um comando real a uma página de teste; a pausa segura; reconexão recarrega.
