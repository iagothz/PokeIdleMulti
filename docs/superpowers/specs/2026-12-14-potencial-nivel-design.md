# Potencial de nível no time por elementos: desenho

Aprovado em 14/12/2026.

## Objetivo

Mostrar em quem vale investir XP. Antes, um pokémon melhor e pouco treinado perdia a vaga para um mais fraco de nível alto
(caso real: Abomasnow nv 276 contra Sunflora nv 671).

Fora do escopo: simulação da hunt, XP/h, automações e a extensão pokeidle-helper.

## Abordagens

1. **Nível-alvo ajustável (escolhida).** Compara todos em um nível alcançável; o resultado é fácil de conferir.
2. Projetar sempre até treinador + 5: distorce o time, porque supõe dezenas de bilhões de XP em cada pokémon.
3. Descontar a força pelo XP que falta: exige um peso arbitrário.

## Regras

- Ligado de fábrica. Desligado, o cálculo é o do nível atual. A escolha não é salva ao fechar o Deck.
- Alvo vazio: segundo nível mais alto da equipe (o único, se houver um só). Limite: treinador + 5.
- Só quem está abaixo do alvo é projetado. Os stats do servidor escalam por `alvo / nível atual`; sem eles, valem as bases
  da espécie com IV, qualidade, potência e refino.
- O XP que falta é a curva do alvo menos o XP atual.
- "Só pokémon a partir do nv" filtra pelo nível atual.
