# Aba Lives: desenho

Situação: aprovado em 14/12/2026.

## Objetivo

Ver e controlar as lives de cada conta no painel da direita, sem passar pelo menu Lives e por três janelas. A aba
responde de relance: quanto falta de cada bônus, quais canais estão rendendo, quanto cada um tem e quais ocupam vaga
sem ajudar no PokeIdle.

Origem: comparação com o IdleCast 1.2.3, que tem um painel de lives com foto, espectadores, saldo e resgate.

## O que foi conferido em 14/12/2026

Consulta pública, sem login, aos canais configurados (14 da Twitch e 9 da Kick):

| Bônus | 1 h | 3 h | 5 h | 10 h |
|---|---|---|---|---|
| XP na Twitch | 300 | 900 | 1.500 | 3.000 |
| XP na Kick | 200 | 600 | 1.000 | 2.000 |
| Captura, nas duas | 500 | 1.500 | 2.500 | 5.000 |
| Shiny, nas duas | 1.000 | 3.000 | 5.000 | 10.000 |

- O preço por hora é igual em todos os pacotes: não há desconto.
- Nem todo canal oferece 1 h. Só 10 h: `tftoddy`, `guaxilol1`, `rodil` e `techzz`, na Twitch. A partir de 3 h:
  `dersin2k` e `denissnidertv`, na Twitch.
- Sem bônus do PokeIdle no momento: `luccatv` e `faasii` (Twitch) e `surskity` (Kick).
- Não lido: os pacotes de `biscoitao` na Kick. O primeiro é o de XP por 200.
- Foto e espectadores vêm na mesma consulta que já diz quem está no ar.
- O registro do dia mostra várias lives da Twitch "há 20 min sem os pontos de assistir", com até 10 abertas.

## Abordagens

1. **Aba no painel da direita (escolhida).** Uma conta por vez, como as outras abas; reaproveita o seletor, o tema e os
   testes de vista. Limite: 380 px de largura, então cada canal ocupa duas linhas.
2. Janela própria. Cabe mais, porém é mais uma janela para abrir e cobre o jogo.
3. Melhorar o menu Lives. É o mais barato, mas um menu fecha a cada clique e não mostra foto nem progresso.

## A aba

Chave `lives`, título "Lives", depois de "Mercado". Vale para a conta do seletor do painel.

1. **Lives nesta conta:** a mesma chave do menu Lives.
2. **Bônus no jogo:** para XP, Captura e Shiny, o tempo que falta somado por site, como o jogo informa. Vencendo em
   menos de 30 min aparece em amarelo. Site não vinculado no jogo aparece em vermelho.
3. **Resgate automático:** o bônus da Twitch e o da Kick (Nenhum, XP, Captura, Shiny), a guarda do bônus desta conta e
   o baú da Twitch. O baú vale para todas as contas, e o rótulo diz isso.
4. **Canais**, por site, com "2 de 10 vagas · 4 no ar". Cada linha tem:
   - foto (a inicial, se não houver) e nome;
   - espectadores, "offline" ou "fechada por você";
   - saldo, custo e pacote: `690 / 5.000 (10 h)`, com barra de progresso;
   - pontos na última hora;
   - etiqueta amarela "sem render há 20 min" ou "sem bônus do PokeIdle", cinza "pausado".
   Ordem: abertas, no ar sem vaga, offline. "Só no ar" esconde as offline.
5. **Menu da linha** (botão ⋯ e clique direito): Resgatar agora, Fechar ou Abrir nesta conta, Mostrar pontos e Abrir no
   navegador.
6. **Últimos resgates** da conta (5) e os botões Registro, Resgate em lote e Config, que abrem as janelas de hoje.

O menu Lives continua como está.

## Regras

- **Pacote:** continua o mais barato liberado. Escolher um pacote fixo só faria esperar mais pelo mesmo preço por hora.
  No lugar da escolha, a aba mostra qual pacote o canal oferece e quanto falta.
- **Canal sem bônus do PokeIdle:** a aba avisa, mas não tira o canal da vaga. Quem decide é o usuário.
- **Resgatar agora** gasta pontos e não volta: pede confirmação com conta, canal, bônus, horas, custo e saldo que sobra.
  O saldo é lido de novo antes; se o preço ou o pacote mudou, cancela e avisa. Nunca corre junto com o resgate
  automático, a guarda ou o lote no mesmo canal. Sem resposta, não repete e confere o saldo.
- Mudar um campo da aba grava na hora e só afeta a conta mostrada quando a confirmação ou o campo foi aberto nela. Trocar
  de conta com o menu ou a confirmação abertos cancela a ação.
- Mudar o bônus do resgate volta a resgatar numa conta que tinha parado, como salvar a Config faz hoje.
- **Consultas:** quem está no ar segue a cada 2 min. O saldo dos canais sem vaga e offline é lido só com a aba visível,
  no máximo a cada 30 min por canal, um de cada vez, com as leituras leves que a guarda já usa.
- **Fotos:** só por HTTPS, só dos hosts de imagem da Twitch e da Kick, até 256 KB, guardadas por 7 dias. Falha mostra a
  inicial e vai para o log. Nenhum dado da conta é enviado.
- Nome, título e descrição vindos dos sites são dados: cortados no tamanho e nunca interpretados.
- Login, token e nick não vão para o log.

## Arquitetura

- `PokeIdleDeck.Painel/Dominio/Lives.cs`: registros da foto do momento (conta, bônus, canais, resgates) e a leitura
  tolerante das respostas da Twitch e da Kick (no ar, espectadores, foto, pacotes).
- `PokeIdleDeck.Painel/Apresentacao/VistaLives.cs`: textos, ordem, etiquetas e tons. Sem WinForms.
- `PokeIdleMulti/Painel/AbaLives.cs`: desenho da lista e eventos.
- `PokeIdleMulti/DeckForm.Lives.cs`: monta a foto do momento com o que o Deck já tem e executa as ações.
- `PokeIdleMulti/FotosCanais.cs`: baixa e guarda as fotos.
- `PointsRedeemer`: passa a expor saldo, custo, horas, ganho por hora e pausa como dados, e não só como texto.

## Fora do escopo

Login com Google, atualização automática, instalador, grade de vídeos, sair só de um site, pacote fixo e intervalo geral
entre contas. Também não muda quantas lives abrem por conta.

## Critérios de aceite

- [ ] A aba mostra, por conta, os mesmos saldos e estados do menu Lives.
- [ ] Um canal só com pacote de 10 h mostra o custo e as horas certos.
- [ ] Canal sem bônus do PokeIdle e live sem render aparecem etiquetados.
- [ ] "Resgatar agora" confirma, resgata uma vez só e entra no registro; trocar de conta no meio cancela.
- [ ] Sem internet, sem login ou com resposta estranha, a aba diz o motivo e o Deck segue funcionando.
- [ ] Com a aba fechada, nenhuma leitura extra é feita.
- [ ] Testes da leitura, da vista e da proteção contra resgate duplo; verificações no autoteste; PNG revisado em
      380 px e em 125% de escala.
- [ ] README e CHANGELOG atualizados.

## Riscos

- As consultas usam chamadas internas dos sites, que podem mudar sem aviso; é o mesmo risco do resgate atual.
- A Kick responde um canal por vez e pode limitar; por isso as leituras extras são espaçadas.
- O resgate na conta real só pode ser confirmado gastando pontos, com autorização do usuário.
