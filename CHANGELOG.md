# Changelog

Todas as mudanças relevantes deste projeto ficam registradas aqui.

O formato segue o [Keep a Changelog](https://keepachangelog.com/pt-BR/1.1.0/). As versões publicadas usam as tags
de data do repositório (`vAAAA.MM.DD`).

## [Não lançado]

### Adicionado

- Automação com envio real e segurança:
  - modos **Manual**, **Recomendar** e **Automático** na aba Automação. Só o Automático envia ao jogo, e só as
    ações marcadas; a primeira vez pede confirmação. O seu clique em Viajar vale em qualquer modo;
  - **guardião** central: segura a ação sem conexão com o jogo, na Torre (só o Passe segue), com a ação desmarcada ou durante a pausa, e mostra "segurado: motivo" em Últimas ações;
  - **⏸ Pausar tudo** e **F8** param todas as contas por 30 min; "Retomar" na aba volta antes;
  - depois de uma reconexão, a automação só volta com o login novo do jogo, para nunca agir com os dados da
    conta anterior;
  - depois de 5 recusas seguidas (comando inválido, sem resposta ou erro), a conta volta para Recomendar e avisa;
  - a faixa de resumo mostra "Automação: Ligada / Sugere / Pausada".
- **Passe e Prey automáticos** (aba Automação, desligados de fábrica, só enviam no Automático):
  - coleta o prêmio do dia do Passe, e o VIP se a conta tiver, para a sequência não zerar;
  - faz a roleta grátis de cada cartela liberada do Prey e escolhe um pokémon da hunt atual ou, se não houver, de
    uma das 10 melhores do ranking; lista roletada pelo jogador fica como está;
  - nunca gasta Coins nem diamantes: o validador só aceita a roleta grátis, e os dias seguem o relógio do jogo;
  - a aba mostra o dia da trilha e, por cartela, o pokémon, o bônus e as estrelas.
- **Compra no Mercado** (aba Mercado):
  - botão **Comprar** em cada oportunidade, com confirmação de nome, preço e margem;
  - **compra automática**, desligada de fábrica e só no Automático: margem mínima (30%), preço máximo por compra,
    gasto máximo por dia e reserva de Coins; limite vazio impede a compra;
  - só pokémon por Coins, um de cada vez: confere o anúncio antes, espera o sorteio e nunca repete sozinho o mesmo
    anúncio. Sem resposta do jogo, o valor conta como gasto até a conferência do histórico de compras;
  - o registro fica no banco da conta e resiste a fechar o Deck; se não puder ser lido ou gravado, nada é comprado.
- **Aba Lives** no painel, para a conta selecionada (o menu Lives continua igual):
  - tempo de cada bônus no jogo e vínculo por site; canais com foto, espectadores, saldo, preço do pacote, pontos na
    última hora e avisos de live sem render, canal sem bônus do PokeIdle e bônus pausado;
  - bônus da Twitch e da Kick, guarda e vagas mudam na hora, só na conta mostrada;
  - **Resgatar agora** em cada canal, com confirmação de custo e saldo que sobra. Relê o saldo antes, cancela se o
    preço ou a conta mudar e nunca repete um resgate sem resposta;
  - fotos só dos servidores de imagem da Twitch e da Kick, até 256 KB, guardadas por 7 dias.
- **Potencial de nível** no "Time por elementos" (aba Time, ligado de fábrica): compara os pokémon pela força que terão
  no nível-alvo, e não só pela de hoje. O alvo vazio usa o segundo nível mais alto da equipe, até treinador + 5. O time
  sugerido mostra nível e força de antes e depois em colunas próprias e o XP que falta para cada um.
- **Auto Venda do jogo** (aba Automação): liga e desliga a chave do próprio jogo, com confirmação das regras ao ligar.
- **Limite de pokémon** (v1.563.6 do jogo): o painel avisa em qualquer aba quando o Depot ou a Coleção passa de 95% e
  quando enche, contando anunciados e lances; a aba Automação mostra as duas contagens. Com a Coleção cheia, a compra
  do Mercado (automática e pelo botão) espera abrir vaga. Também vira aviso do Windows, se eles estiverem ligados.
- **Bandeja e avisos do Windows** (aba Opções, desligados de fábrica): minimizar para o ícone ao lado do relógio e
  avisos de conta caída, automação que recuou, oportunidade nova, compra feita e Prey sem opção.
- **Reconectar sozinho** (aba Opções, ligado por padrão): se o jogo cair, recarrega a conta após 90 s e tenta de
  novo em 1, 2, 5 e 10 min. Aberta em outro aparelho, retoma uma vez depois de 5 min; na segunda vez espera o
  botão "Retomar sessão" no cabeçalho. Aviso do jogo e tela de login não recarregam.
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
- Painel nativo, fase 2 (sessão de caça):
  - aba **Sessão**, com o placar (Lucro/h, XP/h, Autonomia e Meta do treinador editável), os alertas de tipo e
    de dano, o dia sazonal, a bike e o XP Share, e os detalhes (métricas, tempo, próximo nível, consumíveis,
    autonomia e drops);
  - **faixa de resumo** no topo do painel, com "medindo…" antes de 2 min ativos;
  - as sessões vão para o banco da conta no formato da extensão, com checkpoint a cada 30 s e gravação ao trocar
    de hunt, de conta ou ao fechar o deck;
  - porte das análises da extensão (taxas, autonomia, metas, progressão, multiplicadores, tipos e dano), com os
    testes dela e conferência contra a própria extensão;
  - 4 verificações novas no autoteste.
- Painel nativo, fase 3a (hunts):
  - aba **Hunts**, com o ranking por XP/h ou Lucro/h, o card de recomendação, "só as liberadas" e o bloco
    Avançado (base do ranking e bônus de agora); os filtros ficam no `deck.json`;
  - porte do simulador de combate, da calibração pelo ritmo real, da projeção do histórico, do ranking e da
    recomendação da extensão, com conferência contra a própria extensão;
  - na Sessão: "Melhor hunt" como 5º item da faixa, notas comparadas com as outras hunts, dica do pokémon do tipo
    do dia, sugestão de pokémon pela simulação e meta do treinador pelo ritmo simulado antes de 5 min;
  - aviso quando o dia sazonal muda, com "Entendi" gravado no banco da conta;
  - log "Resumo da sessão" ao fechar cada sessão, como na extensão;
  - 3 verificações novas no autoteste.
- Painel nativo, fase 3b (Top Catch e automação, em modo simulação):
  - aba **Top Catch**, com o placar da semana, o próximo marco e o prêmio, a posição no ranking, a caça de
    espécies novas, "onde pegar" e os shinies vistos e nunca capturados;
  - aba **Automação**, com viagem, troca do ativo, rotação de hunts, tier da Outland e as últimas ações;
  - motor de automação completo, portado da extensão com os testes dela: viagem, melhor ativo, rotação, farm de item e caça do Top Catch, com preferências por nick no
    banco da conta;
  - **modo simulação**: as ações são decididas e registradas como "simulado", mas nada é enviado ao jogo; só os
    pedidos de leitura (Top Catch e ranking) vão de verdade;
  - aba Hunts: "Ir agora" e duplo clique viajam pela automação; a margem de empate e o critério da faixa vêm das
    preferências da rotação; "caçando X" na faixa durante a caça do Top Catch;
  - 3 verificações novas no autoteste.
- Painel nativo, fase 4a (abas de análise):
  - aba **Progresso**, com as metas do treinador e do ativo, a curva de nível, o XP Share, os pokémons travados e
    o custo do refino;
  - aba **Time**, com o time na hunt atual, a simulação de outras hunts por pokémon e o time por elementos com
    nível mínimo;
  - aba **Economia**, com o veredito do autocatch, a chance real de captura calibrada pelas suas sessões, a
    captura por espécie e bola, o shiny, as pedras por hora e o fragmento de ovo shiny;
  - aba **Drops**, com o mapa por item e por hunt e "Farmar este item" pela automação;
  - aba **Bestiário**, com os degraus por espécie e elemento e o ritmo das suas sessões;
  - aba **Histórico**, com as sessões em páginas de 50, filtro por hunt, resumo, projeção de hoje e os detalhes
    da sessão;
  - as análises pesadas rodam no laço da própria conta e só para a aba visível;
  - 6 verificações novas no autoteste.
- Painel nativo, fase 4b (Mercado):
  - aba **Mercado**, com Varrer/Parar, o progresso da varredura, as preferências (margem mínima, dias de anúncio,
    faixa de preço, amostras, dias de vendas e páginas), as oportunidades por preço justo e os anúncios sumidos;
  - porte da leitura do Mercado, do preço justo, das oportunidades, da varredura e do serviço da extensão, com
    os testes dela;
  - anúncios e vendas gravados no banco da conta no formato do IndexedDB da extensão, e as preferências na
    tabela `meta`;
  - a varredura só manda pedidos de leitura (`market.listar` e `market.historicoGlobal`), liberados também no
    modo simulação, e pausa na Torre ou com o jogo sem responder;
  - 1 verificação nova no autoteste.
- Painel nativo, fase 5 (fechamento):
  - aba **Opções**:
    - backup automático ligável;
    - "Fazer backup", "Importar…" (mescla sem duplicar) e "Abrir pasta";
    - estado da importação da extensão, com "Importar de novo";
    - "Limpar histórico" com confirmação;
    - diagnóstico (versão, login, catálogo, sessões, banco) e "Abrir pasta de logs";
  - backup por conta gravado direto em `Downloads\pokeidle-helper\<conta>\pokeidle-helper-backup.json`, no formato da
    extensão: a cada 5 min com sessão aberta e ao fechar cada sessão;
  - importação, uma vez por conta, do IndexedDB da extensão PokeIdle Helper:
    - entram as sessões, os logs, o `meta` e o Mercado;
    - o que já é nativo não é sobrescrito;
    - a conta só é marcada quando toda chave lida está no banco e o total de cada loja (menos os logs) foi lido;
    - sessões da extensão sobrepostas a uma sessão do Deck na mesma hunt são ignoradas, para não contar em dobro;
    - só a página do jogo pode dizer que a extensão não tinha dados; qualquer outra resposta tenta de novo depois;
    - erro do banco durante a importação vira mensagem na aba, sem travar em "Importando…";
  - depois de importar, a extensão PokeIdle Helper é desligada naquela conta; ela pode ser religada em Extensões;
  - 2 verificações novas no autoteste.

### Removido

- Tudo o que a janela Automações do jogo passou a fazer (v1.588.9, que proíbe automação de fora para isso):
  - reposição de itens, a da aba Automação e a recompra do cabeçalho;
  - cura e revive, arremesso de bolas, captura da pokédex e o "lançar sem parar" do Top Catch;
  - subida da Torre Eterna, fila de PvP e o botão do Rotom Sniper.
- Os comandos dessas ações saíram do validador e da ponte com a página: configuração antiga não liga nada de volta.
  Troca de hunt, Passe, Prey, Pokémon ativo, Mercado em Coins e resgates das lives continuam.

### Alterado

- Economia: o limite diário de drops do servidor (v1.588.9 do jogo) aparece com o que já caiu, o que acabou e a hora de
  zerar, lido da Wiki do jogo. O tempo até o próximo ovo shiny passa a contar só a parte do dia em que o fragmento cai.
- Drops: o "Por hora" de fragmentos e Boss Token também conta o limite diário. Por item, uma nota diz quanto já caiu no
  servidor e quando zera; por hunt, o que acabou aparece em amarelo, com "acabou por hoje".
- Rodapé e diagnóstico: o responsável por esta versão é iagothz; o .zip sai como `PokeIdleDeck-iagothz-diagnostico-….zip`.
- Mercado: o valor justo passa a ter como teto o anúncio comparável mais barato em ouro (mesma espécie, faixa de nível, nota até 1 ponto e refino), porque ninguém paga mais caro com uma cópia parecida à venda; a Fonte mostra "menor anúncio" quando isso acontece. O padrão de amostras mínimas sobe de 3 para 5.
- Mercado: as colunas Justo e Fonte aparecem na tabela de oportunidades quando o painel tem largura para elas; no painel estreito continuam no tooltip da linha.
- Painel: o reinício da página não se perde mais com a fila de mensagens cheia, e as mensagens da página antiga
  que ainda estavam na fila são descartadas.
- Painel: as tabelas só reatribuem largura e colunas quando elas mudam, o que tira a cintilação ao atualizar.
- Painel, revisão visual:
  - cabeçalhos das tabelas e menus de escolha escuros em todas as abas;
  - botões e caixas desligados com texto legível;
  - Drops com o tier numa linha própria, Economia sem colunas cortadas e Mercado com títulos de seção;
  - Time não diz mais "cobre todos os 0 elementos" sem time sugerido.
- Logs do painel não registram mais o nome do arquivo do banco nem caminhos com o nick.
- Na barra, "💰 Pontos da Kick" e "💰 Pontos da Twitch" viraram "💰 Kick" e "💰 Twitch" (a dica continua completa).

### Corrigido

- Drops: as espécies mostram só as pedras de evolução dos tipos delas, o único loot que o jogo solta hoje. Os itens do
  catálogo antigo (Seed, Rubber Ball e outros) saíram da lista e do "Farmar este item".
- Economia e Drops: as pedras contam o bônus de loot ativo (loja, guild e evento), e a tela mostra de quanto ele é.
- Economia: as pedras por hora usam as evoluções ramificadas e entre gerações e a tabela de Hoenn do próprio jogo, baixadas
  junto com o catálogo. Corrige a chance de 164 espécies, entre elas Rotom (0,2%), as cinco formas dele e os dois
  Darmanitan Zen (0,35%). O nível máximo de captura de 53 espécies, usado na chance estimada por bola, também muda.
- Automação: abrindo o Deck em Foco, a conta que ainda não tinha aparecido na tela recusava todos os comandos
  ("A conta não está pronta") e voltava sozinha para Recomendar.
- Prey: o bônus de captura mostrado na aba Automação segue a v1.571.7 do jogo, com 3% por estrela (até +15%).
- Resgate dos pontos das lives: um resgate sem resposta, do automático, da guarda ou do lote, segura o canal por 2 min
  para não gastar duas vezes; trocar o bônus ou desligar a guarda no meio interrompe os resgates seguintes; e o
  resgate em lote não roda mais junto com outro no mesmo canal.
- O registro dos resgates não grava mais a resposta inteira do site (com os ids da conta) quando a guarda falha.

- Automação no modo simulação: a viagem tenta uma vez e encerra como "simulada", e a caça do
  Top Catch não repete a mesma decisão simulada a cada tique.
- Automação: preferências com chave repetida valem pela última, os ids de comando continuam crescendo depois de
  reiniciar a automação, e a confirmação de um comando aparece na aba sem esperar o próximo tique.
- Painel mais leve: Top Catch, Shinies, itens compráveis, curva da hunt e anúncios ativos do Mercado não são mais
  recalculados quando nada mudou.
- Abas com consulta ao banco mostram "Carregando…" e, se a consulta falhar, um aviso, em vez de parecerem vazias.
- Time: sem dados mostra o mesmo texto da extensão, o título traz a hunt e o nível, e a força relativa e o nível
  mínimo arredondam como a extensão.
- Sessão: a meta aceita só inteiro de 1 a 1.000.000, os bônus ativos usam um único relógio e o teto inválido
  aparece como "—".
- Drops: multiplicadores com até 3 casas e as linhas do Outland recolhidas num grupo que abre com um clique.
- Mercado:
  - Varrer, Parar e as preferências só valem para a conta que estava na tela;
  - a falha ao gravar as preferências aparece na aba;
  - recusa por limite na fase de vendas adia e repete a mesma espécie.
- Backup:
  - a leitura aceita números em texto e zera contadores e mapas inválidos, como a extensão;
  - o arquivo grava acentos sem escapar e cada sessão é serializada uma vez só;
  - a mensagem e a explicação mostram a pasta de verdade quando Downloads foi movida;
  - o backup automático espera a importação dos dados da extensão para não sobrescrever o backup dela.
- Importação da extensão:
  - uma falha que chega depois de trocar de conta não aparece na conta nova;
  - dois nicks no mesmo perfil não importam os mesmos dados da extensão duas vezes.
