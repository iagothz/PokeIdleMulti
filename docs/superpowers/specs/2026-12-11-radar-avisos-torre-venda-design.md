# Radar com compra, avisos do Windows, Torre e Auto Venda: desenho

Situação: aprovado em 11/12/2026. Regras conferidas no cliente público do jogo, versão 1.540.10.

## Regras do jogo que definem o desenho

- **Mercado:** `market.comprar` leva `id`, `qtd`, `preco`, `moeda` e `sorteioUi`. Anúncio disputado vai a sorteio;
  quem não leva não paga. `orb` (Gemas, RMT) envolve dinheiro real e pode pedir 2FA.
- **Torre:** uma entrada por dia, que vira às 18:00 de Brasília. Custa Boss Tokens: 1 a 6 até o andar 10 a 60, e 10
  até o 100. Só entra do Centro Pokémon, sem cura, com a equipe travada. Cada andar pede uma escolha.
- **Auto Venda** (`shop.autoVendaDepot`): vende ao NPC, na captura, o que iria para o Depot. O jogo nunca vende shiny,
  lendário, mítico, mega, nível acima de 100, P5, Z-Move, TM AoE, refinado, nem a equipe.

## Abordagens

1. **Usar os comandos e as proteções do jogo, com limites do Deck (escolhida).** Menos regra nossa e menos risco.
2. Regra própria de venda por nota e preço, com `shop.sellPokemon`: mais controle, mas um erro vende sem volta.
3. Só avisar e deixar toda ação com o jogador: sem risco, mas não automatiza.

## Entrega 1: bandeja e avisos do Windows

- Opções "Minimizar para a bandeja" e "Avisos do Windows", desligadas de fábrica. O X continua fechando o Deck.
- Avisa: conta caída que não voltou, automação que recuou para Recomendar, oportunidade nova no Radar, compra feita,
  fim da Torre e Prey sem opção. No máximo um aviso do mesmo tipo por conta a cada 10 min.

## Entrega 2: Radar com compra

- **Botão Comprar** em cada oportunidade, com confirmação do nome, preço e margem.
- **Compra automática**, chave desligada de fábrica, só no Automático. Compra apenas o que passa em todos os limites:
  margem mínima de 30%, preço máximo por compra, gasto máximo por dia e reserva de gold. Os três valores em gold
  começam vazios, e vazio impede a compra.
- Só Coins. O validador de comandos recusa `orb` e diamantes.
- Uma compra por vez: confere o anúncio de novo antes, espera o resultado do sorteio e nunca repete o mesmo anúncio. Sem
  resposta, conta o valor como gasto e para até a conferência do histórico.

## Entrega 3: Torre

- Chave "Subir a Torre uma vez por dia", desligada de fábrica, com o andar alvo (padrão 10) e o mínimo de Boss Tokens a
  guardar.
- Vai ao Centro, entra, responde às escolhas e volta à hunt anterior. Escolha padrão: reviver se houver caído, senão
  cura; nos andares comuns, dano.
- Não entra a menos de 60 min da virada, com viagem, caça do Top Catch ou Farm em andamento, nem se a entrada já foi usada.

## Entrega 4: Auto Venda

- Chave que liga ou desliga a Auto Venda do próprio jogo. Ligar pede confirmação com as regras acima.
- O Deck nunca usa `shop.sellPokemon` nem `shop.sellAllPokemons`; os dois ficam fora do validador.

## Critérios de aceite

- Nenhum comando com Gemas ou diamantes passa no validador.
- Em Manual e Recomendar, nada é comprado, vendido nem gasto pela automação.
- O gasto diário resiste a reinício do Deck e a resposta perdida.
- A Torre gasta tokens no máximo uma vez por dia, mesmo com reconexão no meio.
- Pausa (F8) e falta de conexão seguram tudo.

## A confirmar na implementação

- Formato das respostas `market`, `mktSorteio` e `torre`, com mensagens reais, antes de ligar qualquer envio.

## Reversão

Cada função tem sua chave; desligar interrompe na hora. Compras e tokens gastos não voltam.
