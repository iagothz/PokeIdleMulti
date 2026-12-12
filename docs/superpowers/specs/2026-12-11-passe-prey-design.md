# Passe de Batalha e Prey automáticos: desenho

Aprovado em 11/12/2026. Regras conferidas nos módulos públicos do jogo, versão 1.540.10
(`shared/passe-batalha.mjs`, `shared/prey.mjs`, `shared/dia-sazonal.mjs`).

## Objetivo

Não perder os ganhos diários grátis: a sequência do Passe (um dia perdido volta a trilha ao dia 1) e a cartela
grátis do Prey.

Fora do escopo: comprar o Passe VIP, roletar de novo (Coins), desbloquear a cartela 2 (diamantes) e escolher regiões.

## Regras do jogo

| | Passe | Prey |
| --- | --- | --- |
| Virada | 00:00 de Brasília | 18:00 de Brasília |
| Requisito | nível 10 | cartela liberada (a 2ª custa diamantes) |
| Comando | `passe.resgatar` | `prey.roletar` com `categoria: "tudo"` (grátis) e `prey.escolher` |
| Estado | `estado.passe` | `estado.automation.prey` e `preyCartela2` |

Os dias usam o relógio do jogo: `agora - (recebidoEm - servidorAgora)`.

## Abordagens

1. **Regras em C# no domínio, módulos na automação (escolhida).** Mesma estrutura da Cura e da Rotação, testável sem
   navegador.
2. Executar os `.mjs` do jogo na página: acompanha mudanças de regra, mas depende da página e fica fora dos testes.
3. Clicar nos botões do jogo: quebra quando a tela muda e não funciona no modo economia.

## Comportamento

- Chaves "Coletar o Passe todo dia" e "Prey do dia", desligadas de fábrica. Envio só no Automático; em Recomendar,
  simulado. Pausa e conexão ficam com o Guardião. Na Torre, o Prey espera; o Passe é coletado
  (o botão do jogo só confere o nível; falta confirmar no servidor).
- **Passe:** resgata quando o dia está pendente ou quando há prêmio VIP pendente. Repete em 10 min sem confirmação.
- **Prey, por cartela liberada:** sem lista, faz a roleta grátis; com lista grátis e sem escolha, escolhe um pokémon
  da hunt atual (o de mais pontos); sem nenhum, da melhor das 10 primeiras hunts do ranking que tenha algum deles.
  Sem nenhum nelas, não escolhe e mostra o motivo.
- Lista roletada pelo jogador (contador de pokémon maior que zero): não escolhe.
- A escolha roda depois de Top Catch, Farm e Rotação; hunt temporária do Top Catch não conta como hunt atual.
- Sem o catálogo de espécies, o ranking não é usado. Pedido recusado é repetido em 1 min.
- Durante uma viagem, a escolha espera chegar. Com o ranking ainda vazio, espera o cálculo.
- O validador de comandos só aceita `categoria: "tudo"` com `n: 0`; roleta paga, `prey.desbloquear` e
  `passe.comprarVip` não passam.
- Seguros contra repetição: 15 s entre envios do Prey; 10 min para repetir o mesmo pedido; 1 min depois de um pedido
  segurado.

## Etapas

1. Domínio: `PasseBatalha`, `PreyDoDia`, leitura no `EstadoJogo` e relógio do jogo em `AplicacaoConta`.
2. Protocolo: três comandos no validador, no `Comando` e no `painel.js`.
3. Automação: origens, preferências, `ColetaPasse`, `PreyAutomatico` e integração no `ServicoAutomacao`.
4. Aba Automação: chaves, estado do Passe e das cartelas; autoteste e captura de tela.
5. README, CHANGELOG, suíte, formatação, build, autoteste e revisão independente.

## Critérios de aceite

- Nenhum caminho envia comando que gaste Coins ou diamantes.
- Chave desligada ou modo Manual/Recomendar: nenhum envio.
- Viradas às 00:00 e às 18:00 de Brasília, mesmo com o relógio do computador errado.
- Cartela já escolhida ou lista roletada pelo jogador não é alterada.

## Reversão

Desligar as duas chaves. As preferências novas são opcionais no JSON: versões anteriores as ignoram.
