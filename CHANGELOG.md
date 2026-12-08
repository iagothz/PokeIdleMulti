# Changelog

Todas as mudanças relevantes deste projeto ficam registradas aqui.

O formato segue o [Keep a Changelog](https://keepachangelog.com/pt-BR/1.1.0/). As versões publicadas usam as tags
de data do repositório (`vAAAA.MM.DD`).

## [Não lançado]

### Adicionado

- Barra lateral: os botões do deck saem de cima e ficam numa barra à esquerda, com o botão novo **▤ Painel**.
- Painel da direita: uma conta por vez, com seletor no topo, linha de status (conectado, nick, hunt e nível) e as
  abas do painel nativo, ainda vazias. A largura, a conta e a aba ficam salvas no `deck.json`.
- Base do painel nativo, que vai substituir a extensão pokeidle-helper:
  - biblioteca `PokeIdleDeck.Painel`, com o protocolo de mensagens e comandos, o estado do jogo, os catálogos,
    o banco SQLite por conta e o log em JSON com rotação;
  - `painel.js`, que lê as mensagens do jogo sem atrapalhar o jogo nem as extensões e remove os dados sensíveis
    antes de mandar ao deck;
  - envio de comandos ao jogo com limite por tipo e por minuto, e resposta de enviado, recusado ou sem conexão;
  - `painel.example.json`, com as opções do painel;
  - testes xUnit da biblioteca e 7 verificações novas no autoteste.
- Lives do jogo: a lista de streamers oficiais vem do próprio jogo.

### Alterado

- Na barra, "💰 Pontos da Kick" e "💰 Pontos da Twitch" viraram "💰 Kick" e "💰 Twitch" (a dica continua completa).
