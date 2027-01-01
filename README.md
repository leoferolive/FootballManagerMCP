# MCPFM

O MCPFM permite que um assistente de IA trabalhe dentro do seu save do **Football Manager 27**. Ele lê os dados do
próprio jogo em tempo real (elenco, táticas, partidas, adversários, observação, caixa de entrada, todo o banco de dados
de jogadores) e pode agir no jogo como você agiria: montar uma tática, enviar um olheiro, colocar um jogador na lista
de observação, fazer uma busca de jogadores. Funciona com qualquer cliente de IA compatível com o
[Model Context Protocol](https://modelcontextprotocol.io) (Claude Code, Claude Desktop, Codex e outros).

> **Este é um fork.** Este repositório ([leoferolive/FootballManagerMCP](https://github.com/leoferolive/FootballManagerMCP))
> é um fork do [FootballManagerMCP/FootballManagerMCP](https://github.com/FootballManagerMCP/FootballManagerMCP), o
> projeto original. Todo o crédito pelo MCPFM é dos seus autores. O fork traz uma correção para compilar o plugin com
> o BepInEx 6.0.0-be.785, este README em português do Brasil e as notas de teste no FM27 27.1.1 (veja
> [O que muda neste fork](#o-que-muda-neste-fork)). A licença continua sendo a [MIT](LICENSE) do projeto original.

Coisas que você pode pedir depois de configurar:

- "Como a minha tática está funcionando com este elenco? Quem está jogando fora de posição?"
- "Observe o Dundee United antes de sábado e monte uma tática para o jogo no slot 2."
- "Por que perdemos para o Hibs? Compare os números e me diga o que as minhas substituições mudaram."
- "Encontre laterais-esquerdos com menos de 23 anos que os meus olheiros avaliam com nota B ou melhor, e coloque os
  dois melhores na lista de observação."
- "O que tem na minha caixa de entrada? Alguma coisa urgente?"

A IA lê o que o jogo mostra para você. O conhecimento dos seus olheiros (a "névoa de guerra") vale, e os atributos
ocultos continuam ocultos, a menos que você peça por eles.

> O MCPFM é um projeto de fã. Não é afiliado nem endossado pela Sports Interactive ou pela SEGA. É um mod: pode quebrar
> com uma atualização do jogo, então faça backup dos seus saves.

## Sumário

- [O que muda neste fork](#o-que-muda-neste-fork)
- [Como funciona](#como-funciona)
- [Ferramentas](#ferramentas)
- [Segurança](#segurança)
- [Uso remoto (HTTP)](#uso-remoto-http)
- [Deploy contínuo (k3s)](#deploy-contínuo-k3s)
- [Central único (PC + Deck)](#central-único-pc--deck)
- [Requisitos](#requisitos)
- [Instalação](#instalação)
- [Atualização](#atualização)
- [Configuração](#configuração)
- [Solução de problemas](#solução-de-problemas)
- [Limitações conhecidas](#limitações-conhecidas)
- [Desenvolvimento](#desenvolvimento)
- [Roteiro](#roteiro)
- [Como contribuir](#como-contribuir)
- [Licença](#licença)

## O que muda neste fork

- **Compila com o BepInEx 6.0.0-be.785.** Algumas instalações do FM27 precisam dessa build corrigida do BepInEx,
  porque a build oficial faz o jogo fechar ao abrir. Com a be.785, o plugin não compilava: davam cerca de 650 erros
  CS0656 (membro `NullableAttribute..ctor` ausente), porque o `UnityEngine.CoreModule.dll` de interop gerado pela
  be.785 expõe um `System.Runtime.CompilerServices.NullableAttribute` público. O fork resolve isso com
  `src/Plugin/FootballManager.Plugin/NullableAttributes.cs`, que declara os atributos no próprio plugin. Se você já
  tem um BepInEx 6 IL2CPP funcionando no jogo, não precisa trocá-lo pela be.791.
- **Testado no FM27 27.1.1.2511875** (Steam, Unity 6000.3.18f1), com o jogo em Português (Portugal): o plugin carrega
  e as leituras funcionam (elenco, táticas, partidas, detalhe de partida com a análise pós-jogo, caixa de entrada,
  observação). As alterações (`set_tactic`, `scout_player` etc.) ainda não foram testadas na 27.1.1.
- **Testado também no FM27 27.2.0.2531741** (plugin recompilado contra o interop novo), em 09/12/2026: leituras
  (`get_game_status`, `get_squad`, `get_team`, `get_matches`, `get_inbox`, `get_player_history`,
  `get_player_percentiles`, `get_live_match`, `get_tactics`) e alterações (`set_tactic` com escalação, banco e
  instruções de time e de jogador; `continue_game` em várias paradas). `compatibility.ids` veio `ok`. A efetividade
  tática precisa do contexto de período (#154). O `reply_to_message` foi validado na 27.1.1, não na 27.2.0.
- **Testado também no FM27 27.2.1.2536568** (build 27314995, Steam de 15/12/2026), em 16/12/2026, com o MCPFM 0.18.2:
  leituras (`get_game_status`, `get_squad` com estatísticas e contratos, `get_matches`, `get_training`, `get_scouting`,
  `get_club_teams`, busca de jogador pelo id) e alterações (`set_training` com foco adicional de um jogador e
  `set_transfer_status` de empréstimo, ambas lidas de volta e desfeitas). A trava de escrita recusou corretamente um
  apply enquanto o jogo processava. O TaoStadiumMod 1.0.1 (mod de terceiros, não do MCPFM) quebra parcialmente nessa versão.
- **`numericRatings`, uma adição só deste fork à API.** Opt-in (`numericRatings=true`): notas e atributos como número, faixa `{min, max}` ou `null`, com o padrão da API inalterado (texto, como no upstream). O MCP liga o flag sozinho. Ainda depende de discussão com o upstream, já que muda o contrato; ver "Notas e atributos numéricos" na seção Ferramentas.
- **Notas de instalação e solução de problemas** que surgiram nesses testes: configuração do Claude Desktop (inclusive
  a versão da Microsoft Store), fonte do NuGet, conflito com plugins de tradução e acentos no terminal.

## Como funciona

```
AI client  --stdio-->  MCP server  --HTTP :5120-->  API  --HTTP :5121, localhost only-->  plugin inside FM27
(Claude, ...)          src/McpServer               src/FootballManager                    src/Plugin
```

1. **O plugin** (`src/Plugin`) é um plugin do [BepInEx](https://github.com/BepInEx/BepInEx) que roda dentro do jogo.
   Ele lê os dados do jogo da mesma forma que as telas do próprio jogo os vinculam, e envia os eventos do próprio jogo
   para alterar as coisas. Ele só escuta em `localhost` (no Proton, com senha, também na rede: veja
   [Senha na ponte](#senha-na-ponte)).
2. **A API** (`src/FootballManager`) transforma esses dados brutos do jogo em termos de futebol: jogadores, avaliações,
   táticas, números das partidas, relatórios de observação. Ela confere cada alteração com o que o jogo permite antes
   de enviá-la.
3. **O servidor MCP** (`src/McpServer`) expõe a API como ferramentas que o seu cliente de IA pode chamar.

Tudo roda no seu PC. Nada é enviado para lugar nenhum, exceto o que o próprio cliente de IA envia para o modelo dele.

## Ferramentas

| Área | Ferramenta | O que faz |
|---|---|---|
| Estado | `get_game_targets` | Só leitura: os jogos que a API alcança (PC, Deck) com `reachable`, save carregado, versão, `active` e `conflict`; só um fica conectado por vez, e com dois as escritas são recusadas (veja [Central único (PC + Deck)](#central-único-pc--deck)) |
| Estado | `get_game_status` | O estado do jogo e da ponte, sem alterar nada: se o plugin responde, versões do jogo e do plugin, o save aberto, a data e o time da carreira, o estado do Continuar, se há partida ao vivo, se as alterações seriam aceitas e se esta versão do jogo foi testada. Com a próxima partida hoje ou amanhã e o jogo ocioso, lê também a escalação (uma leitura pequena, só dos 11 ids de jogador do tático ativo) e, se a seleção estiver vazia ou incompleta (o jogo a limpa depois de algumas partidas), acrescenta um aviso em `warnings` mandando reaplicar com `set_tactic` (`lineup`); leitura que falha ou não responde não gera aviso. Nunca falha: com o jogo fechado ou sem save, devolve o que souber |
| Elenco | `get_squad` | O seu time principal (ou outro plantel do clube, com `squad`: veja `get_club_teams`): posições, condição física, moral, números da temporada; atributos e contratos se pedir; só alguns jogadores (`playerIds`, `positions`). Cada jogador traz `nextMatch` {`available`, `reasons`, `warnings`, `note`}: a disponibilidade para a próxima partida, derivada dos status já lidos (sem leitura extra). `available=false` com `reasons` (`Injured`, `Suspended`, `NotRegistered`, `Ineligible`, `InternationalDuty`, `OnLoan`, cada uma com chave, rótulo e detalhe); `null` quando há um status que não sabemos classificar (veja `note`; não presuma disponível); `true` quando nada bloqueia. `warnings` não bloqueiam: `FitnessTest`, `NeedsRest`, `OnAYellowCard`, `LowMatchSharpness` (ritmo abaixo de 60%, limiar assumido). Chaves do `FM.UI.PlayerStatusFlag` real (FM 27.2.0, 178 valores): bloqueiam `InjuredNotInTraining`/`HasDoesNotTrainInjury` (Injured), `CupTied` e `NoWorkPermit` (Ineligible), `UnregisteredWithRestrictedRule` e `RegisteredForDifferentTeam` (NotRegistered), `International` (InternationalDuty, ainda não visto ao vivo) e `OnLoanTo` (OnLoan); `InjuredInLightTraining` bloqueia como `Injured` quando o jogo marca o jogador como lesionado (reabilitação, visto ao vivo) e só avisa sem isso; só avisam `Tired`, `Jaded`, `LacksMatchFitness`, `NeedsARest`, `OnAYellowCard`, `FitnessTestResult`, `Play45Mins`, `ReceivingInjections` e `IsBeingRested`; o resto (categorias de inscrição, transferência, `SlightConcern`, que é insatisfação, eventos de partida) é inofensivo. **Não existe flag de suspensão**: o jogo manda a suspensão ou a inelegibilidade como uma linha de status sem flag (-1) com `IneligibilityReason` diferente de 0 (visto ao vivo no 27.2.0: 1 = "Suspenso para o próximo jogo", 10 = "Não pode ser inscrito para o próximo jogo", 24 = jogador à experiência inelegível na competição); ela aparece em `statuses` com a chave `Suspended` (motivo 1) ou `Ineligible` (outros) e bloqueia, com o motivo `Suspended` (1), `NotRegistered` (10) ou `Ineligible` (outros) em `nextMatch.reasons`. Chave fora da lista deixa `available` nulo |
| | `get_club_teams` | Só leitura: os plantéis do **seu clube**: o time principal e cada time de reservas, B ou de base (Sub-23/21/20/19/18/17..., conforme o país) que o clube tem. Cada um traz `id` (o id do time no FM), `key` (uma chave que não muda com o idioma: `first`, `youth1` (o time de base de nível mais alto), `youth2`, `reserves` ou `team<id>`; a faixa etária está no nome), `name` e `league` como o jogo escreve, `playerCount` e `isFirstTeam`. Não troca o time atual do jogo (as leituras só usam o contexto de time como o `get_team` e devolvem o seu depois). Os times vêm da lista `Club.Teams` do jogo (verificado ao vivo no save Ituano: time principal, Sub-20 e Sub-17); `league` fica ausente quando o jogo não responde a divisão (times de base), e um aviso nomeia esses times (desconhecida, não "nenhuma") |
| Táticas | `get_tactics` | Os seus três slots de tática com as avaliações de eficácia do jogo, e a tática ativa completa; um slot só (`slot`) ou sem as notas em outras funções (`includeRoleOptions`); cada posição da tática ativa traz `instructions` (instruções individuais com e sem bola); a tática ativa traz também o banco do dia de jogo em `bench` (`index` 11 em diante, `playerId` e `playerName`, na ordem que o `bench` do `set_tactic` aceita, para ler e gravar de volta; lista vazia = ninguém no banco, com aviso; `bench` ausente = o jogo não respondeu) e `noLineupSelected: true` quando o jogo não tem nenhum titular selecionado (nomes vazios por falta de seleção, com aviso) |
| | `get_role_fit` | Todas as funções de uma posição, e como cada um dos seus jogadores se sai em cada uma |
| | `get_squad_depth` | Só leitura: para um slot de tática (padrão o ativo), cada posição do onze com os `top` melhores do elenco na função dela (nota 0-20), condição, ritmo, lesão, se é titular e `nextMatch` (a mesma disponibilidade do `get_squad`). O slot ativo traz as duas fases, por chave de função; um slot inativo só a fase com bola, com a posição que o decodificador de rótulos (pt-PT) consegue ler e a função achada pela sigla do rótulo apenas quando uma única função da posição a tem (senão `roleKnown` false e nenhum candidato, nunca um palpite) |
| | `get_tactic_options` | Todos os estilos, mentalidades, formações e instruções que uma tática pode ter |
| | `set_tactic` | Cria ou altera uma tática num slot: formação, funções, escalação, instruções |
| | `set_set_pieces` | Altera as bolas paradas pelos eventos da própria tela: listas de cobradores por pé (esquerdo/direito), pedir ao assistente para preencher, ordem dos pênaltis e as jogadas ensaiadas (instrução de cada posição e arrastar uma posição para outra categoria). Simulação por padrão; só aplica com o `planToken`; recusa quando a responsabilidade está delegada ou não pôde ser confirmada. **Incluir um jogador novo numa lista de cobradores exige o plugin 0.15.0 ou mais novo** (recompile com o jogo fechado; num plugin antigo o plano é recusado sem mudar nada); a inclusão no pé direito nunca foi gravada da tela do jogo e está sem teste. `get_tactics includeSetPieces=true includeSetPieceRoutines=true` lista o que ela aceita |
| Partidas | `get_matches` | A sua temporada até agora, jogo a jogo, com a formação usada; filtros `last`, `competition`, `from`, `to`, `includeUpcoming` |
| | `get_match` | Uma partida em detalhe: os números dos dois times, gols, cartões vermelhos, disputas de pênaltis, substituições, a posição, função e estatísticas de cada jogador, e a análise pós-jogo do jogo |
| | `get_live_match` | A partida que você está jogando agora, lida da tela da partida (só leitura): placar, relógio e período, contexto (adversário, competição, estádio, clima, regras de substituição) e, dos dois times, cada jogador (em campo, no banco, substituído ou expulso, com a última posição de quem saiu: no seu time o jogo apaga essa posição, então vem a última posição em que o servidor o viu em campo (com a bola), marcada `positionFrom: "lastSeen"` com `positionSeenMinute`; sem ter sido visto (saiu antes da primeira leitura) fica sem posição, `"uncertain"`; condição, nota, gols, assistências, cartões, minutos de entrada e saída, números individuais) e os números do time somados dos jogadores; o bloco `tactic` traz a escalação atual por vaga: a vaga de um reserva que entrou mostra o jogador em campo com a posição e a função com a bola, lidas da linha do próprio jogador (uma leitura extra), e sem posição/função sem a bola (sem fonte no jogo; vem em `warnings`), e a vaga de um expulso sem substituto é omitida (pode haver menos de 11). Sem partida em andamento responde `inMatch: false`, sem erro. `includePlayers=false` dá uma leitura leve. Consulte no máximo a cada 10-15 s |
| Adversários | `get_team` | Um relatório de observação de qualquer time: campanha, estilo em casa e fora, formações e titulares habituais, elenco |
| Comparação | `get_player_percentiles` | Percentis de jogadores (1 a 10) contra os pares da mesma posição nos clubes de uma competição (ou da própria liga do jogador), com mediana, `n` e métricas compostas |
| | `get_player_history` | Só leitura: as temporadas passadas de 1 a 10 jogadores (padrão 3, máx. 10; por temporada e clube, mais novas primeiro): ano, clube, divisão, texto da transferência (e o valor numérico, `transferFee`) e a linha da liga (jogos, gols, assistências, nota média, % de passes, desarmes e dribles por 90, craque do jogo, cartões, jogos sem sofrer gol), com os totais de carreira na liga, a nota média ponderada por jogos e a tendência. `leagueOnly=false` traz também uma linha por tipo de competição. Veja a seção abaixo |
| | `get_squad_cost_benefit` | Só leitura: o desempenho (média dos percentis) de cada jogador do **seu elenco** ao lado de salário, fim de contrato e idade, com razões de custo relativas ao elenco. Veja a seção abaixo |
| | `get_function_scores` | Só leitura: nota 0 a 100 de jogadores para um **perfil dado por você** (pesos por métrica, atributo ou nota média), normalizada contra um pool (liga, pesquisa, shortlist, recomendações, elenco ou os ids dados), com os componentes de cada jogador e o ranking; saída em JSON, tabela ou CSV. Veja a seção abaixo |
| | `find_replacements` | Só leitura: dado um jogador **seu** (o titular), lista jogadores de uma liga ou das suas listas de observação que fazem pelo menos X% (padrão 90) da produção dele por 90 minutos nas estatísticas da posição e custam menos, ordenados, com `costConfidence` (`known`, `estimated`, `unknown`). Veja a seção abaixo |
| Observação | `get_scouting` | A sua estrutura de recrutamento: olheiros, focos, orçamento |
| | `get_scouted_players` | Jogadores de uma lista de observação (recomendações, lista de observação/shortlist, um foco, a busca de jogadores) |
| | `get_player` | Só leitura: o perfil completo de um jogador de qualquer clube, respeitando a névoa de guerra: o que os olheiros sabem dele (os mesmos campos do `get_scouted_players`: estrelas, nota, conhecimento, faixas de valor e salário, melhor função, atributos em faixas, relatório) mais a ficha pública (nascimento, altura, nacionalidades, naturalidade para jogador da casa, `positionCodes`, traços quando observado, mídia), jogos e gols pela seleção e na carreira, lesão atual, empréstimo, clubes interessados e propostas, fim do período de teste e o resumo do contrato (`wage`/`fullWage` `{amount, display}`); para um jogador do seu elenco, também papel no elenco, conselho de renovação, bônus e cláusulas. `includeAttributes`, `includeStats`, `includeReport` e `includeHidden` (esta pede o seu aval: habilidade atual e potencial e atributos ocultos, mascarados sem o In-Game Editor). A localização reaproveita as do `get_scouted_players`/`get_player_history`: elenco, listas de observação, resultados da busca, tabelas e elencos lidos por `get_competition_stats` e `get_expiring_contracts_by_league`, e a caixa do `search_database` (último recurso) |
| | `run_player_search` | Faz a busca de jogadores do jogo com filtros (idade, posições, nota, filtros rápidos, interesse) |
| | `create_recruitment_focus` / `remove_recruitment_focus` | Adiciona ou remove um foco de recrutamento |
| | `scout_player` / `shortlist_player` | Envia um olheiro para observar um jogador; adiciona um jogador a uma das suas listas de observação (pelo nome) ou o retira dela |
| | `shortlist_players` | Adiciona até 50 jogadores de uma vez a uma das listas de observação (pelo nome e duração), cada um pelo seu menu no jogo; simulação primeiro, aplica com o `planToken` (ou `expectedPlayers`); os que o jogo não oferece vêm em `skipped` e os ids que nenhuma lista alcança em `notFound`; para no primeiro que o jogo recusar |
| | `create_shortlist` | Cria uma nova lista de observação com nome, por exemplo para jogadores encontrados com `get_competition_stats` |
| | `scout_team` | Envia olheiros para observar todos os jogadores de um time, uma tarefa para cada |
| Recrutamento | `get_competitions` | As ligas cujas telas de estatísticas podem ser lidas: a sua, e as que o jogo simula por completo no seu continente, com a reputação de cada uma |
| | `get_expiring_contracts_by_league` | Os jogadores de uma liga cujo contrato termina em até N meses (1 a 24, padrão 6) da data do jogo, time a time, do que termina antes ao que termina depois (o seu time fica de fora; contratos sem data de fim só são contados); cada jogador pode ir direto para `shortlist_players` ou `scout_player` |
| | `get_competition_stats` | Os jogadores de uma liga ordenados por qualquer estatística da tela de estatísticas (xG, desarmes certos, passes certos, cabeceios ganhos, defesas...), filtrados por posição, idade e minutos, cada um cruzado com a sua observação e com o contrato dele |
| Testes | `offer_trials` | Oferece períodos de teste de 1 a 4 semanas a até 50 jogadores de uma vez (por exemplo, jogadores livres encontrados com a busca de jogadores); acha também jogadores do clube emprestados a outro clube |
| | `end_trials` | Encerra períodos de teste, ou retira ofertas ainda não respondidas, de até 50 jogadores de uma vez; acha também jogadores do clube emprestados a outro clube |
| Transferências (escrita) | `set_transfer_status` | Coloca ou tira jogadores do seu elenco da lista de transferências e/ou de empréstimo (`transferStatus`: `Listed`/`NotSet`; `loanStatus`: `Listed`/`NotSet`/`Unavailable`), até 50 por vez, pelo menu do jogador no jogo. Simulação por padrão; só aplica com o `planToken`. Não mexe no preço pedido (o jogo define) nem nas "Opções de Ofertas de Transferências" (algumas aceitam propostas sozinhas, vendendo o jogador): essas entradas nunca são enviadas. Quem já tem o estado pedido é pulado; o estado é relido depois (`after`). Acha também jogadores do clube emprestados a outro clube (a lista de emprestados do clube) |
| Treino | `get_training` | As sessões desta semana e da próxima, e a posição de treino, função, foco adicional, intensidade e avaliação de cada jogador |
| | `set_training` | Altera a posição e a função com bola de treino (`position` com o código FM, ex. `DR`, e `role` com a chave; `match` volta ao que o jogador faz nas partidas), o foco adicional, a função sem bola de treino (ids de `outOfPossessionRoleOptions` do `get_training`, 50 = nenhuma) e a intensidade dos jogadores (ou os coloca em descanso), e as sessões do cronograma |
| Banco de dados | `search_database` | A caixa de busca do jogo: qualquer jogador, membro da comissão técnica, clube, competição ou país do mundo |
| Caixa de entrada | `get_inbox` | As suas mensagens, das mais novas para as mais antigas, com as matérias de imprensa encaminhadas se pedir. Cada mensagem traz `canReply`/`hasReplied`, `latestResponse` (o texto da resposta já dada, nas palavras do jogo) e `actionType` (o tipo de cartão do jogo, um número: o mesmo valor vem com tipos diferentes de mensagem). Com `includeReplies`, a mensagem que está **aberta** na tela Mensagens do jogo traz `isOpen` e `replyOptions` (índice, rótulo, `isDisabled`, `isRecommended`, `isSupported`): o jogo só monta as respostas de uma mensagem para o cartão aberto, então as das outras não existem; sem mensagem aberta vem um aviso pedindo para abri-la. Só lê |
| | `reply_to_message` | Responde a mensagem aberta no jogo com uma das respostas do cartão (por índice ou rótulo exato), como o seu clique: simulação por padrão, `apply` com o `planToken`. A mensagem tem de ser a aberta (senão nada é enviado e a resposta diz qual está aberta) e só botões de resposta simples são enviados: uma resposta que abre diálogo ou painel (proposta de contrato, conversa) é listada como não suportada, para você responder no jogo. Depois de aplicar, a mensagem é relida (`hasReplied`, `latestResponse`); se o jogo não a mostra respondida, o passo fica `Unknown`. O `planToken` cobre a mensagem, o rótulo e os números da resposta e o cartão aberto: se o cartão mudou (por exemplo, respostas reordenadas, de modo que o índice passou a ser outra resposta), o apply é recusado com 409. A simulação traz `wirePlan`, o evento que o plugin enviaria, para conferir com o do jogo. Só envia botões que o jogo marca como resposta simples (lista de permissão). Exige o plugin recompilado (com um antigo, recusa pedindo para atualizá-lo) |
| Fluxo do jogo | `continue_game` | Avança o jogo apertando Continuar, como os seus cliques, e **para antes** de qualquer coisa que peça a sua atenção. `until`: `next_event` (padrão: até uma mensagem nova não lida, uma mensagem que exige resposta, um estado desconhecido ou o dia de jogo), `next_match` (até o dia de jogo; só para por mensagem que exige resposta, partida, dia de jogo ou estado desconhecido, não por mensagens comuns novas), `next_step` (um único clique; da véspera ele leva ao dia de jogo, e a simulação avisa disso) ou `date` (até `date`, `yyyy-MM-dd`, no máximo 60 dias à frente, como teto). `maxPresses` limita os cliques (1 a 100, 30 por padrão; um clique pode passar vários dias). Depois de cada clique espera o jogo terminar de processar (prazo de 90 s) e só decide de novo com o jogo parado; **nunca clica duas vezes sem ver o primeiro fazer efeito**. Única exceção, a navegação: em `Fixtures` e `Results` o primeiro clique só abre a tela de jogos/resultados do dia (botão "Jogos de Hoje"), sem mudar estado, data ou mensagens; um clique sem efeito aí conta como "abriu a tela" e a ferramenta dá **um** clique a mais no mesmo estado (com a mesma `expectDate`/`expectState`, e os dois contam em `presses` e em `maxPresses`); se esse também não mostrar efeito, para com `NoEffect`. Nos demais estados, clique sem efeito para de imediato. **Nunca entra em partida**: não clica com partida ao vivo, em estado do fluxo da partida (`TeamTalk`, `MatchLoading`, `Match`...), nas telas pré-jogo (`Tactics`, `SubmitTeam`...) nem no dia do jogo do seu time: da véspera ele aperta e, ao chegar à data da partida, para sem apertar (antes da escalação e da partida). Cada clique leva a data em que foi decidido (`expectDate`), e o plugin o recusa se o jogo já estiver em outra. Responde com `before`/`after` (data, estado do Continuar, não lidas, `mustRespond`, próxima partida), `presses`, `stoppedBecause` (`NewMessage`, `MustRespond`, `MatchDay`, `MatchFlow`, `NeedAction`, `UnknownState`, `NoEffect`, `ProcessingTimeout`, `MaxPresses`, `TargetDate`...) com `stopDetail`, as `newMessages` que chegaram e os `results` das partidas jogadas no intervalo. Com a próxima partida hoje ou amanhã (onde a execução termina, ou de onde a simulação parte), lê uma vez a escalação e, se estiver vazia ou incompleta, põe um aviso em `warnings` para reaplicar com `set_tactic` (`lineup`) antes da partida; é só aviso, nunca bloqueia nem para a execução, e leitura sem resposta não gera aviso. **O `apply` exige sempre o `planToken`**, mesmo com `PlanTokens:Required=false`, e é recusado (409) se o jogo estiver ocupado ao começar. Simulação por padrão (não aperta nada: diz se apertaria e onde pararia; com o jogo ocupado, em partida ou no dia de jogo diz por quê e não devolve `planToken`), `apply` com o `planToken`, que cobre o pedido e o estado do fluxo (data, estado, não lidas, próxima partida). **Avançar não tem desfazer** além de recarregar um save, e o autosave semanal pode sobrescrever o estado anterior: só aplique com o aval do usuário, de preferência numa cópia do save |
| Finanças | `get_finances` | Só leitura: orçamentos de transferências (inicial, comprado e **restante**, este lido do orçamento atual do clube e conferido ao vivo só uma vez, valor 0: confirme na tela Clube > Finanças antes de dizer que uma contratação é inviável) e salarial (total, restante, comprado), gasto e comprometido em salários e saldo do clube. Cada valor traz `amount` (número cru do jogo) e, quando o jogo tem, `display` (o texto dele, na sua moeda e período). **A unidade do `amount` não está confirmada** (hipótese: libras, salários por semana): veja `rawUnit`. O que o jogo não responde é omitido, com aviso; com `canViewBudgets` falso os orçamentos vêm `{}` |
| Equipe técnica | `get_staff` | Só leitura: a equipe técnica e a diretoria do clube (cerca de 40 pessoas, ~20 KB): id, nome, cargo (no idioma do jogo, não serve de chave estável), fim do contrato e atributos de treinador, médico e olheiro (1 a 20; o que o jogo mostra como "-" é omitido, nunca zero). Com `includeResponsibilities=true` lê também **quem cuida de cada responsabilidade** (a tela de responsabilidades do jogo, só leitura: abas 0-8 > grupos > itens com `userInControl`, `inCharge` {id, nome, cargo} e `canChange`; custa 28 leituras (6 por vez; ~0,3 s cada, medido em um save, mais com o jogo ocupado) e 13 KB para o time principal; com `allTeams=true` inclui também os times de base e reserva (aqui Sub-20 e Sub-17): 46 leituras e 25 KB; `allTeams` sozinho não lê nada e avisa; tipo -1 = do clube todo e 0 = time principal, ambos como `firstTeam: true`). Sem a opção, `responsibilities.available` é falso: não deduza de cargos. Nomes de abas, grupos e itens e os cargos vêm no idioma do jogo (não são chaves estáveis; os ids de aba e grupo são estáveis dentro da versão). Delegar (escrever) ainda não existe |
| Preparação | `get_fitness` | Só leitura: o elenco principal como o Centro Médico o vê, **do maior para o menor risco de lesão** (ordenado pelo número): condição e ritmo (percentual e a palavra do jogo), fadiga (número do jogo; quanto maior, mais cansado, e vai abaixo de zero), carga recente de jogos, risco geral de lesão com o motivo principal e a nota do Centro Médico, e a lesão atual (descrição, causa, `returnDays`, se é recorrente e a recomendação de minutos). Textos no idioma do jogo, só para exibir |
| | `get_opposition_report` | Só leitura: o relatório de observação de qualquer time (da sua liga e competições, ou um clube achado com `search_database`, pelo id): quem o escreveu, a avaliação do jogo para o próximo confronto, o jogador-chave, pontos fortes e fracos (das notas dos seus olheiros; vazios, com aviso, até eles observarem o time), lesionados (`returnDays` e o texto do jogo) e suspensos em todas as competições (`matchesRemaining` e o alcance). Ler o relatório de outro time o torna brevemente o time atual do jogo; o seu volta ao final (não rode junto com `set_tactic`). O parâmetro `include` acrescenta seções opcionais (cada uma custa mais leituras): `expectedLineup` (escalação esperada, com papel e função em e fora de posse como chaves), `tactics` (estilo tático esperado, instruções de equipe e perfil do treinador), `formations` (formações usadas e enfrentadas, do Data Hub) e `goalAnalysis` (como faz e sofre gols e as notas de bola parada; tipos de finalização e de assistência vêm como lista `{label, value}`, nunca como chave). Textos no idioma do jogo, só para exibir |
| Promessas | `get_player_promises` | Só leitura: as **promessas que você fez** (a tela de promessas do jogo: a jogadores, a treinadores que emprestam um jogador, à diretoria), cada uma com `recipient` {id (o mesmo do `get_squad`), nome, `isPlayer`}, título e descrição (no idioma do jogo), `startDate`, `endDate` (o prazo), `daysRemaining`, `timePassedPercent`, `status` (a frase do próprio jogo sobre como o jogador se sente com a promessa até agora: é a leitura confiável de ela estar sendo cumprida) e `target` {título, progresso, atual, meta} quando a promessa tem meta mensurável. `progressFlag` e `statusIcon` são números crus do jogo, de significado ainda não confirmado: não viram cumprida/quebrada/em risco. Por padrão (`includeConcerns=true`) traz também as **preocupações do elenco**: os jogadores com `reasons` (a lista do próprio jogo, ex.: "(Pediu para sair) ...") ou com uma área acima do neutro, e as `areas` (tempo de jogo, clube, gestão, tratamento) que o jogo não considera neutras, em qualquer direção, com `severity` e a frase do jogo: `severity` é um número cru (0 é neutro; o resto não está confirmado: visto 1 preocupado, 2 apoiando um colega, 5 pediu para sair, mas também -2 insatisfeito e -3 a -5 contente a radiante), então leia a descrição, nunca o sinal; quem só tem nível negativo e nenhum motivo não é listado. `includeConcerns=false` pula a leitura do elenco. `includeCompleted=true` lista também as promessas concluídas (`active` false; a lista estava vazia no save de teste). Duas leituras do jogo (promessas e elenco; a resposta crua do elenco tem ~45 KB, a do MCPFM só alguns KB); se a leitura do elenco ou a das concluídas falhar, o resto volta com um aviso. Falar com jogadores e fazer promessas ainda não é suportado |
| Transferências | `get_transfer_status` | Só leitura: o acompanhamento das negociações. `incomingOffers` (propostas formais de outros clubes por jogadores do elenco, com clube `{id, name}`, tipo, valor e data), `interests` (clubes só interessados, sem proposta), `listed` (jogadores na lista de transferências e/ou de empréstimos), `expiringContracts` (contratos que acabam em até `expiringWithinMonths` meses, 6 por padrão, com `canBeOfferedContract` e o ponto de partida de uma renovação: salário, função no plantel acordada, conselho da equipa técnica, bônus e cláusulas — incluindo cláusulas de rescisão — como a tela de contrato lista) e `outgoingOffers` (as propostas que **você** fez, com estágio da negociação). Propostas que também aparecem na tela de atividade de transferências trazem `offerId`, estágio, `requiresResponse`, `canAccept`, `canStall`, `canRejectCancelWithdraw` e `terms` (as colunas da tabela: nota do valor, cláusulas, opções, duração). Valores em `{amount, display}`: quote `display`; o `amount` (quando o jogo manda número) é em libras (conferido no FM27 27.2.0 com uma proposta: 15282 = "95m R$", com m = mil, ou seja 95.000 R$; num empréstimo é o valor por semana, e o `display` por mês). Textos no idioma do jogo |
| Memória da carreira | `list_career_notes` | Só leitura, **sem o jogo**: os saves e temporadas que têm notas e os arquivos de cada um (tamanho e data). As notas são arquivos Markdown fora do jogo (a memória de longo prazo de cada carreira), numa pasta configurada em `MCPFM_NOTES_PATH`; veja "Memória da carreira" abaixo |
| | `read_career_notes` | Só leitura: uma nota, o `INDICE` por padrão ou um assunto (`campanha`, `diario-de-jogos`, `taticas`, `escalacao`, `plantel`, `contratos-e-saidas`, `mercado`, `financas`, outro `.md`). `save` e `season` (use `save` para os arquivos do nível do save) vêm por padrão do jogo aberto (nome do save e ano da data do jogo); com o jogo fechado, passe-os |
| | `write_career_note` | Escreve uma nota (arquivo, não o jogo): `Replace` (arquivo inteiro), `Append` (ao fim) ou `Section` (substitui uma seção `## ...`, criando-a se não existir). `dryRun=true` só mostra o diff. Só `.md` dentro da pasta de notas, UTF-8 sem BOM, até 256 KB, sem `..`/caminhos absolutos/links simbólicos. Opcionalmente faz commit (e push) a cada escrita. Recusada com `MCPFM_NOTES_WRITE=false` |
| | `career_notes_status` / `career_notes_sync` | Sincronização das notas com o remoto git: `career_notes_status` (somente leitura) mostra ahead/behind e arquivos não commitados; `career_notes_sync` faz `pull` (rebase, sem perder nada; conflito aborta e lista os arquivos) ou `push`. Todo acesso às notas já puxa antes (veja `MCPFM_NOTES_SYNC_INTERVAL_S` abaixo); `MCPFM_NOTES_API_URL` aponta as ferramentas para uma API central de notas |

Nomes e rótulos vêm no idioma de exibição do jogo (confirmado com o jogo em Português de Portugal). Configurações e
funções também vêm com as chaves em inglês do jogo (`CentreForward`, `MuchHigherTempo`), que é o que o `set_tactic`
recebe. As posições seguem a mesma regra: `get_squad` traz `positions` (o texto do jogo, como `D/DA (E)`) ao lado de
`positionCodes` (`["DL", "WBL"]`), e `get_tactics` traz, em cada posição dos slots, `inPossession` (o rótulo do jogo,
como `MDCD (MAA)`) ao lado de `position` (o código em inglês, como `DMR`). No slot ativo o código é exato; nos outros ele
é inferido do rótulo a partir do vocabulário do slot ativo (`positionInferred: true`: confira com o nome da
formação) e vem `null` quando não dá para saber (por exemplo, um ala-defensivo
que a tática ativa não usa), caso em que vale o rótulo. `recommendedStyles` é uma lista de `{ key, label }`.

O pé preferido vem em `foot` em `get_squad`, no elenco de `get_team`, em `get_scouted_players` (inclusive os resultados
da busca) e em `get_competition_stats`: `{ "preferred": "LeftOnly", "label": "Só Esquerdo", "left": 20, "right": 7 }`.
`preferred` é `LeftOnly`, `Left`, `RightOnly`, `Right` ou `Either` (o `label` está no idioma do jogo) e `left`/`right`
são a força de cada pé, de 1 a 20; o que o jogo não informa fica de fora, e o `foot` inteiro some se ele não responde.

**Outros plantéis do clube (`get_club_teams` e `squad`).** `get_squad` aceita `squad` (padrão: o time principal): a chave (`first`, `youth1`, `youth2`, ...), o id do time, ou o nome como o jogo escreve ou uma parte dele que só um plantel tem (sem diferenciar maiúsculas, acentos e hífens: `sub 20` acha "Ituano Sub-20"; uma parte comum como "Ituano" escolhe o nome inteiro idêntico, senão dá erro listando os candidatos), todos de `get_club_teams`. O plantel escolhido volta com os mesmos campos e opções (`includeStats`, `statGroups`, `includeContracts`, `includeAttributes`, `playerIds`, `positions`), mais `teamId` e `squadKey` na resposta e `alsoInSquads` em cada jogador (os outros plantéis do clube em que ele também consta, ex.: um garoto da base que treina com o time principal). `includeRegistration`, `includeDiscipline` e `includeLoanedOut` só existem para o time principal e são recusados com outro plantel. Um plantel que o clube não tem devolve erro claro, listando os que existem; um plantel sem jogadores é uma resposta válida (lista vazia, com aviso). `nextMatch` e os status dos jogadores de outro plantel são lidos com esse time como contexto, e a que próxima partida o `nextMatch` se refere não foi verificado ao vivo (a resposta avisa). As estatísticas da temporada são as que o jogo dá a cada jogador lido com o plantel como contexto de time: podem contar as partidas dele pelo clube todo, e a resposta traz um aviso. O time do usuário é devolvido como o atual do jogo depois da leitura, como no `get_team`. As ferramentas de análise aceitam o mesmo `squad` (#234), sem mudar nada quando ele é omitido (o time principal, sem leituras a mais). **Regra dos pares de um plantel de base:** o jogo não responde de forma confiável em que divisão o Sub-20 joga (`Division.Name` ainda pendente) e as ligas de base costumam não ter estatísticas detalhadas; por isso `get_player_percentiles` e `get_squad_cost_benefit` **nunca** procuram a liga do plantel de base: o jogador é lido do próprio plantel (com as estatísticas da temporada de todos os grupos) e ranqueado contra os jogadores dos times principais da liga do usuário (ou de `competition`), com um aviso explícito de que o nível e os minutos não são comparáveis e os percentis são grosseiros. Com o mínimo padrão de 900 minutos a maioria dos garotos volta `excluded` (minutos), nunca como zero; baixe `minMinutes` sabendo disso. Um valor que o jogo não respondeu é desconhecido: vira aviso, não zero. `get_function_scores` e `find_replacements` não precisam de pares de liga: ver abaixo.

**Estatísticas por 90 minutos (Moneyball).** `get_squad` e `get_team` aceitam `statGroups`, uma lista de grupos
(`shooting`, `creating`, `passing`, `defending`, `pressing`, `aerial`, `physical`, `goalkeeping`, `discipline`; qualquer
outro valor, inclusive `usage` ou um número, dá 400 com a lista dos nove) que acrescenta, em cada jogador, o bloco `statGroups` com os
números da temporada atual (todas as competições oficiais do clube juntas), em chaves inglesas:
`{ "usage": { "appearances": 32, "minutes": 2098, "detailed": true, "distanceKmPer90": 13.38 },
"defending": { "tacklesCompletedPer90": 1.33, "interceptionsPer90": 4.075, "possessionWonPer90": 10.724, ... },
"pressing": { "pressuresAttemptedPer90": 7.765, "pressureSuccessPercentage": 29.83 } }`.
A skill `fm-moneyball-recruitment` guia o uso: quais grupos pedir por posição,
o corte de minutos e a comparação com os pares.

- **Taxas exatas.** O jogo zera as suas taxas por 90 até 71 minutos na temporada (e a distância até 89), então o MCPFM
  calcula cada taxa a partir do total do jogo (`total / minutos x 90`, a mesma fórmula do jogo), e só lê como vêm as três
  que existem apenas por 90 (`shotsPer90`, `shotsOutsideBoxPer90`, `sprintsPer90`). Taxas saem com 3 casas e percentuais
  (0 a 100) com 2. Abaixo de 90 minutos o jogador só traz o `usage`: nenhuma taxa vale com tão pouco jogo, e acima
  de uns 900 minutos elas já são confiáveis.
- **Zero é zero.** O valor 0 é uma medição do jogo (um goleiro que nunca pressionou tem `pressuresAttemptedPer90: 0`).
  O que o jogo não rastreou fica de fora: se o jogador não tem distância percorrida nem posse perdida, `usage.detailed` é
  `false` e os grupos que dependem desse rastreamento (`pressing`, `passing`, `physical`, `defending`) não aparecem; os
  que contam eventos (`shooting`, `creating`, `aerial`) ficam. Um grupo ausente quer dizer "não rastreado" ou "não
  pedido", nunca zero. `goalkeeping` só aparece para quem já enfrentou chutes.
- **Dados parciais.** `usage.distanceKmPer90` serve de filtro: um jogador de linha com menos de uns 9 km por 90 teve só
  parte das partidas rastreada (goleiros correm uns 5 a 6).
- **Goleiro.** `saves`, `savesPer90`, `savesHeld`, `savesParried`, `savesTipped`, `savePercentage`,
  `expectedSavePercentage` (o percentual que os chutes enfrentados valiam), `expectedGoalsPrevented` e
  `expectedGoalsPreventedPer90` (abaixo de zero: sofreu mais do que os chutes valiam), `cleanSheets` e `concededPer90`.
  `savesHeldPer90`, `savesTippedPer90` e `savesParriedPer90` (#181; do total e dos minutos).
- **Peso.** O parâmetro é opcional e a resposta padrão não muda. Cada grupo custa uns 0,15 KB por jogador (o elenco do
  Atlético Serrano, 46 jogadores, vai de 42 KB para 60 KB com `defending`, `pressing` e `goalkeeping`, e para 84 KB com os oito;
  o `get_squad` de 38 jogadores, de 18 KB para 36 KB e 59 KB), então peça só os grupos de que a pergunta precisa.
  `includeStats` continua dando os totais da temporada (gols, xG, xA, passes-chave), sem repetição aqui.
- **Leituras complementares (#163).** `passing`: `passesAttempted`/`passesCompleted` (totais) e `...Per90`, e
  `passCompletionPercentage` calculado dos totais (o jogo só dá o inteiro arredondado). `creating`:
  `openPlayCrossesAttempted`/`openPlayCrossesCompleted` (totais e por 90, só jogo aberto; `crossAttemptsPer90` e
  `crossesCompletedPer90` seguem contando todos). `shooting`: `shotsOnTargetPercentage` (no alvo / chutes, dos totais; some sem chutes), `penaltiesTaken`,
  `penaltiesScored`, `goalsOutsideBox`, `goalsFromDirectFreeKicks`, `freeKickShots` (totais; #181 acrescenta `penaltiesTakenPer90`,
  `penaltiesScoredPer90` e `goalsOutsideBoxPer90`, e em `aerial` o `keyHeadersPer90`). `defending`:
  `tacklesAttemptedPer90` (o jogo dá as tentativas; `tackleCompletionPercentage` = certos / tentados). `goalkeeping`:
  `penaltiesFaced`, `penaltiesSaved`. Grupo novo `discipline`: `yellowCards`, `redCards`, `offsides`, cada um em total e
  `...Per90` (todas as competições da temporada; mais é pior no ranking). O `usage` ganhou `startingAppearances` e
  `subAppearances` (o "23 (4)" do jogo), `playerOfTheMatchAwards`, `averageRating` (some sem partida avaliada) e
  `heightCm`: valem para o elenco, outros clubes, busca e listas. Os totais não entram nos percentis; as taxas sim.
  Tradução das vistas pt-PT: `Cabs` = cabeceamentos ganhos (`headersCompletedPer90`) e `Cab A` = tentados;
  `CT-JA`/`CC-JA` (jogo aberto) = `openPlayCrosses...`; `Crt` = interceptações (`interceptionsPer90`) e `Crt D` provavelmente
  as de `keyTacklesPer90` (a única estatística "decisiva" de defesa sem coluna própria; não confirmado no jogo).
- **Fora.** O jogo não entrega por jogador `TacklesWonPer90`, `ClearCutChances`, `FinalThirdPasses`, nem gols de
  cruzamento, interceptações decisivas ou gols de falta *indireta*; `goalsFromDirectFreeKicks` e `freeKickShots` existem
  mas contam só faltas diretas.

**Contratos do elenco.** `get_squad` aceita `includeContracts=true` (padrão `false`; a resposta padrão não muda) e traz, em
`contract` por jogador: `status` (tipo do contrato) e `type` (prazo), `endDate` (some quando não há término), `wage`
(`{amount, display}`: o que **o seu clube paga**; `display` é o salário como o jogo escreve, na moeda do usuário e com o
período; `amount` é o número cru; para emprestado de fora é só a parte do clube, e some, em vez de zero, quando o jogo diz
"N/D"), `fullWage` (`{amount, display}`: o salário do contrato inteiro, mesma unidade; é maior que `wage` em emprestados e
quando o clube divide), `value` (estimativa de valor, em texto), `askingPrice` (`{amount}`: preço pedido, só o número cru; some quando o clube
não definiu), `transferStatus`, `canBeOfferedContract` (dá para oferecer renovação) e `activeTransferOffersCount` (quantas
propostas outros clubes têm pelo jogador). Custa uns 0,3 KB por jogador. Para propostas, interesses, lista de transferências e contratos
perto do fim, use `get_transfer_status` (abaixo).

- **Dinheiro.** `amount` segue a convenção de `get_finances` (`amount` cru, `display` na moeda do usuário). São libras
  esterlinas por semana no salário, conferido ao vivo contra o `display` do jogo (38 pares cru/texto): num save em R$ o
  `display` é cerca de 27 vezes o `amount` (câmbio para R$ vezes 4,33 semanas por mês; o fator depende da moeda do save).
  Só os salários foram conferidos: fees, preço pedido, saldo e orçamentos presumem-se na mesma unidade (libras), sem conferência.
  **Não é a moeda do usuário**: cite `display` e `value`, e converta o número cru só com cuidado. O `askingPrice` só tem `amount`. O mesmo formato de `wage` e `askingPrice` vale no `contract` de
  `get_competition_stats` (antes eram texto e número soltos); lá o `fullWage` ainda precisa de conferência ao vivo.
- **Valores pendentes.** O jogo só envia alguns valores depois que uma tela os pede. O que não chegou fica de fora do JSON e
  o `warnings` da resposta cita os jogadores afetados: ausente quer dizer desconhecido, não zero. Pergunte de novo.
- **Propostas.** O `activeTransferOffersCount` só diz quantas existem; os detalhes (clube, data, valor, tipo) e as propostas
  feitas por você estão em `get_transfer_status`.

**Negociações (`get_transfer_status`).** Só leitura (`GET /api/v1/transfers/status?expiringWithinMonths=6`), para acompanhar as
negociações que respondem dias depois. Lido no jogo (FM27 27.1.1, save real) só com leituras GET, sem nenhuma escrita. Ler a tela de atividade de transferências (`Team.Club.TransferActivity`) não foi conferido quanto a estado de tela que ela possa criar (como o `get_team`), então isso não é garantido; leva uns 2,6 s no save de
teste (uma leitura do elenco, a data, uma por clube citado e quatro na tela de atividade de transferências).

- `incomingOffers`: lê `ActiveTransferOffersList` do elenco. Cada proposta traz `club` (`{id, name}`), `date`
  (`yyyy-MM-dd`), `type` e `fee`. O jogo só manda **texto** aí (`"0 R$"`, `"Fim De Contrato"`): `fee` vem só com `display`,
  sem `amount`, e `typeId` não existe. A proposta vista é uma abordagem por fim de contrato (a data é a do fim do contrato).
  Propostas à parte, na tela de atividade de transferências, em que o seu clube vende, também entram (`source`
  `transferActivity`), sem duplicar as da lista do jogador.
- `interests`: de `ActiveTransferOffersAndAllInterestsList`. Clube que só mostra interesse (`kind`: no jogo em português,
  "Interesse activo" ou "Falada"), sem proposta. Uma proposta formal fica em `incomingOffers`, não aqui.
- `listed`: jogadores com `TransferStatusDetails` ou `LoanStatusDetails` na categoria 0 (texto "Listado", visto ao vivo para
  empréstimo; para transferência presume-se o mesmo, pois só a categoria 2, "Indefinido", apareceu). A categoria 2 pode trazer
  uma dica (o clube pretende listar), que **não** conta como listado. Qualquer outra categoria gera aviso.
- `expiringContracts`: meses inteiros da data do jogo até o fim do contrato (`monthsLeft`, 0 quando acaba no mês),
  do mais próximo ao mais distante, com `canBeOfferedContract` (dá para oferecer renovação) e `activeTransferOffersCount`.
- `outgoingOffers`: **as propostas que você fez**, da tela de atividade de transferências (`Team.Club.TransferActivity`):
  `type`/`typeId` (1 = "Transferência"), `status`/`statusId` (estágio da negociação; 8 = "Contrato", conversa com o
  jogador), `fee` com `amount` numérico (0 numa transferência livre) e `display`, `wage` só em texto, `requiresResponse` e
  `canRejectCancelWithdraw`. Quem compra é o seu clube, e a outra ponta vai em `club`. Some se a tela não puder ser lida
  (há aviso); lista vazia quer dizer que não há propostas.
- **Dinheiro.** Mesma convenção de `get_finances`: cite `display`. O `amount` é o número cru do jogo, libras presumidas
  para valores de transferência, **sem conferência** (só os salários e o valor das transferências do `get_player_history` foram conferidos). `typeId`, `statusId` e as categorias
  são números do jogo: só os citados acima foram vistos; confie no texto. Os textos vêm no idioma do jogo.
- **Limites.** O jogo não entrega os termos da proposta recebida (`ContextTransferOfferDetails` fica pendente: a tela só o
  passa como contexto) nem a data de uma proposta da tela de atividade; o enum de `TransferOfferType` e de
  `TransferOfferStatus` não aparece nos assemblies (a propriedade é `sbyte`), então não há tabela id para nome. Com o jogo
  processando, a leitura falha pedindo para repetir quando estiver parado.

**Histórico de temporadas (`get_player_history`).** `players` (1 a 10 ids de jogador do FM), `seasons` (padrão 3, máximo 10;
um ano conta uma vez, mesmo com dois clubes nele) e `leagueOnly` (padrão `true`). Para cada jogador, as temporadas mais novas
primeiro, uma entrada por temporada e clube: `year` (`"2028"`, ou `"26-27"` quando a temporada atravessa dois anos), `club`,
`division`, `transfer` (o texto do jogo, no idioma do jogo: empréstimo, valor, "Descon."; vazio quando não houve), `transferFee` (`{amount, display}`: o número cru do jogo em libras, conferido ao vivo contra o texto, com o texto do jogo em `display`; `0` = nenhuma taxa paga (transferência livre ou empréstimo sem valor; o texto diz qual); ausente quando o `Fee` é -1 (sem transferência, "Descon."); o `display` pode trazer texto antes do valor ("Empréstimo - 33m R$"); a resposta traz `rawUnit` quando há valor; cite `display`, que vem na moeda do usuário) e `league` com `appearances`,
`goals`, `assists`, `averageRating`, `passCompletionPercentage`, `tacklesWonPer90`, `dribblesMadePer90`,
`playerOfTheMatchAwards`, `yellowCards`, `redCards`, `cleanSheets` e `conceded`. Temporada sem jogos: `appearances: 0` e o resto
omitido (o jogo manda `"-"`). Junto vêm os totais de carreira na liga (`career`), `weightedAverageRating` (a nota média da
liga das temporadas dadas, ponderada pelos jogos) e `ratingTrend` (`up`, `down` ou `steady`, com 0,1 de folga: a temporada mais
nova contra as mais velhas dadas; ausente com menos de duas temporadas com nota ou com menos de 5 jogos na mais nova, que pode estar em andamento). `leagueOnly=false` acrescenta a cada entrada
`competitions`, uma linha por tipo de competição do jogo (liga, copa, continental..., e `Global (Clube)` com tudo junto, no idioma do jogo),
com uma leitura a mais por temporada e clube (mais uma leitura de lista por jogador; 10 jogadores por 10 temporadas assim podem levar dezenas de segundos). O jogo **não guarda xG, pressões nem passes progressivos de temporadas passadas**, só
esses números básicos. O jogador precisa estar ao alcance das outras ferramentas (elenco, listas de observação, busca de jogadores,
estatísticas de competição lidas; senão vem em `notFound`; `search_database` acha qualquer um). Achar o jogador pela caixa de busca do jogo pode digitar de novo uma consulta anterior do `search_database` ali (só estado de tela); com um plugin mais antigo o guard pode recusar essa digitação e a chamada falha. Se o jogo esconde a carreira
do jogador, vem `hidden: true` sem temporadas nem números (visto ao vivo em um jogador de outro clube que ninguém observou: o jogo manda totais nulos e `"-"`). Nível de observação 0 sozinho **não** esconde a carreira: a maioria dos jogadores não observados de outros clubes tem carreira visível, com números reais. Jogadores do clube do usuário emprestados a outro clube também são achados.

**Percentis contra os pares (`get_player_percentiles`).** Para um jogador da base ou dos reservas do seu clube passe `squad` (veja a regra dos pares em "Outros plantéis do clube"): ele é lido desse plantel e ranqueado contra a liga do usuário, com aviso. `players` (1 a 10 ids de jogador do FM) dá, para cada estatística,
o valor, o percentil, a mediana e o `n` (os valores por trás do percentil: os dos pares que têm a estatística e o do próprio
jogador; `rough: true` abaixo de 10). Os pares são os jogadores de todos os clubes de uma competição (`competition`, como o
`get_team` a lista, com todos os times que o jogo lista nela; a liga do usuário por padrão; no máximo 40 times) que **podem
jogar** o grupo de posição (`GK`, `CB`, `FB`, `DM`, `CM`, `AM`, `W`, `ST`; lados juntos; um jogador pode ser par em vários
grupos) e têm `minMinutes` de temporada (0 a 5000, padrão 900). Vale a liga inteira, não o top-100 do `get_competition_stats`.

- **Jogadores de outras ligas.** Sem `competition`, cada jogador é ranqueado contra os pares **da própria liga**: o servidor
  o acha (elenco do clube, lista de observação, estatísticas de competição ou um resultado de `search_database`), lê a divisão
  do clube dele (`Club.MainTeam.Division.TeamList`, no máximo 40 times) e usa os elencos como pool, com o mesmo cache por clube
  e por data do jogo e a mesma leitura parcial ("N de M clubes lidos"). Jogadores da liga do usuário continuam contra a liga
  do usuário. Cada jogador traz `competition` (o pool usado) e a resposta traz `pools` (liga, `teams`, `clubsRead`,
  `playersRead`, `fromCache` de cada um); os campos do topo (`competition`, `teams`, ...) descrevem o primeiro pool. Com
  jogadores de ligas diferentes, um aviso diz que os percentis não são comparáveis entre ligas. Ligas sem estatísticas
  detalhadas seguem com `unavailable`, nunca com zeros. Jogador sem clube (sem contrato) ou fora do que o jogo consegue achar
  volta em `notFound`. Com `competition` informado nada muda (só clubes das competições do usuário). Ler uma liga estrangeira
  inteira custa o mesmo que a do usuário (uns 20 clubes na primeira chamada da data); jogadores de ligas diferentes somam as
  leituras. Não validado ao vivo: o caminho pelo jogador achado na busca (posicional nos resultados), o tempo de uma liga
  estrangeira e ligas não acompanhadas.

- **Cálculo.** Percentil = parcela dos valores que o jogador supera, empate valendo meio (`(abaixo + 0,5 x iguais) / n x 100`,
  com o próprio jogador entre os iguais): o melhor de 20 tem 97,5, todos iguais dão 50. Com menos de 5 valores (o do próprio
  jogador incluído) não há percentil (só valor, mediana e `n`); a mediana também inclui o jogador. Estatísticas em que menos
  é melhor (`possessionLostPer90`, `foulsPer90`, `goalMistakesPer90`, `concededPer90`) saem invertidas e marcadas com
  `lowerIsBetter`, então percentil alto é sempre bom. Totais da temporada (`saves`, `cleanSheets`, `goalMistakes`,
  `keyHeaders`, `expectedGoalsPrevented`, ...) e os números de uso (`minutes`) não se comparam e dão 400: use a forma por 90
  (`goalMistakesPer90`, que passou a existir no grupo `defending`).
- **Grupo do jogador.** O jogo dá as posições que ele joga, não a mais jogada, e as lista na ordem do campo (defesa
  primeiro), então "o primeiro" erraria (um `D (RC)` viraria lateral). A regra é, entre os grupos que ele joga, o primeiro de
  `GK`, `CB`, `DM`, `CM`, `AM`, `ST`, `FB`, `W`: função central antes de lateral, o mais defensivo de dois centrais (`D (RC)`
  é `CB`, `AM (RLC)` é `AM`, `DM, M (C)` é `DM`). Pode errar (um ponta que também joga de meia central, um lateral que joga
  de zagueiro): `positionGroups` traz todos e `positionGroup` força outro.
- **Dados não rastreados.** O que o jogo não rastreou (`usage.detailed` falso: pressão, passes, físico, defesa) fica em
  `unavailable` para o jogador e fora do ranking dos pares: nunca entra como zero.
- **Padrão por grupo.** Sem `metrics`, cada grupo tem 3 a 10 estatísticas (zagueiro: desarmes, interceptações, bloqueios,
  alívios, cabeceios, passes progressivos, posse ganha e perdida, faltas; atacante: npxG, gols, chutes, xA, dribles,
  pressões, ...). O goleiro é medido por `expectedGoalsPreventedPer90`, `savePercentage` e `expectedSavePercentage`;
  `concededPer90` e `savesPer90` só se pedidos, porque dependem tanto da defesa à frente quanto do goleiro. `metrics` aceita
  chaves como as do `statGroups` (`pressuresCompletedPer90`, `defending.blocksPer90`) e compostas; `composites: true` soma as
  compostas do grupo ao padrão.
- **Compostas** (por 90, dos totais do jogo; sem número se faltar alguma parcela):
  `defensiveActionsPer90` = desarmes ganhos + interceptações + bloqueios + alívios;
  `relativeDefensiveActions` = `defensiveActionsPer90` do jogador / o mesmo número do jogador de linha médio do seu
  time (média ponderada por minutos do elenco lido), então 1,2 é 20% acima dos colegas. **Não é ajuste pela posse**: só
  compara o jogador com o time dele (o ajuste pela posse, como na planilha do Mustermann, exigiria ler as partidas de cada
  time);
  `effortPer90` = pressões tentadas + desarmes ganhos + interceptações + sprints, uma soma simples em que pressões e sprints
  (uns 5 a 20 por 90) pesam mais que desarmes e interceptações (1 a 3): leia também as estatísticas separadas;
  `goalsMinusExpectedGoalsPer90` = gols - xG por 90 (pênaltis entram nos dois). `nonPenaltyExpectedGoalsPlusExpectedAssistsPer90`
  e `pressureSuccessPercentage` já são estatísticas dos grupos `shooting` e `pressing`.
  Compostas de ação (#163, planilha do Mustermann): `combinedAttackingActionsPer90` = passes tentados + cruzamentos
  tentados + chutes; `combinedDefensiveActionsPer90` = desarmes tentados + bloqueios + alívios + interceptações (os dois
  por 90). As taxas são frações dos ataques combinados (0,1 = 10%): `progressionRate` (passes progressivos),
  `keyPassRate` (passes-chave de jogo aberto), `crossCompletedRate`, `shotRate`, `boringPassRate` = (passes certos -
  progressivos - passes-chave) / ataques combinados (estilo, não qualidade) e `badPassRate` = (passes e cruzamentos
  errados) / ataques combinados (menos é melhor). `attackingActionShare` e `defensiveActionShare` = as ações combinadas
  por 90 do jogador / o total do time em uma partida (soma das ações da temporada de todo o elenco lido, dividida pelas
  partidas = minutos de todos / 990); só em leitura da liga, como `relativeDefensiveActions`. `nonPenaltyConversion` =
  (gols - pênaltis convertidos) / (chutes - pênaltis batidos), supondo que o jogo conte o pênalti como chute.
  `allanEffortScore` é uma **heurística** da planilha do Allan FCL, não uma taxa: a fórmula do "Placar de Esforço" da aba
  Box-To-Box da planilha FM27 (conferida contra uma linha dela, 1335,48), que usa **totais** da temporada (distância em km /100 x 10,
  pressões tentadas /100 x 10, pressões certas /50 x 10, desarmes certos x 10, desarmes decisivos /0,1 x 10) e uma **taxa** (km por 90
  /12 x 10) e subtrai 10 por erro que deu gol; os termos de total crescem com os minutos (e os dois de desarmes dominam), então compare
  jogadores com minutagem parecida e leia `effortPer90` para a visão por 90; pedida em
  `metrics`, a resposta traz um aviso em `warnings` dizendo isso. **Cruzamentos:** `combinedAttackingActionsPer90` e
  `badPassRate` somam os cruzamentos aos passes como na planilha do Mustermann, e **não foi verificado no jogo** se
  `PassAttempts` já inclui os cruzamentos (se incluir, contam em dobro). **Sem rastreamento:** passes, desarmes e
  bloqueios dependem do rastreamento detalhado do jogo; em ligas sem ele (`usage.detailed` falso) os grupos `passing` e
  `defending` somem, e todas as compostas que dependem deles (ações combinadas e suas taxas, shares, `allanEffortScore`)
  ficam em `unavailable`, nunca como zero. Estas
  também valem em `find_replacements` (as de time, só com a fonte `league`). Duas compostas sem peso, por definição (#181):
  `aerialDominanceIndex` (IDA da planilha: % de cabeceios ganhos x raiz dos ganhos por 90) e `tackleSuccessWithFouls` (o "% Des"
  da planilha: desarmes certos / (tentados + faltas), em %). Estatísticas novas ranqueáveis:
  `tacklesAttemptedPer90`, `shotsOnTargetPercentage`, `passesAttemptedPer90`, `passCompletionPercentage`,
  `openPlayCrossesCompletedPer90`, `yellowCardsPer90`, `offsidesPer90`.
- **Custo e cache.** A primeira chamada de uma data do jogo lê o elenco de cada clube da competição (uma leitura por time,
  4 de cada vez, com todos os grupos; uns 20 times, algumas dezenas de segundos). Cada elenco fica guardado por (clube, data
  do jogo): uma nova data descarta tudo, uma competição que divide clubes com outra reaproveita os elencos, e `fromCache` diz
  que nada foi lido. Um clube que o jogo não respondeu fica de fora com o aviso "N of M clubs read" e é lido de novo na
  próxima chamada (os outros não). Dentro da mesma data nada muda: depois de uma partida jogada ou de recarregar o save na
  mesma data, use `refresh: true`. A API atende uma requisição por vez, então nada mais corre enquanto os pares são lidos.
  Não troca o time atual do jogo (lê o elenco pelo clube principal).
- **Limite.** Os pares só vêm da liga do usuário e das competições que ele joga (as do `get_team`): um jogador observado
  de outra liga volta em `notFound`. Percentis de ligas diferentes não são intercambiáveis. No início da temporada poucos
  jogadores chegam a 900 minutos: se o corte passa da metade do maior número de minutos de alguém, a resposta avisa em
  `warnings` e vale baixar `minMinutes`.

**Custo-benefício do elenco (`get_squad_cost_benefit`).** Cruza o desempenho de cada jogador **do seu elenco** com o que ele
custa. Não dá nota única nem recomendação de compra ou venda: mostra as entradas e as razões, e a decisão fica com você.
`players` (ids do elenco) restringe; sem ele vale o elenco todo. `competition`, `positionGroup`, `minMinutes` e `metrics` são
os de `get_player_percentiles` (a primeira chamada de uma data do jogo lê os clubes da competição, com o mesmo custo e cache).

- **Desempenho.** `performanceScore` = média simples dos percentis (0 a 100) das `metricsUsed` estatísticas do grupo de
  posição do jogador, as mesmas de `get_player_percentiles`. **Não é um percentil**: a média de vários percentis se concentra
  perto de 50, então 60 já é bom. Todas as estatísticas pesam igual e algumas se sobrepõem (num atacante, chutes, chutes no
  alvo, gols e npxG contam várias vezes), então é um resumo grosseiro: compare só jogadores do mesmo `positionGroup` (o goleiro
  tem só 3). Estatísticas em que todos os pares têm o mesmo valor (liga que o jogo não rastreia em detalhe) saem da média, e a
  `performanceNote` avisa. Sem percentis (poucos minutos, fora dos clubes da competição) não há nota. Todos são ranqueados
  contra os mesmos pares, numa leitura só dos clubes (um único aviso "N of M clubs read").
- **Custo.** `wage` traz `display` (o texto do jogo, na sua moeda e período: cite este) e `amount` (número cru): o custo é
  o que o seu clube paga. Quando o jogo não dá esse valor ("N/D") mas o salário do contrato inteiro é conhecido, ele entra no
  lugar e o jogador vem com `wageBasis: "fullContract"` (e um aviso em `warnings`); ele conta nos postos e na mediana do
  mesmo jeito, então leia esses jogadores com cuidado. Com o clube pagando, `wageBasis` é `club`.
  O `amount` é em libras esterlinas por semana (`rawUnit`, conferido ao vivo) e **não é a sua moeda**:
  por isso o dinheiro cru só entra como posto e razão, nunca como valor. `wagePercentileInSquad` = posto (0 a 100, empate
  vale meio) do salário entre os jogadores do elenco com salário conhecido (sem valor com menos de 5). 
  `performancePercentileInSquad` = posto da `performanceScore` entre os jogadores com nota do mesmo `positionGroup` (com 5 ou
  mais; senão entre todos do elenco com nota, mesmo que só alguns jogadores sejam pedidos; `performanceRankBasis` diz qual; sem valor com menos de 5), porque a média se concentra
  perto de 50 e não se compara direto com um posto salarial. `valueGap` = `performancePercentileInSquad` -
  `wagePercentileInSquad`: os dois são postos, então positivo = ocupa posto mais alto em campo do que na escala salarial;
  indicativo. `wageVsSquadMedian` = salário cru / mediana do elenco (1 = típico). Tudo vale
  **só dentro deste elenco neste save**: não é preço nem se compara com transferências. Salário de emprestado pode ser só a
  parte deste clube.
- **Confiança do custo.** `costConfidence` é `known` só quando o jogo deu um salário acima de zero; `unknown` (amador, sem
  contrato, contrato enviado pela metade) fica sem razões, nunca com zero. A mediana é do elenco todo mesmo com `players`.
- **Contrato e idade.** `contractMonthsLeft` = meses inteiros da data do jogo até `contractEndDate` (0 se já passou);
  `expiringSoon` é verdadeiro com 6 meses ou menos. `ageStage`: `young` até 21, `developing` 22-23, `peak` 24-29, `veteran`
  30-32, `late` 33+ (uma tabela só, para todas as posições, escolha de desenho; goleiros rendem até mais tarde). `value` é o texto do jogo.
- **Outros plantéis do clube (`squad`).** Por padrão é o time principal. Com `squad` (chave, id ou nome, como no `get_squad`) o mesmo
  quadro sai para a base ou os reservas: salários, medianas e ranks de salário são **dentro desse plantel**, e o desempenho é o
  percentil contra os jogadores dos times principais da liga do usuário (ou de `competition`), com aviso (veja a regra dos pares em "Outros plantéis do clube").
  Jogador com poucos minutos fica sem nota, nunca com zero.
- **Outros clubes e a busca.** `get_squad_cost_benefit` só cobre o seu clube; para jogadores de outros clubes use
  `find_replacements`, abaixo.

**Notas por perfil (`get_function_scores`).** Pontua jogadores para um perfil de função que **você** passa; o servidor não guarda
nenhum peso (regra do épico #63): as visões e as funções de atributo prontas ficam na skill `fm-moneyball-recruitment` (`presets.json`).

- **Perfil.** `profile` é `{componente: peso}`, com pesos acima de 0. Um componente é uma métrica do catálogo de
  `get_player_percentiles` (qualquer chave por 90 ou percentual, ou uma composta: toda métrica nova do catálogo vale aqui sem
  mudança), uma **soma** de métricas escrita `"interceptionsPer90+blocksPer90"` (um peso e um teto só; o jogador precisa ter todas as
  partes), `"attr.<Atributo>"` (valor visível de 1 a 20; numa faixa `{mín, máx}` conta o ponto médio e o jogador sai `estimated`;
  atributos ocultos são recusados) ou `"rating"` (a nota média da temporada, lida para todos os pools).
- **Nota.** `Σ peso × componente ÷ Σ pesos presentes × 100`, com cada componente de 0 a 1 e sempre "maior é melhor": métricas em que
  menos é melhor (bolas perdidas, faltas, erros que levam a gol, gols sofridos) são invertidas, e `invert: [chaves]` inverte outras
  (nunca duas vezes). Um componente sem valor **não vale zero**: sai da conta, os pesos presentes são renormalizados, e `coverage`
  (parte do peso presente) e `missing` avisam.
- **Normalização.** `percentile` (padrão; parte do pool que ele supera, empate vale metade), `minmax` (posição entre o menor e o maior
  do pool), `zscore` (a acumulada da normal do z contra o pool; `z` vem no componente) ou `cap`: `(valor − piso) ÷ (teto − piso)` entre
  0 e 1, com `caps: {chave: teto}` e `floors: {chave: piso}` (padrão 0). Em `cap` atributos têm teto 20 e a nota média vai de 5 a 8,
  isto é `(nota − 5) ÷ 3`; uma métrica sem teto cai para o percentil (com aviso). Onde menos é melhor (ou em `invert`) o componente é `1 −` isso: **o teto vale ZERO** e o piso vale a nota cheia. Uma soma `a+b` só inverte se todas as partes forem de "menos é melhor"; uma mistura é recusada.
- **Pool (`pool`).** `league` (padrão; os clubes de `competition`, com o custo e o cache de `get_player_percentiles`; jogadores de
  outros clubes não têm atributos), `search` (o resultado da pesquisa do jogo: as primeiras `scanLimit` linhas são ordenadas e as `readLimit` (até 200)
  melhores lidas por inteiro), `shortlist`, `recommendations`, `squad` (o seu elenco; com o parâmetro `squad`, outro plantel do clube, ex.: o Sub-20: as notas são normalizadas **entre os jogadores desse plantel**, ou seja, dizem quem é o melhor dentro dele, não contra uma liga; só vale com `pool=squad`) e `players` (só os ids dados, no máximo 20, cada um lido da
  própria liga; as buscas param ao atingir 3 ligas). A normalização é sobre os jogadores do pool com `minMinutes` (900 quando o perfil tem estatística ou nota; 0 só com
  atributos) e que jogam `positionGroup`, se dado (para jogadores observados vale a posição em que os olheiros o avaliam melhor). Sem
  `players` todo o pool é pontuado e os `limit` melhores (50) são listados, com ranking sobre todos; com `players` quem não está no
  pool vem em `notFound`.
  Quem não tem minutos na temporada (sem clube, ou ainda sem jogar) fica fora dos componentes de estatística (sem valor, cobertura menor,
  sem entrar na distribuição de quem jogou); só os componentes de atributo pontuam esse jogador. `minMinutes` acima de 0 o tira do pool.
- **Formato.** `format` `json` (padrão), `table` (`columns` + `rows`, sem objetos aninhados) ou `csv` (o próprio texto: linha de
  cabeçalho, separador `;`, decimal com ponto, fim de linha LF, campos com `;` ou aspas entre aspas duplas; avisos no fim em linhas
  `# `; nada é gravado em disco). `columns`: `rank`, `name`, `age`, `club`, `minutes`, `score`, `coverage`, `id`, `wage`, `value`,
  `rating`, qualquer métrica, composta ou soma, uma métrica de `derived`, `attr.<Atributo>` (padrão: `rank`, `name`, `age`, `club`, `minutes`, `score` e os
  componentes do perfil). `get_scouted_players` aceita os mesmos `format` e `columns` (padrão `id`, `name`, `age`, `club`,
  `positions`, `grade`, `wage`, `value`); os grupos de estatísticas e atributos que as colunas pedem são lidos sem precisar pedir,
  e `wage` ali é o que os olheiros estimam que ele pediria.
- **Métricas suas (`derived`, #181).** `derived: {nome: {métrica: peso}}` define uma métrica **sua** como soma ponderada de métricas do
  catálogo (pesos podem ser negativos, nunca 0; no máximo 20 métricas de 30 partes; o jogador precisa ter todas as partes; o nome só
  tem letras, dígitos e `_` e não pode ser uma estatística, composta ou coluna existente). Ela vale pelo nome como chave do `profile`, em
  somas, em `caps`/`floors`/`invert` e como coluna: um índice de planilha (Flair, ICO, IVO) é dado do pedido, nunca código do servidor.
  Mais é melhor, a não ser que você a ponha em `invert`. Pela API: `derived=nome:métrica:peso`, um parâmetro por parte.
- **Preço como número e custo-benefício (`valueMin`/`valueMax`/`valueMid`/`wageAmount`, `ratios`, `maxValue`/`maxWage`).** O jogo só
  dá o valor do jogador como texto ("10m R$ - 25m R$", faixa dos olheiros): `valueMin`, `valueMax` e `valueMid` são os números lidos desse texto,
  **na moeda do usuário** (não em libras; "m" em pt-PT é mil, "M" milhões), e `wageAmount` é o salário bruto em **libras por semana** (o mesmo
  de `wageRaw`; no pool de listas, o salário que ele pediria). São métricas de "menos é melhor" (percentil invertido), usáveis como coluna, em
  `derived`, `caps`/`floors`/`invert` e em `ratios`. `ratios: {nome: "a/b"}` (ou `"a/b*escala"`) define uma métrica **sua** como razão de duas
  métricas (catálogo, preço, `rating` ou `derived`): nenhuma é peso nem índice do servidor, só a operação. Métrica sobre preço é "mais é melhor"; se as
  partes discordarem, mais é melhor (use `invert`). Jogador sem uma das partes, ou com denominador 0, fica sem valor. Pela API:
  `ratios=nome:a/b*escala`. `maxValue` e `maxWage` tiram do pool quem custa mais (valor médio / salário; quem não tem preço lido fica), para usar
  o orçamento restante de `get_finances`. Exemplo: `derived` com o `er` do Allan + `ratios: {"custo": "er/valueMid*1000000"}`.
- **Percentil por coluna (`columnPercentiles`, #181).** Com `format` `table` ou `csv`, depois de cada coluna numérica (métrica,
  soma, `derived`, `attr.*`, `rating`) vem `<chave>.pct`: o percentil de 0 a 100 do jogador entre os jogadores pontuados do pool (o
  mesmo corte de minutos e de posição; sempre "maior é melhor", com as métricas de "menos é melhor" e as chaves de `invert`
  invertidas; sem valor ou com menos de 2 valores no pool a célula fica vazia). É o equivalente da escala de cores / setas de
  quintil da planilha do Allan FCL: uma chamada devolve valor e lugar no pool por coluna. `invert` pode nomear uma coluna que
  não está no perfil.
- **Visões da planilha do Allan FCL (#181).** A seção `allanFcl` do `presets.json` da skill traz as visões da planilha "Moneyball FM27"
  (Goleiros, Zagueiros, Laterais, Volantes, Box-To-Box, Armadores, Avançados, Time e Overall): as colunas de cada aba, os limiares
  fixos de cor e os índices (Flair, ICO, IVO/IPO/ER...) como `derived`. A planilha não tem nota ponderada, então elas se chamam com
  `columnPercentiles: true` e a ordem é a do usuário (veja a skill, seção 13). Composta de equipe
  (`relativeDefensiveActions`, `attackingActionShare`, `defensiveActionShare`) só nos pools `league`, `players` e `squad`; nos
  de listas é recusada, e `allanEffortScore` traz o aviso de heurística. Pesos negativos só existem dentro de `derived`; no
  `profile`, use peso positivo numa métrica de "menos é melhor" (`goalMistakesPer90` já é invertida).
- **Receitas de busca (#188).** `allanFcl.recipes` do `presets.json` traz receitas nomeadas como dado: "Avançados Brasil", "Pontas Brasil",
  "Laterais Brasil", "Volantes Brasil", "Zagueiros Brasil", "Goleiros Brasil" e a variante "Jovens" (até 23 anos). Cada uma tem `search`
  (o que `run_player_search` grava hoje), `conditions` (o que o editor de filtros acrescentaria: divisões e minutos por fase da temporada;
  aplicadas à mão até o #185 ser verificado), `costBenefit` e a visão Allan. O fluxo (dry run, avisar das condições a pôr à mão, ou cair no pool `league`
  por divisão) e a "receita a partir da busca atual" (texto para colar, sem gravar nada no servidor) estão na skill, seção 13.
- **Limites.** A primeira leitura de liga de uma data leva dezenas de segundos; o pool `search` lê até 200 jogadores por inteiro.
  `get_player_percentiles` ainda não aceita `pool`.

**Auditoria de substituição (`find_replacements`).** Dado um titular seu (`playerId`, do `get_squad`), lista quem faz pelo menos
`minProduction`% (padrão 90, de 50 a 150) da produção dele nas estatísticas do grupo de posição e custa menos. É uma triagem
grosseira, não uma recomendação de compra: encaixe tático, taxa, disponibilidade e vontade do jogador não entram.
Com `squad` (um plantel do clube, ex.: "quem do Sub-20 serve para lateral direito?") os candidatos são os jogadores **desse plantel** que
jogam o grupo e têm os minutos pedidos, comparados pelos próprios números da temporada (fonte `Squad`, sem percentil nem ajuste de nível de
liga: a `productionRatio` é grosseira) e custados pelo salário que o clube já paga a eles; o titular continua sendo do time principal. `squad` não se combina com `source`.
Os que ficam de fora (outra posição, sem estatística detalhada, poucos minutos) são contados nos avisos.

- **Candidatos (`source`).** `league` (padrão): os jogadores dos clubes de uma competição (`competition`, a sua liga se omitida;
  uma liga estrangeira funciona, com o mesmo custo e cache do `get_player_percentiles`: a primeira chamada de uma data lê os
  clubes). `recommendations`, `shortlist` ou `search`: as suas listas de observação (a busca precisa estar montada, veja
  `run_player_search`), no máximo `candidatesRead` jogadores (padrão 100, até 200); eles entram no grupo pela posição em que os
  olheiros o avaliam melhor e só são comparados pelas estatísticas, sem percentil entre pares. Os jogadores do seu elenco nunca são candidatos.
- **">= X% da produção".** Para cada estatística por 90 minutos do grupo (o conjunto padrão de `get_player_percentiles`, ou
  `metrics`) em que o titular tem valor **acima de zero**, a razão do candidato é o valor dele / o do titular (onde menos é
  melhor, o do titular / o dele), nunca abaixo de 0 e **limitada a 1,5**, para que um valor extremo não pague o resto.
  `productionRatio` = média simples das razões x 100 (100 = produz o mesmo; 90 = 90%). Escolha de desenho: razão por métrica
  contra os valores do próprio titular (e não a média de percentis), porque diz "quanto do que ele faz eu mantenho", sem
  depender de quantos pares há na liga. Estatísticas em que todos os pares têm o mesmo valor (liga sem rastreio) ou em que o
  candidato não tem valor saem da média; ele precisa de pelo menos metade das estatísticas (e de 3, quando há 3 ou mais),
  e `metricRatios` mostra cada uma. As estatísticas se sobrepõem e um ano de taxas por 90 é ruidoso. Candidatos da liga trazem também
  `performanceScore` (média dos percentis entre os pares da competição, a mesma nota do `get_squad_cost_benefit`).
- **Custo (sem alegar moeda).** `wageVsIncumbent` = salário cru do candidato / o do titular, uma razão sem unidade (abaixo de 1
  = mais barato); o `amount` cru é tratado como libras esterlinas por semana, como os salários do elenco, e **não é a sua moeda**: cite `wage.display`. Conferido ao vivo num save em R$: o salário do contrato e a faixa dos olheiros trazem números crus cerca de 27 vezes menores que o texto em R$ por mês (mesmo fator dos salários do elenco), e o salário do contrato igualou o do contrato inteiro nas 12 linhas de outros clubes lidas das listas de observação. **Não conferido**: os mesmos caminhos nas linhas de elenco dos clubes de uma liga (fonte `league`) e o salário de jogador emprestado (pode ser só uma parte). Só entram os
  com `wageVsIncumbent` abaixo de `maxWageRatio` (padrão 1, de 0,1 a 2). `costConfidence`:
  `known` = o salário que o clube dele paga hoje, lido do contrato (`wageBasis` `club`, ou `fullContract` quando o jogo não dá
  o do clube); `estimated` = ponto médio da faixa de salário pedido que os olheiros estimam (`wageBasis` `scoutRangeMidpoint`,
  `wageRange` traz o texto do jogo): é o que ele **pediria** ao seu clube, não o que ganha, e a faixa é larga enquanto ele
  é pouco observado (uma faixa que os olheiros não conhecem é `unknown`, nunca um salário); `unknown` = nenhum dos dois (névoa de guerra): sem razão, fora da lista a menos que `includeUnknownCost`,
  e contado em `leftOutUnknownCost`. O salário `known` é o que ele ganha hoje no clube dele, em geral abaixo do que pediria numa transferência (`estimated`): quando os dois aparecem na lista há um aviso, e `wageVsIncumbent`, `maxWageRatio` e `rankBy=cost` favorecem os `known`. Se a base do titular (`fullContract`) difere da do candidato há um aviso. Se o próprio titular não tem salário, o custo não é comparado (aviso) e ninguém recebe razão.
- **Entre ligas.** As estatísticas por 90 minutos de ligas diferentes não são ajustadas ao nível da liga: ao comparar com uma liga
  estrangeira (o titular vem da sua liga) ou com uma lista de observação (jogadores de qualquer liga) há um aviso em `warnings`
  e `productionRatio` deve ser lido como aproximado. Uma estatística em que o titular tem 0 (inclusive onde menos é melhor,
  como perdas de bola) não entra na comparação. `minMetricRatio` (por candidato) é a menor das razões por estatística (0 a 1,5), para que uma média alta que esconde uma estatística perto de 0 apareça; `metricsNeeded` e `metricRatioCap` mostram o mínimo de estatísticas
  por candidato e o teto da razão (1,5).
- **Ordem e cortes.** `rankBy` `production` (padrão: maior produção primeiro) ou `cost` (menor `wageVsIncumbent` primeiro);
  custos desconhecidos ficam por último. `maxAge`, `minMinutes` (padrão 900) e `limit` (padrão 10, até 30) cortam a lista; os
  contadores `candidatesRead`, `comparable`, `qualified` e `matching` mostram o funil. Leituras limitadas: uma do elenco e uma
  competição (cache por data) ou até `candidatesRead` observados.

**Respostas menores (filtros opcionais).** As respostas entram inteiras no contexto do modelo, então três ferramentas
aceitam filtros. Todos são opcionais e, sem eles, a resposta é a de sempre. Pesos medidos num save real (Real Vilanova, 38
jogadores, 44 partidas):

| Ferramenta | Parâmetro | Efeito |
|---|---|---|
| `get_matches` | `last` | só as N partidas jogadas mais recentes (cerca de 0,4 KB cada; a lista toda tinha 16 KB) |
| | `competition` | só essa competição, pelo nome que o jogo escreve (sem distinguir maiúsculas e acentos; um trecho único serve). Nome desconhecido ou ambíguo dá 400 com as competições que têm partidas |
| | `from`, `to` | datas `yyyy-MM-dd`, inclusivas; `from` depois de `to` dá 400 |
| | `includeUpcoming` | `false` tira os próximos jogos |
| `get_tactics` | `slot` | 1 a 3: só esse slot é avaliado e listado (cerca de 3 KB em vez de 9 KB, e o jogo não calcula a eficácia dos outros dois). A tática ativa vem completa só se o slot pedido for o ativo; senão `active` é omitido. Slot fora de 1-3 ou que o jogo não tem dá 400 |
| | `includeRoleOptions` | `false` esvazia `roleOptions` (a nota em cada outra função da posição, cerca de 14 KB dos 23 KB). A função e a nota da posição ficam; para comparar funções use `get_role_fit` |
| | `includePlayerInstructions` | `true` (padrão) inclui, em `inPossession` e `outOfPossession` de cada posição da tática ativa, `instructions`: só os grupos com opção definida (pelo usuário ou pela função) ou travados, cada um com `groupKey`/`groupLabel`, `optionKey`/`optionLabel` (as keys são as do `set_tactic`; ausente = não definida) e `locked` (a função ou posição fixa o grupo). Grupo que não aparece não está definido; lista vazia = nenhum. Custa 22 leituras ao jogo (quatro por vez, cerca de 1 s); `false` omite. Se a leitura de uma posição falha, `instructions` fica ausente e entra um aviso em `warnings`; se o jogo para de responder, as leituras restantes são puladas (um aviso) |
| `get_training` | `includePositionOptions` | `true` lista também `positionOptions` (jogadores de linha) e `goalkeeperPositionOptions`: as posições de treino (código FM e rótulo) com as funções com bola (chave e rótulo) que o `set_training` aceita em `position`/`role`. Fica de fora por padrão: a lista que o jogo monta é grande (cerca de 24 KB) |
| `get_squad` | `playerIds` | só esses jogadores (ids do próprio `get_squad`); ids que não estão no elenco saem em `warnings`, sem erro |
| | `positions` | só quem joga em alguma dessas posições (códigos FM, como `DL`, `WBL`, `ST`), pelo `positionCodes`; código desconhecido dá 400. Com `playerIds`, as duas condições valem |

Com filtro, `get_matches` mantém `overall`, `home` e `away` sobre a temporada toda e acrescenta `filteredRecord`, o
retrospecto das partidas oficiais listadas em `played` (amistosos nunca contam). No `get_squad`, o jogador custa cerca de
0,5 KB, mais 0,9 KB com `includeAttributes` e 0,3 KB com `includeStats`. O filtro de `get_squad` reduz o que volta, não o
que o jogo lê (o plugin lê o elenco inteiro numa chamada).

**Recrutamento por números (listas de observação).** `get_scouted_players` aceita os mesmos `statGroups` (recomendações,
lista de observação, focos e resultados da busca) e mais dois parâmetros, todos opcionais, de modo que a resposta padrão
não muda:

- `minMinutes` (0 a 10000): tira quem jogou menos minutos na temporada, e quem não tem dados de minutos. `0` mantém
  quem tem 0 minutos. Traz o `usage` de cada jogador. O padrão sugerido nas descrições é 900. A resposta ganha `matching`
  (quantos passaram do corte) e `minMinutes` (o corte aplicado).
- `sortBy`: ordena por uma estatística, da maior para a menor, e quem não a tem (grupo não rastreado, menos de 90
  minutos, sem minutos) vai por último. A chave é `grupo.estatistica` na grafia da resposta
  (`pressing.pressuresAttemptedPer90`, `passing.progressivePassesPer90`), só a estatística (`possessionWonPer90`, os
  nomes são únicos) ou um número de uso (`minutes`, `appearances`, `distanceKmPer90`). Um `-` na frente inverte, do
  menor para o maior, para as estatísticas em que menos é melhor (`-possessionLostPer90`, `-concededPer90`,
  `-foulsPer90`); quem não tem a estatística continua por último. Uma chave inválida dá 400 com a lista. O grupo da chave
  volta na resposta, mesmo sem constar em `statGroups`. Sem `sortBy` a ordem continua a da nota do olheiro.
- **Piso de minutos.** Ordenar por uma taxa ou percentual sem `minMinutes` aplica um piso de 450 minutos (a taxa de quem
  jogou 20 minutos lidera qualquer ranking); `minMinutes: 0` tira o piso. O corte aplicado volta em `minMinutes`.
  Ordenar por número de uso (`minutes`, ...) ou por um total (`saves`, `cleanSheets`, `expectedGoalsPrevented`,
  `goalMistakes`, `keyHeaders`, ...) não tem piso.
- Na **busca** (`source: "search"`), `minMinutes` ou `sortBy` ranqueiam os primeiros `scanLimit` resultados (2000 por
  padrão, até 5000), não só os 50 do padrão: o MCPFM lê esses resultados em páginas de 100 com apenas o id, os minutos e o
  grupo do `sortBy` (sem `sortBy`, a nota do olheiro, para trazer os mais bem avaliados acima do corte), ordena e só então lê por completo os melhores `limit` (50 por padrão, até 200), com todos os
  `statGroups` pedidos. Cada um é lido pela posição em que o ranking o viu; posições próximas (até 5 posições entre elas) viram
  uma leitura só, e se a busca mudou e o jogador saiu do lugar ele é procurado pelo id (no máximo 10 buscas por id; os demais fora do lugar contam
  direto em `moved`). Quem não é achado fica de fora e conta em `moved`. `scanned` diz quantos resultados foram lidos para o ranking e `total` quantos a busca tem; se `scanned`
  é menor que `total`, o ranking não vê o resto (afine a busca com `run_player_search` ou aumente `scanLimit`). Os tempos
  dessa leitura ainda não foram medidos no jogo: serão medidos depois, e o teto de 1000 pode mudar com isso.
- **Névoa de guerra.** As estatísticas da temporada não são mascaradas pela observação: jogadores com conhecimento 0
  trazem os números como qualquer outro (o que o olheiro esconde, como atributos e faixas de valor, continua escondido).
  Ligas sem dados detalhados aparecem com `usage.detailed: false` e sem os grupos de rastreamento: dado ausente, não zero.
- **Peso.** Só quem pede recebe: cada grupo custa uns 0,15 KB por jogador, como no elenco. Combine com `limit`.

Exemplo: `get_scouted_players(source: "search", statGroups: ["defending","pressing"], minMinutes: 900,
sortBy: "defending.possessionWonPer90", limit: 20)` devolve os 20 melhores da busca (entre os primeiros 2000 resultados).

Todas as ferramentas declaram *anotações MCP* (`readOnlyHint`, `destructiveHint`, `idempotentHint`, `openWorldHint`) e
um título, que o `tools/list` devolve ao cliente. Veja a classificação em [Segurança](#segurança).

**Saída estruturada.** `get_game_status`, `get_squad`, `get_matches`, `get_match` e `get_player_percentiles` declaram `outputSchema` no `tools/list` e, numa chamada bem-sucedida, devolvem o mesmo JSON em `structuredContent` além do texto (o texto continua, para clientes que ignoram o campo). Erros (`isError`) ficam só em texto. Os esquemas são JSON Schema de objeto e valem nas versões de protocolo 2025-06-18 e 2025-11-25. Notas e atributos são numéricos nesses esquemas: o MCP pede `numericRatings=true` à API em toda chamada (ver abaixo). Cada esquema custa contexto em toda sessão (uns 13,5 KB no total, compactos, dos quais 6,6 KB do `get_match`; cerca de 14% do `tools/list`); por isso só as ferramentas de leitura de maior uso foram migradas, e as descrições em prosa foram mantidas.

O repositório também traz duas **skills** para o Claude, que conduzem o modelo por um roteiro com essas ferramentas:
`skills/fm-tactical-analysis` (análise tática completa e plano de jogo) e `skills/fm-moneyball-recruitment`
(recrutamento e avaliação de jogadores por números: por 90, corte de minutos, comparação com o elenco; veja o
[passo 8](#8-opcional-instalar-as-skills)).

### Memória da carreira (notas)

`list_career_notes`, `read_career_notes` e `write_career_note` guardam a memória de longo prazo de cada carreira em arquivos Markdown **fora do jogo**, para que quem só tem o MCP (outro computador, o Claude no celular) leia e atualize o mesmo que o Claude Code. Nada disso toca o jogo, não passa pelo plano/`planToken` e funciona com o jogo fechado (os padrões de `save` e `season` é que precisam do jogo aberto).

O formato é o do `Save\README.md` do FM27: `<pasta de notas>\<nome do save no jogo>\<ano da temporada>\<assunto>.md`, um arquivo por assunto (`INDICE`, `campanha`, `diario-de-jogos`, `taticas`, `escalacao`, `plantel`, `contratos-e-saidas`, `mercado`, `financas`), mais arquivos do nível do save, sem temporada (`INDICE`, `alvos-permanentes`). Cada arquivo começa com a data do jogo da última atualização e cada anotação diz a data do jogo em que foi lida. Ler só o `INDICE` e o assunto em pauta; atualizar só o assunto que mudou.

Como funciona: são operações de arquivo, então vivem na API (`/api/v1/career-notes`, sem esperar a vez do jogo) e o servidor MCP só as chama, como qualquer outra ferramenta; assim um MCP remoto continua funcionando pela API. A pasta é lida **pela API**, então a variável tem de chegar a ela: com o auto-start o servidor MCP a repassa (defina-a no `env` do servidor MCP); com a API iniciada à mão (`Iniciar-API.cmd`), defina-a no ambiente dela.

| Configuração | Padrão | O que é |
|---|---|---|
| `MCPFM_NOTES_PATH` | (não configurado: as ferramentas dizem isso) | A pasta raiz das notas. No Windows local, sugestão: a pasta `Save` dentro da pasta do FM27 (`C:\Program Files (x86)\Steam\steamapps\common\Football Manager 27\Save`). Também aceita `CareerNotes:Path` no `appsettings.json` da API |
| `MCPFM_NOTES_WRITE` | `true` | `false` recusa toda escrita (a simulação `dryRun` e a leitura seguem). Com `MCPFM_READONLY=true` (padrão no modo HTTP) `write_career_note` nem aparece na lista de ferramentas; veja "Uso remoto (HTTP)" |
| `MCPFM_NOTES_GIT` | `false` | `true` faz um commit por escrita (`notes(<save>/<temporada>): <assunto> via MCPFM`), só do arquivo escrito, com o `git` do PATH; a pasta precisa estar dentro de um repositório. Falha do git vira aviso: o arquivo continua escrito |
| `MCPFM_NOTES_GIT_PUSH` | `false` | `true` faz `git push` depois do commit (precisa de credenciais que funcionem sem perguntar nada) |
| `MCPFM_NOTES_GIT_SSH_COMMAND` | (vazio) | Passado ao git como `GIT_SSH_COMMAND`, para empurrar com uma **deploy key** SSH, por exemplo `ssh -i /secrets/notes/deploykey -o IdentitiesOnly=yes -o UserKnownHostsFile=/secrets/notes/known_hosts`. Só caminhos; a chave nunca vai para log nem resposta (URLs com credencial também são mascaradas nas mensagens do git) |
| `MCPFM_NOTES_SYNC_INTERVAL_S` | `30` | Com `MCPFM_NOTES_GIT=true`, **todo acesso sincroniza antes**: `list_career_notes` e `read_career_notes` fazem `git pull --rebase --autostash` (no máximo uma vez por este intervalo, com limite de 15 s; `0` = a cada acesso) e `write_career_note` faz o pull antes de escrever (e o push depois, com `MCPFM_NOTES_GIT_PUSH=true`). Se um leitor esperar mais que 15 s por uma escrita em andamento, recebe o conteúdo local com aviso. O git roda sempre com `core.symlinks=false` (um link simbólico vindo do remoto vira arquivo comum) e o caminho da nota é conferido de novo depois do pull. Um merge/rebase inacabado no clone (feito à mão) bloqueia o pull como conflito, sem mexer em nada. Sem upstream, offline ou com conflito, a leitura **nunca falha**: devolve o conteúdo local e `sync.warning` = `not synced: <motivo>; content may be stale` (conflito: o rebase é abortado e o clone volta exatamente ao estado anterior, inclusive as alterações não commitadas; nada se perde). Toda resposta de notas traz `sync` (`pulled`, `at`, `behind`, `ahead`, `warning`). Na escrita, conflito com o remoto recusa a escrita (409) e deixa o arquivo intacto |
| `MCPFM_NOTES_API_URL` | (vazio: usa `MCPFM_API_URL`) | **Só no servidor MCP.** URL (`http(s)://host:porta`, sem caminho, validada como `MCPFM_API_URL`) de uma API que guarda as notas; quando definida, `list/read/write_career_note`, `career_notes_status` e `career_notes_sync` falam com ela em vez da API do jogo. Assim vários MCPs (o do PC e o do Steam Deck, por exemplo) leem e escrevem a **mesma memória**. O padrão de `save`/`season` continua vindo da API do **jogo** (`/status` de `MCPFM_API_URL`); com o jogo inacessível, passe `save` e `season` |

**Sincronização (`career_notes_status`, `career_notes_sync`).** `career_notes_status` (somente leitura, aparece também no modo HTTP read-only) faz `git fetch` e mostra branch, upstream, commits à frente (`ahead`, a empurrar) e atrás (`behind`) e arquivos não commitados. `career_notes_sync` com `action`: `pull` (`git pull --rebase --autostash`; em conflito o rebase é abortado, nada se perde e a resposta lista os arquivos), `push` (`git push`; a falha volta como relatório com o motivo) ou `status`; `dryRun=true` só lê o status. API: `GET /api/v1/career-notes/sync`, `POST .../sync/pull`, `POST .../sync/push`. São duas ferramentas porque o filtro `MCPFM_READONLY` esconde tudo que não é `ReadOnly` e o status deve continuar disponível; `pull`/`push` mudam as notas e exigem `MCPFM_NOTES_WRITE=true`.

**Notas centralizadas (k3s).** A imagem da API traz `git` e `openssh-client` e roda como o usuário não-root `app` (UID 1654) das imagens .NET. Monte um volume com um clone do repositório de notas em `MCPFM_NOTES_PATH` (dono = usuário do contêiner) e um Secret com a deploy key (escrita só nesse repositório) e o `known_hosts`, apontados por `MCPFM_NOTES_GIT_SSH_COMMAND`; exemplo completo, sem segredos, em [`deploy/k8s/notes-example.yaml`](deploy/k8s/notes-example.yaml). A NetworkPolicy não muda (a API só recebe dos pods do MCP; precisa de saída SSH para o host do git). Defina `GIT_AUTHOR_NAME/EMAIL` e `GIT_COMMITTER_NAME/EMAIL` no contêiner: o git precisa de identidade para commitar e refazer commits no rebase.

Para registrar já com a pasta: `.\scripts\publish.ps1 -Register -NotesPath "C:\Program Files (x86)\Steam\steamapps\common\Football Manager 27\Save"` (ou `-NotesPath` no `install.ps1`). Num registro manual: `claude mcp add --scope user football-manager -e MCPFM_NOTES_PATH="..." -e MCPFM_API_AUTOSTART=true -- <McpServer.exe>`; acrescente `-e MCPFM_NOTES_GIT=true` (e `-e MCPFM_NOTES_GIT_PUSH=true`) para versionar. Limites: arquivo de até 256 KB; nomes simples (sem `/`, `\`, `..`, caminho absoluto ou ponto no início); links simbólicos e junções são recusados.

**Notas e atributos numéricos (`numericRatings`).** Por padrão a API continua devolvendo notas e atributos como o jogo os escreve, em texto: `"12"` quando exato, `"11-14"` quando o conhecimento do olheiro é parcial e `null` quando o jogo mascara o valor. Qualquer requisição à API aceita `numericRatings=true` (só esse valor liga; qualquer outro mantém o texto) e passa a devolver:

| O jogo mostra | Padrão (texto) | `numericRatings=true` |
|---|---|---|
| valor exato | `"12"` | `12` |
| faixa (conhecimento parcial) | `"11-14"` | `{"min": 11, "max": 14}` |
| mascarado | `null` (ou ausente) | `null` (ou ausente) |

Decisões de desenho: (1) não existe um "valor geral" para uma faixa: o campo é a própria faixa, para o cliente nunca confundir um ponto com um intervalo; (2) o campo é `número | {min, max}`, e não `{min, max}` sempre, porque a maioria dos valores é exata e `12` custa uns 2 bytes contra uns 20 de `{"min":12,"max":12}` (um elenco com atributos tem ~40 valores por jogador); o esquema fica simples: `type: ["integer", "object"]` (mais `null` onde o valor pode ser mascarado), com `min` e `max` inteiros; (3) mascarado segue o contrato atual: `null` dentro dos mapas de atributos e campo ausente nos demais (`WhenWritingNull`). O flag vale para tudo que carrega nota: atributos de `get_squad`, `get_team` e `get_scouted_players` (inclusive em `get_competition_stats`), `abilityStars`/`potentialStars`, `minAbilityStars`/`minPotentialStars` do foco de recrutamento, as notas de papel de `get_tactics` e `get_role_fit`, a efetividade por posição do onze e os escores de efetividade tática. As notas de olheiro em texto livre (`report.ability`, `report.potential`) e os pontos de nível 0-100 já inteiros não mudam.

O servidor MCP liga `numericRatings=true` em todas as chamadas (`NumericRatingsHandler`) e o esquema de saída do `get_squad` descreve a forma numérica; as descrições das ferramentas só dizem que uma faixa `{min, max}` significa olheiro com conhecimento incompleto. Outros clientes da API (curl, Swagger) continuam recebendo o texto, byte a byte como antes.

## Segurança

- **`get_game_status` diz se a IA deve mexer.** As instruções dela mandam chamá-lo no início da conversa e antes de
  qualquer alteração: `writes.allowed: false` (partida ao vivo, jogo processando, jogo fechado, sem save, ou outra
  requisição em andamento no jogo) significa não propor alterações, e `compatibility.writesTested: false` (hoje, a 27.1.1.2511875; a 27.2.0.2531741 e a 27.2.1.2536568 já têm as alterações testadas) significa avisar você antes. A lista de
  versões testadas embutida fica em `KnownGameVersions` (`src/FootballManager/FootballManager.Application/Status`) e deve ser
  atualizada junto com as notas de teste deste README; você também pode marcar a sua versão como testada sem recompilar
  (veja `KnownGameVersions` em [Configuração](#configuração)). Se `plugin.reachable` vier `null`, o jogo estava ocupado com
  outra requisição e não foi consultado: a IA deve chamar de novo em instantes.
- **Item que o jogo não tem é 422, não 503.** Se o jogo responde 400 a uma leitura com os textos fixos do plugin para
  um seletor que não casa (`No item of '...'`, `'...' is empty: nothing has ...`, índice fora da lista), o jogo está no
  ar: a API responde 422 "The game doesn't have the item asked for." com o seletor e o motivo, avisando para tentar de
  novo quando o jogo estiver ocioso se ele estiver processando. Qualquer outro 400 de leitura (seletor malformado, sem
  propriedades, tipo desconhecido, raiz `No root binding named`, ambígua entre "não aberta" e "renomeada num patch") é uma
  consulta que o jogo não entende (bug do MCPFM ou versão nova do jogo): 422 "The game didn't understand what MCPFM
  asked.", também sem 503. O 503 fica para jogo fechado, ocupado ou sem resposta. Escritas não mudam: um 400 numa escrita
  continua sendo a recusa do jogo (nada foi gravado) e o `planToken` continua valendo só para o que foi aplicado.
- **Leituras com o jogo processando falham de forma clara.** Se o jogo está em `Processing` (ou salvando), uma leitura
  que vem sem o nome dos jogadores (mesmo com o id) ou que não chega a tempo vira um erro 503 dizendo que o jogo está
  ocupado e que é para tentar de novo quando ele voltar a `CanContinue`, em vez de devolver jogadores em branco ou um
  erro 500. O estado do jogo só é consultado quando a leitura falha ou vem estranha, nunca numa leitura normal. Com o
  jogo ocioso, um jogador sem nome mas com id continua na resposta como "player {id}", com um aviso; linhas sem nome
  nem id ficam de fora, também com aviso; e se metade ou mais da lista vem assim, a leitura falha.
- **Os números que o MCPFM manda ao jogo são conferidos pelo nome.** Os ids das ações do menu de um jogador
  (observar, lista de interesse, período de testes), o evento nativo `EventFmxDoAction`, os ids dos campos `Date` e
  `IndividualTrainingType` (treino) e os nomes dos eventos e propriedades das escritas de treino são procurados pelo
  nome no jogo (`/enums` e `/ids` do plugin). O resultado vale enquanto a versão do jogo e a do plugin forem as
  mesmas, e é refeito quando mudam ou quando o jogo fecha; se o plugin não tem `/ids` (ou só uma das duas consultas
  respondeu), o resultado só é reaproveitado por 5 minutos. `GET /api/v1/compatibility` consulta o jogo de novo a cada
  chamada e atualiza o que a API guardou. Se o jogo numera um id diferente do que está no código, vale o número do
  jogo e a API registra um aviso no log (`Different`); se o plugin não responde, vale o número do código, sem
  verificação (`NotChecked`). Se o jogo responde e **não tem** o nome (`NotFound`, inclusive um nome que dois ids
  compartilham), as alterações que dependem dele (menu do jogador e treino) são recusadas com 422, pedindo para rodar
  o relatório: o número do código não é confiável. A simulação (`apply: false`) faz a mesma conferência e também falha
  com 422, em vez de prometer um plano que a aplicação recusaria. O resumo aparece em `compatibility.ids` do `get_game_status`
  (`ok`, `divergent` ou `unverified`, com `compatibility.idProblems` e um aviso; consultado em até 5 segundos, como as
  outras leituras do status) e o detalhe, id por id, em `GET /api/v1/compatibility` (somente leitura). Ids que o jogo
  não nomeia (ids das estatísticas de competição, `DragDropExtraData3`, `Holidays`, o evento `1001` do calendário de
  treino e as contagens de instruções) aparecem como `Unverifiable`. O endpoint `/ids` precisa do plugin atualizado.
- **Leituras não alteram o seu jogo.** Duas pequenas exceções: o `search_database` digita o texto na caixa de busca do
  jogo (o `get_player_history` pode redigitar essa consulta ao procurar um jogador), e o `get_team` torna por um instante o time que ele lê o time atual do jogo, e depois volta para o seu. A API
  atende uma requisição por vez, então nada mais lê ou escreve enquanto outro time é o atual. Se a volta falhar, a
  próxima requisição que usa o seu time tenta de novo antes de ler ou alterar e, se não conseguir, recusa sem tocar no
  jogo.
- **Toda alteração é primeiro uma simulação.** As ferramentas que alteram algo (`set_tactic`, `run_player_search`,
  `create_recruitment_focus`, `remove_recruitment_focus`, `scout_player`, `scout_team`, `shortlist_player`, `shortlist_players`,
  `create_shortlist`, `offer_trials`, `end_trials`, `set_training`, `reply_to_message`, `continue_game`) apenas verificam e descrevem a alteração, a menos
  que sejam chamadas com `apply: true`. As descrições delas instruem a IA a pedir a sua confirmação antes de aplicar.
- **Aplicar exige o `planToken` da simulação mostrada.** Toda simulação (`apply` ausente) de uma ferramenta de escrita
  devolve um `planToken` (e `planTokenExpiresAt`) quando há algo a aplicar, e `apply: true` só vale com esse token e os
  mesmos argumentos. É a API que confere, por isso vale igual para o Claude Code e o Claude Desktop, cada um com o seu
  processo MCP. O token é assinado (HMAC-SHA256) com uma chave gerada quando a API inicia e cobre: a ferramenta, o
  pedido normalizado (argumentos e ids da rota, com chaves em ordem e sem campos nulos; `apply`, `planToken` e
  `expectedPlayers` ficam de fora) e o estado do jogo na hora da simulação: a **carreira carregada** (nome do save, se é o save de investigação, e o
  time) e a **data do jogo** em todas as ferramentas,
  mais um retrato da **tática em edição** (slot ativo, estilo, mentalidade, instruções, formações, escalação, banco e
  elenco) no `set_tactic` e do **treino** (agenda das sessões e o treino individual de cada jogador, sem notas nem
  carga; a intensidade automática também fica de fora, porque o jogo a recalcula) no `set_training`. As instruções
  individuais de cada jogador do `set_tactic` não entram no retrato. O token vale 10 minutos (`PlanTokens__TtlMinutes`), uma única vez, e morre quando a API
  reinicia. Sem token a API responde 400 (`planToken`: rode a simulação primeiro); com o pedido ou o estado diferente,
  token vencido, já usado ou de outra ferramenta, responde 409 com o motivo e nada é escrito (o token não é gasto num
  pedido ou estado diferente: o plano mostrado ainda pode ser aplicado se tudo voltar a ser igual). O 409 **não
  devolve o plano novo**: refazer a simulação dentro do erro entregaria à IA um plano e um token que o usuário nunca
  viu, e ela poderia aplicá-lo na hora; a IA precisa rodar a simulação de novo e mostrar o plano novo a você. O token
  é gasto no começo do apply, antes da escrita: se o apply falhar ou for cancelado no meio, reusar o token dá 409 ("já
  usado, mesmo que tenha falhado ou sido cancelado"), e o caminho é conferir o jogo e simular de novo. O token prova que o que foi aplicado é o que foi
  mostrado; **não é o seu consentimento**, que continua sendo só seu. Ele complementa a data da escrita
  (`expectDate`, abaixo) e substitui o `expectedPlayers` do `scout_team`, `offer_trials` e `end_trials`: a contagem e
  uma impressão dos jogadores planejados e da ação planejada para cada um (oferecer teste, retirar a oferta, encerrar o
  teste, mandar observar), tirados da simulação, viajam no token. Quem vale é o token: um
  `expectedPlayers` enviado que difira da contagem do token dá 409 (antes de gastá-lo), e se os jogadores que o jogo
  planeja no apply, ou a ação para algum deles, não forem os da simulação, nada é enviado e a resposta é 409 (vale também para `shortlist_players`). `scout_player`, `shortlist_player`,
  `create_shortlist`, `create_recruitment_focus`, `remove_recruitment_focus` e `run_player_search` dependem só da data
  mais o pedido (o alvo está fixo no pedido, e os serviços já pulam o que está feito). Para voltar ao comportamento
  anterior (aplicar sem token, só com `expectedPlayers` nas três ferramentas acima), use `PlanTokens__Required=false`;
  um token enviado continua sendo conferido.
- **As ferramentas declaram o que fazem ao cliente.** Cada ferramenta leva anotações MCP, então um cliente pode liberar
  sozinho as leituras e pedir a sua confirmação nas alterações. São *dicas*: o cliente pode ignorá-las, então elas não
  substituem a regra de confirmar antes de `apply: true`. A anotação vale para a ferramenta inteira, não para cada
  chamada, e por isso descreve o pior caso: toda ferramenta com `apply` é marcada como não somente leitura, mesmo que
  a chamada padrão seja uma simulação. Por isso um cliente que segue as dicas pode pedir confirmação também na
  simulação: simular e aplicar são duas confirmações, de propósito, por segurança. Todas têm `openWorldHint: false`
  (o domínio é o seu save local).

  | Ferramentas | Somente leitura | Destrutiva | Idempotente | Motivo |
  |---|---|---|---|---|
  | `get_*` (22, com `get_function_scores`, `get_team`, `get_player_percentiles`, `get_player_history`, `get_transfer_status`, `get_squad_cost_benefit` e `find_replacements`) e `search_database` | sim | | | Não alteram o save. `get_team`, `get_player_history` e `search_database` mexem só em estado de tela, como descrito acima |
  | `set_tactic`, `set_training` | não | sim | sim | Sobrescrevem o slot, o XI e as sessões; repetir leva ao mesmo estado |
  | `run_player_search` | não | sim | sim | Substitui os filtros da sua busca |
  | `remove_recruitment_focus`, `end_trials` | não | sim | sim | Removem um foco; dispensam jogadores em teste |
  | `set_set_pieces` | não | sim | não | Cobradores e jogadas ensaiadas: repetir a mesma chamada reaplica o plano (a posição que o jogo dá a uma posição arrastada, por exemplo, é dele), então não é idempotente |
| `set_transfer_status` | não | sim | sim | Muda a situação de transferência/empréstimo (repetir leva ao mesmo estado; listar convida propostas, e o jogo pode gerar notícias e efeitos de moral). Para desfazer, use `NotSet` |
  | `shortlist_player`, `shortlist_players` | não | sim | sim | `shortlist_player` também retira jogadores da lista (`remove`); jogadores que já estão na lista são pulados |
  | `scout_player`, `scout_team` | não | sim | não | Gastam orçamento de observação, sem volta; repetir gasta de novo |
  | `reply_to_message` | não | sim | não | A resposta pode ter consequências que o jogo não desfaz (promessas, falas à imprensa); responder de novo muda ou repete o efeito |
  | `continue_game` | não | sim | não | Avançar o jogo não tem desfazer (só recarregando o save, e o autosave pode ter sobrescrito o anterior); repetir avança mais |
  | `create_recruitment_focus`, `create_shortlist`, `offer_trials` | não | não | não | Acrescentam ao save (o `offer_trials` pode colocar o jogador no elenco na hora). Repetir falha por nome repetido ou pula quem já recebeu oferta. Ficam como não idempotentes por cautela |

- **A observação mostra o custo antes.** A observação não tem preço antecipado: ela custa viagens e despesas conforme o
  olheiro trabalha. As simulações de `scout_player` e `scout_team` mostram o orçamento de observação da temporada
  (gasto e restante) e a mensagem de confirmação do próprio jogo, e os avisos do jogo bloqueiam a alteração.
  `scout_team`, `offer_trials` e `end_trials` só aplicam com o número de jogadores da simulação (agora levado pelo
  `planToken`): se o plano mudou desde então, nada é enviado.
- **Sem alterações enquanto o jogo processa, salva ou está no fluxo de partida.** O plugin só aceita uma alteração com o
  jogo parado numa tela da carreira: lê o estado do botão Continuar e libera só uma lista de estados seguros
  (`CanContinue`, `NeedAction`, `NextUnreadMessage`, `Messages`, `Tactics`, `TeamNews`, `SubmitTeam`, `SquadNumbers`,
  `PenaltyTakers`, `Training`, `Fixtures`, `Results`, `CompetitionHub`, `CompetitionOverview`, `TransferHub`, `DataHub`,
  `NewsForYou`, `NewsAggregator`, `AroundTheWorld`, `ManagerVacancies`, `YouthSetup`; a lista (o `Portal` fica de fora até ser visto no jogo) está em
  `WriteRules.cs`). Qualquer outro estado é recusado, com o nome dele na mensagem: `Processing`, `Saving`, `TeamTalk`,
  `MatchLoading`, `WarmUp`, `Match` e o resto do fluxo de partida, e também estados que um patch do jogo venha a criar.
  O pré-jogo (`Tactics`, `SubmitTeam`) continua liberado para você ajustar a tática; a partida em si é recusada por
  outra checagem (a partida ao vivo), mantida. Sem save aberto ou com o jogo ainda carregando, a recusa diz isso, em vez
  de um erro; e se o plugin não souber o estado ou se há partida, recusa também. Em alterações longas (`set_tactic`,
  `set_training`, trials), a API lê a data do jogo antes do primeiro passo e a envia (`expectDate`) em cada escrita: se
  você clicar em Continuar no meio e a data mudar, o plugin recusa o resto, que aparece como `Skipped`/falha no
  relatório, sem apagar o que já foi feito. A checagem também é repetida logo antes da escrita, na thread principal do jogo (o plugin mantém o estado do Continuar, a partida ao vivo (`IsDuringMatch` do jogo e/ou `IsLiveMatch` da próxima partida) e a data vinculados durante a operação e confere os últimos valores que o jogo enviou): isso reduz a janela entre a checagem e a escrita para o atraso de atualização desses vínculos (alguns quadros), mas não a elimina por completo. Só vale com o plugin recompilado (a mesma versão 0.14.0; com o plugin antigo tudo segue funcionando, apenas com a janela maior de antes). A partida ao vivo vale se qualquer um dos dois sinais for verdadeiro: no FM 27.1.1 o `IsLiveMatch` da próxima partida ficava falso durante a partida (estado `MatchLoading`), enquanto `IsDuringMatch` do jogo acerta; sem nenhum verdadeiro, um sinal sem resposta recusa a escrita. O `IsDuringMatch` foi capturado ao vivo (um dia de jogo inteiro): falso nos estados ociosos e verdadeiro durante a partida toda, inclusive em `CanContinue` no apito inicial, mas a leitura é lenta (em geral 110-170 ms, com picos de 665-978 ms nas transições; 978 ms justamente no apito inicial). O plugin espera por ele até 2000 ms; sem resposta e com o `IsLiveMatch` da próxima partida respondendo falso (null respondido conta como falso), só os estados ociosos vistos nos logs (`Messages`, `Fixtures` e `Results`, e `CanContinue` apenas quando não há próxima partida) liberam escrita e todo o resto (inclusive `Tactics`, `SubmitTeam` e `CanContinue` com partida pela frente, que pode ser o dia do jogo) é recusado, com um aviso no log e `duringMatchAnswered=false` no `/write-check`. Com partida ao vivo, `flow.matchPeriod` (`FirstHalf`, `HalfTime`, `SecondHalf`) e `flow.matchTime` aparecem no `get_game_status` quando o jogo os informa. O `get_game_status` (`writes.allowed`) repete o veredito do plugin, lido do
  endpoint `GET /write-check` (somente leitura), então há uma única regra. Um plugin antigo, sem esse endpoint, faz as
  alterações serem recusadas, com a mensagem de que o plugin é anterior à API (versão 0.14.0 ou mais nova é necessária): recompile o plugin e feche e abra o jogo de novo. Isso vale também para `search_database` e `run_player_search`, que digitam no jogo por `/set` e `/native` e passam pelo mesmo guard.
- **Páginas da web não conseguem alterar o seu jogo.** O plugin só aceita uma alteração como POST com um cabeçalho
  próprio, que uma página aberta no seu navegador não consegue enviar a ele. A API, que fica entre o navegador e o
  plugin, tem as próprias travas: só responde a requisições endereçadas a `localhost`, `127.0.0.1` ou `[::1]` (uma
  página que aponta o próprio domínio para esta máquina, o "DNS rebinding", chega com outro `Host` e recebe 400), e só
  aceita alterações (qualquer método além de GET, HEAD e OPTIONS) que tragam o cabeçalho `X-MCPFM-Client: mcp`, que o servidor MCP sempre envia e uma página
  de outra origem não consegue enviar (sem ele, 403). A API e o Seq só escutam nesta máquina. Quem chama a API por
  script precisa mandar esse cabeçalho nas alterações, e quem a acessa por outro nome (IP da rede, nome da máquina)
  precisa listá-lo em `AllowedHosts`.
- **Os seus saves ficam intocados, com uma exceção: `continue_game`.** Nenhuma ferramenta salva o jogo ou abre ou fecha
  um save. A única que avança o jogo é o `continue_game`, só com `apply` e o `planToken` da simulação, e **avançar não
  tem desfazer** além de recarregar um save (e o autosave semanal pode já ter sobrescrito o anterior): faça um backup ou
  use uma cópia do save. Ele só aperta Continuar em estados parados e conhecidos (`CanContinue`, `Messages`,
  `NextUnreadMessage`, `Fixtures`, `Results`), para antes de uma mensagem nova, de uma que exige resposta, de um estado
  desconhecido e do dia de jogo, e **nunca entra em partida** (preleção, escalação e a partida em si ficam
  com você). Ele não repete um clique que não mostrou efeito. O plugin mantém a sua própria trava: o `/continue` do
  plugin continua passando pelo `WriteGuard` (lista de estados seguros, sem partida ao vivo, com save). O plugin
  também tem `/load` e `/quit`, que abrem e fecham
  um save escolhido por você, uma cópia para uma IA fazer experimentos sozinha (veja [Configuração](#configuração)).
  Nenhum dos dois é exposto como ferramenta, e cada um exige `confirm=true`. O `/load` também exige `supervised=true`: só
  use com alguém acompanhando o jogo. Na 27.0.1 ele já abriu o save mais recente em vez da cópia; o `/session` então
  avisa, e quem estiver acompanhando fecha ou joga esse save.
- **O `/continue` do plugin nunca entra na partida.** Além da checagem geral das escritas (que deixa as edições de
  pré-jogo passarem), o `/continue` recusa os estados de pré-jogo (`Tactics`, `TeamNews`, `SubmitTeam`, `SquadNumbers`,
  `PenaltyTakers`, onde o próximo clique já inicia a partida), qualquer estado de partida e o dia de jogo do seu time
  (a data atual do jogo igual à de `Team.NextFixture.FixtureDate`). Se a data atual ou a da próxima partida não
  responder, recusa; sem próxima partida (referência nula) não é dia de jogo. Aceita ainda `expectState=<estado>`:
  se o estado do botão for outro, recusa com uma mensagem própria. O `expectDate` e a conferência logo antes do clique
  continuam valendo. O dia de jogo vale para o time atual (`Team`) e também para o próprio time (`Club.MainTeam`), que não depende do contexto: qualquer um dos dois com a data de hoje (ou já passada) recusa. Se `Club.MainTeam.NextFixture` nunca responder (técnico sem clube ou só de seleção), todo `/continue` é recusado (fail-fechado). Com `dryRun=true` nada é apertado e a resposta traz `wouldRefuse` (o motivo, ou nulo). As demais escritas (`set_tactic` etc.) não mudam: o pré-jogo segue permitido para elas.
- **Dados ocultos só se pedir.** Os atributos ocultos e a habilidade atual/potencial só são lidos quando solicitados
  (`includeHidden`), e o jogo os mascara, a menos que você tenha o In-Game Editor.

## Uso remoto (HTTP)

Por padrão o servidor MCP fala por stdio (o cliente o inicia na mesma máquina). Com `MCPFM_TRANSPORT=http` ele sobe como
servidor HTTP (Streamable HTTP, sem sessão) em `/mcp`, para rodar a API e o MCP num servidor sempre ligado (por exemplo
num k3s) e usá-los de qualquer aparelho do Tailnet, com `tailscale serve` na frente.

| Variável | Padrão | O que faz |
|---|---|---|
| `MCPFM_TRANSPORT` | `stdio` | `stdio` ou `http`. Outro valor impede o servidor de iniciar |
| `MCPFM_HTTP_TOKEN` | (obrigatório no modo HTTP) | O token Bearer, com pelo menos 32 caracteres. Sem ele o servidor **se recusa a iniciar** (código de saída 1). Gere com `openssl rand -base64 36` |
| `MCPFM_HTTP_URLS` | `http://127.0.0.1:5130` | Onde escutar; vários separados por `;`. Em contêiner use `http://0.0.0.0:5130` |
| `MCPFM_READONLY` | `true` no HTTP, `false` no stdio | `true` registra **somente** as ferramentas marcadas como somente leitura; as demais (inclusive as que só simulam com `dryRun`, como `write_career_note`, `set_tactic`, `continue_game`) não aparecem na lista nem podem ser chamadas. Vale também no stdio |
| `MCPFM_API_URL` | `http://localhost:5120` | A API que o MCP usa (em contêiner: `http://mcpfm-api:8080`) |

Todo pedido, menos `GET /health`, precisa de `Authorization: Bearer <token>` (comparação em tempo constante); sem ele a
resposta é 401. `/health` responde só `ok`, sem token, para as sondas do orquestrador.

Registro no Claude Code (a URL é a do `tailscale serve`):

```
claude mcp add --transport http mcpfm https://<host>.ts.net/mcp --header "Authorization: Bearer <token>"
```

Localmente, sem contêiner: `MCPFM_TRANSPORT=http MCPFM_HTTP_TOKEN=<token> dotnet run --project src/McpServer`.

**Empacotamento.**
- `scripts/publish-linux.ps1` publica o servidor MCP (arquivo único) e a API como linux-x64 autocontidos.
- `src/McpServer/Dockerfile` (e o da API) geram as imagens; a raiz do repositório é o contexto: `docker build -f src/McpServer/Dockerfile -t mcpfm-mcp .`.
- `deploy/k8s/` traz manifestos de exemplo (namespace `mcpfm`; Deployment e Service da API e do MCP, ConfigMap, NetworkPolicy, sondas em `/health`; a sonda da API manda `Host: localhost`, porque o `AllowedHosts` recusa o IP do pod): `kubectl apply -f deploy/k8s/` (crie o Secret antes, com o comando do comentário em `deploy/secret.example.yaml`, que fica fora de `deploy/k8s/` de propósito para o `kubectl apply -f deploy/k8s/` não sobrescrever o token; ajuste `GAME_BRIDGE_URL` para onde o jogo roda).
- A CI (`.github/workflows/ci.yml`, job "Docker images") sempre constrói as duas imagens, sem publicar. A publicação no GHCR é o `.github/workflows/images.yml`: roda depois que a CI passa num push na `main` do repositório `leoferolive` (gatilho `workflow_run`, com o commit testado) e usa o `GITHUB_TOKEN` com `packages: write` só nesse workflow: `ghcr.io/leoferolive/mcpfm-api` e `ghcr.io/leoferolive/mcpfm-mcp`, com as tags `<sha curto de 7 caracteres>`, `sha-<sha curto>` e `latest`. Pull requests (inclusive de forks), tags e o `release.yml` só constroem. Para um pacote privado, o k3s precisa de um `imagePullSecret` do GHCR.

**Segurança.**
- A API não tem autenticação e altera o jogo: deixe-a em ClusterIP/loopback; só o MCP (com token) fica exposto, e só ao Tailnet via `tailscale serve`, nunca a um Ingress público.
- `deploy/k8s/networkpolicy.yaml` nega toda entrada no namespace, menos a API (porta 8080) a partir dos pods do MCP (`app=mcpfm-mcp`) e a porta 5130 do MCP. O k3s aplica NetworkPolicy sem nada a instalar (controlador kube-router embutido); sem um controlador de NetworkPolicy esses objetos não fazem nada. O kube-router aceita o tráfego vindo do próprio nó, então as sondas do kubelet e um `tailscale serve` no nó continuam funcionando; noutro CNI, confira as sondas depois de aplicar. O arquivo traz exemplos comentados para restringir a origem da porta 5130 (Traefik, operador do Tailscale).
- Pendência (junto com o token da ponte, #183): a API aceita escritas de quem manda o cabeçalho fixo `X-MCPFM-Client: mcp`, que protege contra páginas web, não contra outro processo da rede. Trocar por um segredo compartilhado entre MCP e API (por exemplo `MCPFM_API_TOKEN`, no mesmo Secret) fecha isso também fora do Kubernetes.
- Mantenha `MCPFM_READONLY=true` para acesso remoto, a menos que queira mesmo que o aparelho remoto altere o jogo.
- O token vai no Secret (nunca no ConfigMap nem no git) e circula só dentro do HTTPS do Tailnet; troque-o se vazar (reinicie o MCP).
- A ponte do plugin (porta 5121) só é protegida pela [senha](#senha-na-ponte), e em HTTP sem criptografia: não a exponha além do Tailnet.

## Deploy contínuo (k3s)

Regra: **produção só recebe uma release publicada no GitHub** (tag `vX.Y.Z[-sufixo]`, por exemplo `v0.16.0-br.1`). Um
commit da `main` nunca é implantado. O `.github/workflows/deploy.yml` publica no k3s do servidor doméstico, espelhando o
pipeline dos repositórios `nossalista` e `nossagrana` (Tailscale + `KUBECONFIG` em base64 + `kubectl set image`). Ele
**não** aplica manifestos (eles ficam no repositório `homelab`); só troca a imagem.

**Como cortar uma release (e implantar).**
1. Suba `VersionPrefix`/`VersionSuffix` em `Directory.Build.props` (e `Plugin.Version`), faça merge na `main` e espere o CI ficar verde.
2. Crie e envie a tag: `git tag v0.16.0-br.1 && git push origin v0.16.0-br.1`. O `release.yml` roda o CI completo, compila os binários win-x64 e abre uma **release em rascunho**.
3. Anexe o plugin (que não compila no CI) e publique o rascunho: `gh release upload v0.16.0-br.1 <FootballManager.Plugin.dll> --repo leoferolive/FootballManagerMCP && gh release edit v0.16.0-br.1 --draft=false --repo leoferolive/FootballManagerMCP`.
4. Publicar como release estável (ou promover uma pré-release a release) dispara o `release-deploy.yml` (evento `release: released`): confere que a tag é estável (sem alpha/beta/rc/preview) e que o commit está na `main`, publica no GHCR as imagens `ghcr.io/leoferolive/mcpfm-{api,mcp}:v0.16.0-br.1` (e `sha-<sha7>`) e dispara o `deploy.yml` **na `main`** (`gh workflow run deploy.yml --ref main -f tag=<tag>`), que revalida a release e implanta essa tag. Se o environment `production` tiver revisores, o deploy espera a aprovação.

Os pushes na `main` só rodam o `ci.yml` e o `images.yml` (imagens `<sha7>`, `sha-<sha7>` e `latest`, só para teste): nenhum deploy sai deles. Pré-releases (`-alpha|beta|rc|preview`) nunca vão para produção.

**O que o `deploy.yml` faz.**
1. Só roda por `workflow_dispatch` a partir da `main`: disparado pelo `release-deploy.yml` ou manualmente (para reimplantar ou fazer rollback). Nunca roda na ref da tag: assim o arquivo executado com os segredos de produção é sempre o da `main` protegida, e não uma cópia alterada num commit marcado com tag. Enquanto os segredos não existirem, o job `deploy` falha e a execução aparece vermelha, mas as imagens já foram publicadas.
2. Valida a tag (`vX.Y.Z[-sufixo]`), confere pela API do GitHub que existe uma release **publicada e estável** com ela (rascunho ou pré-release é recusado), que o commit da tag está na `main` e que todos os segredos existem; se faltar algo, falha com mensagem clara.
3. Entra na Tailnet (`tailscale/github-action`) e grava o kubeconfig.
4. `kubectl set image deployment/mcpfm-api mcpfm-api=ghcr.io/leoferolive/mcpfm-api:<tag> -n mcpfm` (e o mesmo para `mcpfm-mcp` e para a instância pública `mcpfm-mcp-public`, que usa a mesma imagem `mcpfm-mcp`, se esses Deployments já existirem), mais as annotations `deploy.mcpfm/tag|sha|build-time|run`.
5. `kubectl rollout status` (até 300 s); se falhar, faz `kubectl rollout undo` e marca o job como falho. Termina com um "Deployment Summary" na página da execução.

A `tailscale/github-action` (de terceiros, recebe a chave) está fixada no SHA do commit da v4.4.0; as ações de terceiros novas devem seguir o mesmo padrão, e o Dependabot/Renovate pode atualizá-lo. O deploy não usa nenhuma ação `actions/*`.

O job usa `environment: production`, `permissions: contents read`, `concurrency` sem cancelamento e só ele lê os segredos.
Em Settings > Environments > `production` exija aprovação de revisores antes de cada deploy e configure **Deployment branches and tags** como *Selected branches and tags* só com a regra de branch `main` (**sem** regra de tag): todo deploy, automático ou manual, roda na `main`. Os segredos `KUBECONFIG` e `TAILSCALE_AUTHKEY` devem existir **só** no environment, nunca como segredos do repositório (esses qualquer ref leria). Recomendado também: em Settings > Rules > Rulesets, um *tag ruleset* para `v*` restringindo criação, atualização e exclusão ao dono (bypass só para o admin), para que só ele crie tags de release.

**Segredos** (Settings > Secrets and variables > Actions; **só** no environment `production`):

| Segredo | O que é |
|---|---|
| `TAILSCALE_AUTHKEY` | Chave de autenticação do Tailscale, *ephemeral*, *reusable* e *pre-approved* (idealmente com tag, por exemplo `tag:ci`, liberada nas ACLs só para a porta 6443 do servidor). Pode reaproveitar a dos outros repositórios, mas o recomendado é uma chave própria (ou um cliente OAuth) *ephemeral*, *pre-approved* e com tag, e uma ACL que permita a essa tag só a porta `6443` do EliteDesk (`"src": ["tag:ci"], "dst": ["tag:server:6443"]`) |
| `KUBECONFIG` | Kubeconfig **em base64** que aponta para `https://100.101.64.60:6443` |

O `Images` continua usando o `GITHUB_TOKEN`; só se o push ao GHCR for negado é que se troca por um `GHCR_PAT` (como no nossalista).

**Kubeconfig com privilégio mínimo.** Os repositórios de referência usam um `KUBECONFIG` do cluster (a chave não é legível, mas o
fluxo deles faz `kubectl apply` de manifestos, o que exige permissões amplas). Como este repositório é público e só troca
imagem, `deploy/ci/ci-deployer.yaml` cria uma ServiceAccount restrita, em duas camadas:
- **RBAC:** `get/list/watch/patch` só nos Deployments `mcpfm-api` e `mcpfm-mcp` (`resourceNames`) e `get/list` em ReplicaSets (o `rollout undo` lê o histórico). Não dá acesso a Secrets, a pods nem a nada fora do namespace `mcpfm`.
- **ValidatingAdmissionPolicy:** só `patch` no Deployment já seria uma escalada (dá para reescrever o pod, montar qualquer Secret, `hostPath`, outra imagem). Por isso, para essa ServiceAccount, a política só aceita mudar `containers[*].image` para `ghcr.io/leoferolive/mcpfm-(api|mcp):vX.Y.Z[-sufixo]` (só tags de release; sha e `latest` são recusados) e as annotations `deploy.mcpfm/*`; todo o resto do Deployment (spec, template, volumes, labels) tem de ficar igual. Exige **k3s v1.30 ou mais novo** (ValidatingAdmissionPolicy GA). Teste antes de confiar: aplique com `validationActions: ["Warn", "Audit"]`, rode um deploy e só então troque para `["Deny"]`; confirme também que um `kubectl patch` com a ServiceAccount mudando o `volumes` é recusado. O `rollout undo` restaura o template antigo e só passa se ele diferir do atual apenas na imagem **e** se a imagem antiga for uma tag de release (voltar para uma revisão com imagem `<sha7>` é recusado). Depois de mudar a política, reaplique-a no cluster: `kubectl apply -f deploy/ci/ci-deployer.yaml`.
- **Por que não Pod Security Admission:** o `restricted`/`baseline` proíbe `hostPort`, que a API usa para escutar só no IP Tailscale do nó; rotular o namespace derrubaria a carga real.

No servidor (EliteDesk), com o repositório clonado:

```bash
kubectl apply -f deploy/ci/ci-deployer.yaml
./scripts/make-ci-kubeconfig.sh | gh secret set KUBECONFIG --repo leoferolive/FootballManagerMCP --env production
gh secret set TAILSCALE_AUTHKEY --repo leoferolive/FootballManagerMCP --env production   # cola a chave quando pedir
```

O script recusa imprimir o segredo num terminal (use pipe ou redirecione para um arquivo e apague depois).

**Rotação e revogação do token.** O token da ServiceAccount não expira. Para rotacionar (ou revogar, se vazar):
`kubectl delete secret mcpfm-deployer-token -n mcpfm`, reaplique `deploy/ci/ci-deployer.yaml` e rode de novo o `make-ci-kubeconfig.sh | gh secret set KUBECONFIG ...`. Um runner hospedado pelo GitHub não consegue pedir um token de curta duração sem já ter uma credencial; a melhoria futura é federação OIDC (tokens do GitHub aceitos pelo apiserver), que exige flags `--kube-apiserver-arg=oidc-*` no k3s (acesso `sudo` ao servidor).

**Rollback.** Escolha uma release anterior, publicada e com imagens no GHCR (releases feitas antes deste fluxo não têm imagem), e rode:

```bash
gh workflow run deploy.yml --repo leoferolive/FootballManagerMCP --ref main -f tag=v0.15.0-br.1
```

O `deploy.yml` valida que a release existe e é estável antes de tocar no cluster. Ou, direto no servidor,
`kubectl rollout undo deployment/mcpfm-api -n mcpfm` (só funciona se a revisão anterior também usou uma tag de release).
A próxima release publicada volta a implantar a versão mais nova.

## Central único (PC + Deck)

Uma única API (por exemplo no k3s do servidor doméstico) pode falar com **vários jogos**, cada um com a sua ponte: o PC
(`pc`) e o Steam Deck (`deck`). A regra é que **só um jogo fica conectado por vez**: um alvo está *conectado* quando o plugin
responde **e** há um save carregado. O alvo ativo é o único conectado; a API sonda todos em paralelo (timeout curto, 1,5 s por
padrão, `InfrastructureSettings__ProbeTimeoutMs`, e por alvo `InfrastructureSettings__Targets__<n>__ProbeTimeoutMs`) e guarda o
resultado por 4 s (ele é descartado quando um pedido ao jogo falha, então a troca de aparelho aparece na hora). O alvo é escolhido
quando o pedido ganha a vez no jogo (um pedido por vez), não antes de esperar.

| Situação | O que acontece |
|---|---|
| Nenhum conectado | Pedidos que precisam do jogo falham com 503 dizendo os alvos tentados e o estado de cada um (fechado, ou aberto sem save) |
| Um conectado | Ele é o ativo: leituras e escritas vão para ele. Fechou um e abriu o outro: a API passa para o novo sozinha |
| Dois conectados | **Conflito.** Escritas são recusadas (`Dois jogos conectados: pc (save X) e deck (save Y) - feche um`); leituras só com alvo explícito. Se os dois abriram o **mesmo save**, o aviso é forte: o Syncthing vai gerar conflito entre as cópias |

Um alvo que estava conectado e deixa de responder no prazo (um jogo processando o Continuar prende a thread principal) continua
contando como conectado por até 60 s, para que o outro aparelho não passe a ser tomado como "o único", e **enquanto um pedido da
própria API roda nele** (um `get_tactics` no Deck passa de um minuto), sem limite. Em `/api/v1/targets` ele aparece com
`busy: true`. Um jogo fechado (conexão recusada) deixa de contar na hora.

A sonda lê `/status` e `/session`, e os dois precisam da thread principal do jogo: no Steam Deck (Proton) eles podem passar de
1,5 s, e então o Deck nunca chega a contar como conectado. Para o Deck use um prazo maior, por exemplo
`InfrastructureSettings__Targets__1__ProbeTimeoutMs=5000`. O custo: com o Deck suspenso (sem responder nem recusar), cada
sonda (no máximo uma a cada 4 s) espera esse prazo antes de responder.

**Configuração** (`InfrastructureSettings:Targets`; vazio = a ponte única de antes, `GameBridgeBaseUrl`/`GameBridgeHostHeader`, chamada `default`, sem nada a mudar):

```
InfrastructureSettings__Targets__0__Name=pc
InfrastructureSettings__Targets__0__BaseUrl=http://100.120.3.5:5121
InfrastructureSettings__Targets__0__HostHeader=localhost:5121
InfrastructureSettings__Targets__0__Token=<senha da ponte do PC>
InfrastructureSettings__Targets__1__Name=deck
InfrastructureSettings__Targets__1__BaseUrl=http://100.69.133.69:5121
InfrastructureSettings__Targets__1__HostHeader=localhost:5121
InfrastructureSettings__Targets__1__Token=<senha da ponte do Deck>
InfrastructureSettings__Targets__1__ProbeTimeoutMs=5000
```

`Token` é opcional e vai no cabeçalho `X-MCPFM-Token` de toda chamada à ponte desse alvo (a ponte com `[Bridge] Token` o exige).
Para a ponte única, o mesmo vale com `InfrastructureSettings__GameBridgeToken`, que também é a senha dos alvos sem `Token` próprio. Os nomes são únicos (sem distinguir maiúsculas).
Nenhuma resposta da API mostra tokens.

**No k3s**, as senhas ficam num Secret (nunca no repositório) e entram no Deployment como variáveis:

```bash
kubectl -n mcpfm create secret generic mcpfm-bridge-tokens \
  --from-literal=PC="$(openssl rand -base64 36)" --from-literal=DECK="$(openssl rand -base64 36)"
```

```yaml
env:
  - { name: InfrastructureSettings__Targets__0__Name, value: pc }
  - { name: InfrastructureSettings__Targets__0__BaseUrl, value: "http://100.120.3.5:5121" }
  - { name: InfrastructureSettings__Targets__0__HostHeader, value: "localhost:5121" }
  - name: InfrastructureSettings__Targets__0__Token
    valueFrom: { secretKeyRef: { name: mcpfm-bridge-tokens, key: PC } }
  - { name: InfrastructureSettings__Targets__1__Name, value: deck }
  - { name: InfrastructureSettings__Targets__1__BaseUrl, value: "http://100.69.133.69:5121" }
  - { name: InfrastructureSettings__Targets__1__HostHeader, value: "localhost:5121" }
  - name: InfrastructureSettings__Targets__1__Token
    valueFrom: { secretKeyRef: { name: mcpfm-bridge-tokens, key: DECK } }
  - { name: InfrastructureSettings__Targets__1__ProbeTimeoutMs, value: "5000" }
```

A mesma senha vai em `[Bridge] Token` do `mcpfm.bridge.cfg` de cada aparelho.

**Escolher o alvo numa leitura.** Com um jogo conectado nem é preciso: vai para ele. Num conflito, a leitura nomeia o alvo pelo
cabeçalho `X-MCPFM-Target: pc` ou por `?target=deck` (nome desconhecido: 400). **Escritas** (qualquer método diferente de
GET/HEAD) nunca aceitam alvo: exigem exatamente um jogo conectado e vão para ele; nomear outro alvo é recusado.

**Ver o estado.** `GET /api/v1/targets` (ferramenta `get_game_targets`) lista cada alvo: `name`, `reachable`, `saveLoaded`,
`saveName`, `gameVersion`, `active` e `conflict`, mais `active`, `conflict`, `sameSave` e `warning` no topo. O `get_game_status`
ganha `target` (`name`: o aparelho lido; `active`; `conflict`; `connected`) e põe o aviso do conflito em `warnings`; sem
`Targets` configurados, `target` não aparece. O estado do time do usuário (a restauração depois de ler outros times) é mantido
por alvo e não vaza de um jogo para o outro.

## Requisitos

- **Windows 10 ou 11**, com o **Football Manager 27 na Steam**. Desenvolvido e testado originalmente na versão
  27.0.0.2493426; na 27.0.1.2494769 o plugin carrega e as ferramentas leem o jogo, mas as alterações ainda não foram
  testadas. Neste fork, testado na **27.1.1.2511875** (Unity 6000.3.18f1): leituras funcionando, alterações ainda não
  testadas; na **27.2.0.2531741**, leituras e alterações (`set_tactic`, `continue_game`) testadas; na **27.2.1.2536568**, leituras e alterações (`set_training`, `set_transfer_status`) testadas.
- **[BepInEx 6](https://builds.bepinex.dev/projects/bepinex_be), build IL2CPP.** Testado com a 6.0.0-be.791 (a
  instalação abaixo aponta para essa build) e, neste fork, com a 6.0.0-be.785. Se você já tem um BepInEx 6 IL2CPP
  funcionando no jogo, não precisa trocá-lo pela be.791.
- **[SDK do .NET 10](https://dotnet.microsoft.com/download/dotnet/10.0).** Ele compila o plugin e roda a API e o
  servidor MCP.
- **[Git](https://git-scm.com/downloads)**, para baixar o código.
- **Um cliente MCP:** [Claude Code](https://docs.claude.com/en/docs/claude-code/overview), Claude Desktop, Codex ou
  outro.
- Opcional: **[Docker Desktop](https://www.docker.com/products/docker-desktop/)**, para rodar a API num contêiner.

## Instalação

Cerca de 20 minutos, a maior parte na primeira abertura do jogo com o BepInEx. Cada passo termina com uma verificação:
se ela falhar, veja [Solução de problemas](#solução-de-problemas) antes de continuar.

> **Vai instalar com a ajuda de uma IA?** Aponte o seu assistente para este README. Cada passo é um comando ou uma
> alteração de arquivo que ele pode fazer por você, e cada verificação é algo que ele pode executar.

### Instalação em um comando

Com o BepInEx já instalado e aberto uma vez no jogo (passos 1 e 2 abaixo), o `scripts\install.ps1` faz o resto:

```powershell
git clone https://github.com/leoferolive/FootballManagerMCP.git C:\Code\MCPFM
cd C:\Code\MCPFM
.\scripts\install.ps1 -WhatIf   # simulação: mostra o que encontrou e o que faria, sem alterar nada
.\scripts\install.ps1           # instala
```

O script, nesta ordem:

1. Confere o SDK do .NET 10 e se existe uma fonte do NuGet habilitada. Sem fonte, a compilação falha com NU1100: ele
   oferece adicionar `nuget.org` (`-Force` aceita sem perguntar).
2. Acha o Football Manager 27: Steam (app 4530370, pelo registro e pelo `libraryfolders.vdf`), depois as pastas
   `Football Manager 27*` das bibliotecas Steam, depois Epic. Use `-GameDir "<pasta com o fm.exe>"` para indicar a pasta.
3. Diagnostica o BepInEx (`winhttp.dll`, `doorstop_config.ini`, `BepInEx\core`, interop gerado e a versão). Qualquer
   build do BepInEx 6 IL2CPP serve, inclusive a be.785. Ele não instala o BepInEx: se faltar algo, diz qual passo
   abaixo seguir e pula só o plugin.
4. Compila o plugin e copia o `FootballManager.Plugin.dll` para `BepInEx\plugins\MCPFM`. **O jogo precisa estar
   fechado**: com o `fm.exe` aberto, o script recusa instalar o plugin (o resto segue). Se a pasta do jogo não for
   gravável pelo seu usuário (como em `Program Files (x86)`), só essa cópia é refeita com permissão de administrador
   (pedido do UAC).
5. Chama o `scripts\publish.ps1`: publica a API e o servidor MCP em `%LOCALAPPDATA%\MCPFM` (`-Destination` muda) e os
   registra no Claude Code e no Claude Desktop.

Opções: `-NoRegister` (não registra nos clientes), `-SkipPlugin`, `-SkipServer`, `-ApiUrl http://localhost:5200`.
`.\scripts\install.ps1 -Uninstall` desfaz: remove a pasta do plugin, os registros e os arquivos publicados (BepInEx,
o SDK e a fonte do NuGet ficam). Ambos aceitam `-WhatIf`. Se o PowerShell bloquear o script, rode
`powershell -ExecutionPolicy Bypass -File .\scripts\install.ps1`. Depois, siga do [passo 5](#5-abrir-o-jogo-e-verificar-o-plugin).
Os passos abaixo são o mesmo processo feito à mão.

O `install.ps1` sai com código 1 se algo ficou pendente (por exemplo, jogo aberto) e lista o que falta. As mensagens do
script são em inglês, como as do `publish.ps1`. Fora do escopo do script, por enquanto: copiar as skills
(passo 8), o trecho de TOML para o Codex, iniciar a API junto com o Windows (#4), instalação por winget e testes Pester
do leitor de `libraryfolders.vdf`.

Os comandos são para o PowerShell. Os exemplos assumem a pasta padrão da Steam,
`C:\Program Files (x86)\Steam\steamapps\common\Football Manager 27`. Para achar a sua: na Steam, clique com o botão
direito em Football Manager 27 > **Gerenciar** > **Ver arquivos locais**.

### 1. Instalar o BepInEx no jogo

Se você já tem um BepInEx 6 IL2CPP funcionando no jogo (por exemplo, a be.785), pule para o passo 2 ou 3.

1. Feche o Football Manager.
2. Baixe o BepInEx 6.0.0-be.791 para IL2CPP, Windows 64 bits:
   [BepInEx-Unity.IL2CPP-win-x64-6.0.0-be.791+b782da4.zip](https://builds.bepinex.dev/projects/bepinex_be/791/BepInEx-Unity.IL2CPP-win-x64-6.0.0-be.791%2Bb782da4.zip)
3. Extraia o zip **na pasta do jogo**, ao lado do `fm.exe`. Não extraia numa subpasta.

**Verificação:** a pasta do jogo agora tem uma pasta `BepInEx`, uma pasta `dotnet`, o `doorstop_config.ini` e o
`winhttp.dll` ao lado do `fm.exe`.

### 2. Abrir o jogo uma vez

1. Abra o Football Manager 27 pela Steam, como de costume.
2. Aguarde. A primeira abertura com o BepInEx leva vários minutos: o BepInEx baixa as bibliotecas base da Unity e gera
   os assemblies de "interop" contra os quais o plugin é compilado. A janela do jogo pode parecer travada enquanto isso.
3. Quando a tela inicial do jogo aparecer, feche o jogo.

**Verificação:** a pasta `BepInEx\interop` dentro da pasta do jogo tem cerca de 180 arquivos `.dll`, entre eles
`FM.UI.dll` e `SI.UI.dll`. O `BepInEx\LogOutput.log` começa com uma linha como `BepInEx 6.0.0-be.791 - fm` (ou a sua
versão, por exemplo `6.0.0-be.785`).

### 3. Baixar o código

```powershell
git clone https://github.com/leoferolive/FootballManagerMCP.git C:\Code\MCPFM
cd C:\Code\MCPFM
```

Qualquer pasta serve; o resto deste guia usa `C:\Code\MCPFM`.

**Verificação:** `dotnet --list-sdks` lista um SDK `10.0`.

### 4. Compilar e instalar o plugin

Com o jogo **fechado**:

```powershell
dotnet build src\Plugin\FootballManager.Plugin
```

A compilação copia o plugin para `BepInEx\plugins\MCPFM\FootballManager.Plugin.dll` na pasta do jogo.

- Se o jogo estiver em outro lugar, informe a pasta dele:
  `dotnet build src\Plugin\FootballManager.Plugin -p:FM27Dir="D:\SteamLibrary\steamapps\common\Football Manager 27"`
- Se a compilação avisar que não conseguiu copiar o arquivo, o jogo ainda está aberto: feche-o e compile de novo.
- Se aparecer acesso negado, abra o PowerShell como administrador e compile de novo.
- Se der o erro NuGet NU1100 ("Não foi possível resolver Microsoft.NETCore.App.Ref (= 6.0.36)"), veja
  [Solução de problemas](#solução-de-problemas).

**Verificação:** `BepInEx\plugins\MCPFM\FootballManager.Plugin.dll` existe na pasta do jogo.

### 5. Abrir o jogo e verificar o plugin

1. Abra o Football Manager 27 e carregue o save da sua carreira.
2. Abra <http://localhost:5121/status> num navegador, ou rode `curl.exe http://localhost:5121/status`.

**Verificação:** a página começa com `bridge: MCPFM Bridge 0.14.0`. Com `?format=json` na URL, ela responde um JSON
com `bridge.version` e `product.version`. O `BepInEx\LogOutput.log` tem uma linha
`Listening on http://localhost:5121/` para cada endereço em que ele escuta: `127.0.0.1` e `::1`, ou `0.0.0.0` e `::1` no Proton com senha.

### 6. Iniciar a API

A API precisa estar rodando sempre que você usar as ferramentas. Escolha uma forma.

**Opção A, com .NET (a mais simples).** Num terminal que você deixa aberto:

```powershell
cd C:\Code\MCPFM
dotnet run --project src\FootballManager\FootballManager.Api
```

**Opção A2, executável publicado (recomendada para uso diário).** O `scripts\publish.ps1` publica a API e o servidor MCP
como executáveis autônomos (não precisam do .NET para rodar) em `%LOCALAPPDATA%\MCPFM`, e cria o `Iniciar-API.cmd`
(porta 5120) ao lado da API:

```powershell
cd C:\Code\MCPFM
.\scripts\publish.ps1            # -WhatIf mostra o que seria feito; -Destination muda a pasta
& "$env:LOCALAPPDATA\MCPFM\Api\Iniciar-API.cmd"
```

Se o PowerShell bloquear o script (política de execução), rode
`powershell -ExecutionPolicy Bypass -File .\scripts\publish.ps1`.

Suba a API pelo `Iniciar-API.cmd`, não pelo `FootballManager.Api.exe` direto: o `.cmd` define a porta 5120 (sem ele a
API sobe na 5000 e o servidor MCP não a encontra). A pasta de trabalho não importa: a API lê o `appsettings.json` da
pasta do executável, então atalhos, tarefas agendadas e o auto-start do MCP podem iniciá-la de qualquer lugar.

**Opção A4, o servidor MCP inicia a API sozinho (opt-in).** Com `MCPFM_API_AUTOSTART=true` no ambiente do servidor MCP,
a primeira chamada de ferramenta com a API parada a inicia e repete a requisição, sem terminal aberto. O
`.\scripts\publish.ps1 -Register` (e o `install.ps1`) já registram o servidor com essa variável; `-NoApiAutostart` a
omite. Como funciona:

- A API roda como **um único processo separado**, nunca dentro do servidor MCP: o bloqueio "uma requisição ao jogo por
  vez" é por processo, e o Claude Code e o Claude Desktop têm um servidor MCP cada. Dois servidores iniciando juntos
  não geram duas APIs (checagem de `/health`, mutex nomeado da sessão `Local\MCPFM.ApiLauncher.<porta>`, checagem de
  novo e só então a inicialização).
- Onde ele procura a API: `MCPFM_API_PATH` (um `FootballManager.Api.exe`, um `.dll`, um `.csproj` ou a pasta do exe);
  senão `..\Api\FootballManager.Api.exe` em relação à pasta do `McpServer.exe` (o layout do `publish.ps1` e dos zips
  da release); senão, rodando do código-fonte, o projeto da API encontrado subindo as pastas (`dotnet run`, que compila
  antes e pode levar até 2 minutos na primeira vez).
- A porta vem de `MCPFM_API_URL` (passada como `--urls`). Só endereços desta máquina (`localhost`, `127.0.0.1`,
  `[::1]`); uma API em outro host nunca é iniciada.
- A API **não herda** o stdin/stdout do servidor MCP (o stdout é o protocolo): sai com a entrada vazia e a saída em
  `%LOCALAPPDATA%\MCPFM\logspi-AAAAMMDD.log`, sem janela. Ela é iniciada com `CREATE_BREAKAWAY_FROM_JOB`, fora do
  job object do cliente, e **continua rodando** quando o cliente fecha (o outro cliente segue usando-a). Se o job não
  permitir o breakaway, ela é iniciada dentro dele e morre junto com o servidor MCP; a próxima chamada a inicia de novo.
  Para parar a API: encerre o processo `FootballManager.Api.exe`.
- No Claude Desktop instalado pela Microsoft Store (MSIX), a escrita de arquivos novos em `%LOCALAPPDATA%` é
  virtualizada: o log da API iniciada por ele fica em `%LOCALAPPDATA%\Packages\Claude_*\LocalCache\Local\MCPFM\logs`.
  O servidor MCP detecta esse contexto e a mensagem de erro cita o caminho provável.
- `dotnet` (para `.dll`, `.csproj` ou o código-fonte) é localizado por caminho completo: `DOTNET_HOST_PATH`, o próprio
  processo, ou entradas absolutas do `PATH` (nunca a pasta atual). Se o job object do cliente não permitir o breakaway,
  o servidor MCP avisa no stderr que a API morrerá junto com ele.
- Se o início falhar (arquivo não encontrado, saiu logo, não respondeu em 30 s), a ferramenta recebe o 503 de sempre
  com o motivo; não há nova tentativa por 20 s.
- No início, o servidor MCP compara a versão da API em execução (cabeçalho `X-MCPFM-Version`) com a sua e avisa no
  stderr se diferirem, por exemplo uma API antiga deixada rodando depois de atualizar.

Rode o script de novo depois de atualizar o código. Ele recria as duas pastas (configurações locais da API vão em
variáveis de ambiente, não no `appsettings.json` publicado) e falha, mantendo a instalação anterior, se algum arquivo
estiver em uso. Antes de publicar de novo, pare a API, feche o Claude Desktop por completo (ícone na bandeja) e feche
as sessões do Claude Code que usam o servidor MCP: elas mantêm o `McpServer.exe` aberto.

**Opção A3, sem compilar nada.** Baixe `MCPFM-Api-win-x64.zip` e `MCPFM-McpServer-win-x64.zip` da página de
[Releases](https://github.com/leoferolive/FootballManagerMCP/releases), extraia e rode o `Iniciar-API.cmd`. Cada zip
traz um `LEIA-ME.txt` com os detalhes. O plugin do jogo continua sendo compilado localmente (passo 4).

**Opção B, com Docker.** Roda em segundo plano e inicia de novo junto com o Docker:

```powershell
cd C:\Code\MCPFM
docker compose up -d --build footballmanager-api
```

`docker compose up -d seq` adiciona o [Seq](https://datalust.co/seq), um visualizador de logs em
<http://localhost:5342>. É opcional. Com a Opção A, para enviar os logs a esse Seq, defina antes de `dotnet run`:
`$env:Seq__ServerUrl = 'http://localhost:5342'`.

**Verificação:** `curl.exe http://localhost:5120/health` responde `Healthy`. Com o seu save carregado,
`curl.exe http://localhost:5120/api/v1/squad` retorna o seu elenco em JSON.

### 7. Conectar o seu cliente de IA

**Atalho (executável publicado):** `.\scripts\publish.ps1 -Register` publica e registra o `McpServer.exe` no Claude Code
(escopo de usuário, via CLI `claude`) e no Claude Desktop (faz backup do `claude_desktop_config.json`, preserva as
outras chaves e atualiza também a cópia do MSIX, se existir). A entrada `football-manager` do Claude Desktop é substituída (um `cwd` ou `type` antigo dela se perde; o `env` é
mantido). Use `-ApiUrl http://localhost:5200` se a API não estiver na
porta 5120. Com o zip da release, registre assim:

```powershell
claude mcp add --scope user football-manager -- C:\MCPFM\McpServer\McpServer.exe
```

Sem o atalho, ou para usar o código-fonte direto:

Compile o servidor MCP uma vez antes, para que o cliente não estoure o tempo limite esperando a primeira compilação:

```powershell
cd C:\Code\MCPFM
dotnet build src\McpServer
```

Depois adicione-o ao seu cliente. O próprio cliente inicia o servidor.

**Claude Code:**

```powershell
claude mcp add --scope user football-manager -- dotnet run --project C:\Code\MCPFM\src\McpServer --no-build
```

O `--no-build` é importante: sem ele, cada início do servidor roda o MSBuild, o que atrasa a conexão e pode colidir com
o Claude Desktop (ou outra sessão) usando o mesmo `bin\Debug`. Por isso, recompile (`dotnet build src\McpServer`)
depois de atualizar o código. O executável publicado (Opção A2/A3 e `-Register`) evita esse problema.

**Claude Desktop:** adicione isto ao `%APPDATA%\Claude\claude_desktop_config.json`:

```json
{
  "mcpServers": {
    "football-manager": {
      "command": "C:\\Program Files\\dotnet\\dotnet.exe",
      "args": ["run", "--project", "C:\\Code\\MCPFM\\src\\McpServer", "--no-build"],
      "env": { "MCPFM_API_URL": "http://localhost:5200" }
    }
  }
}
```

- O bloco `env` é opcional: `MCPFM_API_URL` só é necessário se a API não estiver em `http://localhost:5120` (o exemplo usa a porta 5200).
- Use o caminho completo do `dotnet.exe`: o Claude Desktop nem sempre encontra o `dotnet` pelo PATH. O `--no-build`
  usa a compilação que você acabou de fazer e evita o tempo limite na inicialização; compile de novo
  (`dotnet build src\McpServer`) depois de atualizar o código.
- O Claude Desktop instalado pela Microsoft Store (MSIX) pode ler a configuração de
  `%LOCALAPPDATA%\Packages\Claude_<id>\LocalCache\Roaming\Claude\claude_desktop_config.json` em vez do caminho acima.
  Se o servidor não aparecer, edite esse arquivo.
- Depois de editar, feche o Claude Desktop por completo pelo ícone na bandeja do sistema (fechar a janela não basta) e
  abra de novo.

**Codex:** adicione isto ao `%USERPROFILE%\.codex\config.toml`:

```toml
[mcp_servers.football-manager]
command = "dotnet"
args = ["run", "--project", "C:\\Code\\MCPFM\\src\\McpServer", "--no-build"]
```

**Outros clientes:** registre um servidor stdio com o comando `dotnet` e os argumentos
`run --project C:\Code\MCPFM\src\McpServer --no-build` (ou o `McpServer.exe` publicado).

Algumas alterações demoram: gravar uma tática inteira pode levar um ou dois minutos. Se o seu cliente limita quanto
tempo uma chamada de ferramenta pode durar, permita pelo menos três minutos.

**Verificação:** o seu cliente lista o servidor `football-manager` com as ferramentas dele (no Claude Code, rode
`/mcp`). Com o jogo aberto e o plugin carregado, peça à IA para chamar `get_game_status` (ou abra
`http://localhost:5120/api/v1/status`): `plugin.reachable` deve vir `true`, e `save.loaded` também com a carreira
aberta. Com o jogo fechado, a mesma chamada responde 200 com `plugin.reachable: false` e um aviso.

### 8. Opcional: instalar as skills

No Claude Code, copie as skills para a sua pasta pessoal de skills:

```powershell
Copy-Item -Recurse C:\Code\MCPFM\skills\fm-tactical-analysis $HOME\.claude\skills\
Copy-Item -Recurse C:\Code\MCPFM\skills\fm-moneyball-recruitment $HOME\.claude\skills\
```

**Verificação:** numa nova sessão do Claude Code, pedir "analise as minhas táticas" faz o Claude usar a skill
`fm-tactical-analysis`, e pedir "ache um volante até 25 anos que ganhe muitas posses, pelos números" usa a
`fm-moneyball-recruitment`.

### 9. Primeira conversa

Com o jogo aberto, o seu save carregado e a API iniciada, peça ao seu assistente:

- "Mostre o meu elenco."
- "Qual dos meus slots de tática combina melhor com este elenco?"
- "Observe o meu próximo adversário."

## Atualização

**Depois de baixar código novo (`git pull`):**

**Atalho:** com o jogo fechado, rode `.\scripts\install.ps1` de novo. Ele recompila o plugin, republica a API e o servidor
MCP e refaz o registro nos clientes (pare a API e feche o Claude Desktop e as sessões do Claude Code antes, como abaixo).
Ainda precisa de passo manual: reconectar o servidor MCP no cliente (`/mcp`).

1. Feche o jogo e compile o plugin de novo (passo 4).
2. Reinicie a API: pare e rode o `dotnet run` de novo, ou rode de novo `docker compose up -d --build footballmanager-api`.
   Com a Opção A2, pare a API, feche o Claude Desktop (bandeja) e as sessões do Claude Code e rode
   `.\scripts\publish.ps1` de novo (republica API e servidor MCP); com a A3, baixe os zips da nova release.
3. Reconecte o servidor MCP no seu cliente (no Claude Code: `/mcp`, depois reconecte o `football-manager`). Se você usa
   `--no-build`, rode `dotnet build src\McpServer` antes.

**Depois de uma atualização do jogo:** o BepInEx gera de novo os assemblies de interop na próxima abertura, o que leva
alguns minutos outra vez. Depois feche o jogo e compile o plugin de novo (passo 4). Uma atualização do jogo pode mudar
o que o jogo expõe, então algumas ferramentas podem parar de funcionar até o MCPFM ser atualizado. **Primeiro passo
depois de cada atualização do jogo:** abra `http://localhost:5120/api/v1/compatibility` (ou chame `get_game_status`)
e confira que `ids.summary` é `ok` e que a versão do jogo está em `testedVersions`, antes de qualquer alteração.

## Configuração

**O plugin** grava as configurações dele em `BepInEx\config\mcpfm.bridge.cfg`, na pasta do jogo, na primeira
abertura:

| Configuração | Padrão | O que é |
|---|---|---|
| `[Bridge] Port` | `5121` | A porta pela qual a API conversa com o jogo: só em localhost, exceto no Wine/Proton com senha, onde fica aberta na rede (veja [Senha na ponte](#senha-na-ponte)) |
| `[Bridge] Token` | _(vazio)_ | Senha que toda requisição deve mandar no cabeçalho `X-MCPFM-Token` (veja [Senha na ponte](#senha-na-ponte)) |
| `[Session] InvestigationSave` | `MCPFM investigation` | O único save que o endpoint `/load` do plugin abre e o `/quit` fecha: uma cópia de uma carreira na sua pasta de jogos salvos, com o nome sem `.fm`, para uma IA fazer experimentos sozinha. Os seus outros saves nunca são abertos nem fechados |

**A API** lê `src\FootballManager\FootballManager.Api\appsettings.json` (com `dotnet run`, a cópia em `bin\`; reinicie
o `dotnet run` depois de editar; um arquivo apagado do fonte continua em `bin\` até `dotnet clean`), ou variáveis de
ambiente:

| Configuração | Padrão | O que é |
|---|---|---|
| `InfrastructureSettings__GameBridgeBaseUrl` | `http://localhost:5121` | Onde o plugin responde. Mude a porta aqui se você mudou a do plugin |
| `InfrastructureSettings__GameBridgeToken` | _(vazio)_ | A senha da ponte (`[Bridge] Token` do plugin), enviada no cabeçalho `X-MCPFM-Token`; vale também para os alvos sem `Token` próprio. Veja [Senha na ponte](#senha-na-ponte) |
| `InfrastructureSettings__Targets__<n>__Name/BaseUrl/HostHeader/Token` | vazio | Vários jogos (PC + Deck), só um conectado por vez; veja [Central único (PC + Deck)](#central-único-pc--deck). Vazio mantém a ponte única acima |
| `InfrastructureSettings__ProbeTimeoutMs` | `1500` | Com vários alvos: o prazo da sonda de cada jogo (cada alvo pode ter o seu, `Targets__<n>__ProbeTimeoutMs`) |
| `InfrastructureSettings__TimeoutSeconds` | `60` | Quanto tempo a API espera por uma resposta do jogo |
| `PlanTokens__Required` | `true` | Se `apply: true` exige o `planToken` da simulação (veja [Segurança](#segurança)). `false` volta ao comportamento anterior, sem token (o `scout_team`, o `offer_trials` e o `end_trials` voltam a exigir `expectedPlayers`); um token enviado ainda é conferido |
| `PlanTokens__TtlMinutes` | `10` | Quantos minutos um `planToken` vale (mínimo 1) |
| `AllowedHosts` | `localhost;127.0.0.1;[::1]` | Os nomes (sem a porta) a que a API responde; qualquer outro `Host` recebe 400. Só mude se precisar chamá-la por outro nome, e então de uma máquina em que você confie |
| `KnownGameVersions` | (vazio) | Versões do jogo que você testou, para o `get_game_status` reconhecê-las. Uma lista (veja o exemplo abaixo). Soma-se à tabela embutida e, se a versão já estiver nela, a sua entrada vence. `Version` é obrigatória (sem espaços), `ReadsTested` e `WritesTested` valem `false` se omitidos, `WritesTested` exige `ReadsTested` e `Note` é opcional. **Atenção:** `WritesTested: true` faz a IA deixar de avisar antes de alterações nessa versão. Só marque se você mesmo conferiu que as alterações funcionam, por sua conta e risco (faça backup do save). Uma entrada inválida (inclusive versão repetida, que descarta as duas) é ignorada e aparece como aviso no `get_game_status` e no log, e a API continua iniciando |
| `Swagger__Enabled` | `false` | Liga a página do Swagger em <http://localhost:5120/swagger>. Ela documenta a API inteira, então fica desligada a menos que você a peça |
| `Seq__ServerUrl` | _(vazio)_ | Para onde enviar os logs, se houver um servidor Seq rodando. Sem ele, os logs só vão para o console e nenhuma conexão ao Seq é tentada. O Seq do arquivo compose responde em `http://localhost:5342` (o contêiner da API já aponta para ele) |

Exemplo de `KnownGameVersions`, na raiz do `appsettings.json`, ao lado de `InfrastructureSettings`:

```json
"KnownGameVersions": [
  { "Version": "27.2.0.2520000", "ReadsTested": true, "WritesTested": false, "Note": "Leituras conferidas por mim." }
]
```

Atualizar a API pelo zip de uma nova versão sobrescreve o `appsettings.json`, então ponha a sua configuração onde ela
sobrevive:

- **Release (`Iniciar-API.cmd`):** um `appsettings.Production.json` ao lado do executável da API, com a mesma seção. O zip
  não traz esse arquivo, então ele não é sobrescrito.
- **A partir do código-fonte (`dotnet run`):** um `appsettings.Development.json`, porque os perfis de launch usam o
  ambiente Development (com `dotnet run`, a cópia em `bin\`; reinicie o `dotnet run` depois de editar; um arquivo
  apagado do fonte continua em `bin\` até `dotnet clean`).
- **Docker:** as variáveis `KnownGameVersions__0__Version`, `KnownGameVersions__0__ReadsTested`,
  `KnownGameVersions__0__WritesTested` e `KnownGameVersions__0__Note` em `environment:` no `docker-compose.yml` (os
  arquivos de configuração ficam dentro da imagem).

As variáveis de ambiente são mescladas por posição com o arquivo: `KnownGameVersions__0__Note` altera só a nota do
primeiro item da lista que está no arquivo.

A API escuta na porta 5120.

**O servidor MCP** lê uma variável de ambiente, definida no cliente de IA que o inicia:

| Configuração | Padrão | O que é |
|---|---|---|
| `MCPFM_API_URL` | `http://localhost:5120` | O endereço da API. Só precisa mudar se você subiu a API em outra porta (por exemplo, com `ASPNETCORE_URLS`). Tem de ser `esquema://host:porta`, sem caminho; um valor inválido impede o servidor de iniciar, com uma mensagem dizendo o motivo. Se usar outro nome além de `localhost`/`127.0.0.1`/`[::1]`, inclua-o em `AllowedHosts` da API (veja Segurança) |
| `MCPFM_API_AUTOSTART` | desligado | `true` faz o servidor MCP iniciar a API (processo separado, único) quando ela não responde, e repetir a chamada. Aceita `true`/`false`, `1`/`0`, `yes`/`no`, `on`/`off`; outro valor impede o servidor de iniciar. O `publish.ps1 -Register` o liga; o padrão do código é desligado para não criar processos sem aviso (código-fonte, Docker). Veja a Opção A4 |
| `MCPFM_API_PATH` | (automático) | Só com o auto-start: o que iniciar. Um `FootballManager.Api.exe`, `.dll` ou `.csproj`, ou a pasta do exe. Sem ele: `..\Api\FootballManager.Api.exe` ao lado da pasta do `McpServer.exe`, ou o projeto no código-fonte |
| `MCPFM_NOTES_PATH`, `MCPFM_NOTES_WRITE`, `MCPFM_NOTES_GIT`, `MCPFM_NOTES_GIT_PUSH`, `MCPFM_NOTES_GIT_SSH_COMMAND`, `MCPFM_NOTES_SYNC_INTERVAL_S` (API) e `MCPFM_NOTES_API_URL` (servidor MCP) | (notas desligadas) | A pasta e as opções das notas da carreira (`list_career_notes` e companhia). Quem as lê é a API, que herda o ambiente do servidor MCP no auto-start. Detalhes na seção Ferramentas, "Memória da carreira (notas)" |

No Claude Code, passe-a com `-e`, depois do nome do servidor:

```powershell
claude mcp add --scope user football-manager -e MCPFM_API_URL=http://localhost:5200 -- dotnet run --project C:\Code\MCPFM\src\McpServer
```

No Claude Desktop, use o campo `env` da configuração do servidor (passo 7).

**A pasta do jogo** usada na compilação do plugin é a propriedade de build `FM27Dir` (passo 4).

### Senha na ponte

A ponte (o plugin dentro do jogo) aceita uma senha opcional, o cabeçalho `X-MCPFM-Token`:

- **Sem senha (padrão):** a ponte só responde a quem conecta de loopback (`127.0.0.1`/`::1`); só escuta neles, e um
  pedido de outro endereço receberia 403. No Steam Deck ela deixa de ficar aberta em `0.0.0.0` sem senha.
- **Com senha:** TODA rota (leituras e escritas, inclusive `/status`, `/bindings` e `/enums`) exige o cabeçalho
  `X-MCPFM-Token` igual à senha, comparado em tempo constante; faltando ou errado, 401 sem eco da senha. O log registra
  só "Rejected request from <endereço>", no máximo uma vez a cada 30 s. A senha tem de ter **pelo menos 24 caracteres**;
  uma mais curta é recusada com um erro no log e a ponte volta ao modo só-loopback (não deixa de subir, para não
  derrubar o jogo).

Como configurar (PC e Steam Deck, o mesmo): abra o jogo uma vez para o plugin criar `BepInEx/config/mcpfm.bridge.cfg`,
feche, e preencha:

```ini
[Bridge]
Token = <uma senha aleatória de 24+ caracteres, por exemplo: openssl rand -hex 24>
```

No Deck o arquivo fica dentro do prefixo do jogo (a pasta do FM27 em `steamapps/common`, subpasta `BepInEx/config`).
Reabra o jogo. Do lado da API, ponha a mesma senha em `InfrastructureSettings__GameBridgeToken` (a API a envia no
cabeçalho `X-MCPFM-Token` em todas as chamadas à ponte; no k3s, vinda de um Secret). Para testar à mão:
`curl -H "X-MCPFM-Token: <senha>" http://localhost:5121/status`.

**Onde a ponte escuta.** Ela tem um servidor HTTP próprio, sem o `http.sys` (o do Wine parava de aceitar conexões, #255):

| Onde o jogo roda | Sem senha (ou com menos de 24 caracteres) | Com senha |
|---|---|---|
| Windows | `127.0.0.1` e `::1` | `127.0.0.1` e `::1`; para outra máquina, use um proxy local (`tailscale serve`) |
| Wine/Proton (Steam Deck) | `127.0.0.1` e `::1` | todos os endereços IPv4 e `::1`, para a API central chegar direto |

Em qualquer caso ela só responde a pedidos com `Host` `localhost`, `127.0.0.1` ou `[::1]` (com a porta da ponte); os
outros recebem 400. É a proteção contra uma página que aponta o próprio domínio para esta máquina. Uma API remota precisa
de `HostHeader=localhost:5121` (veja [Central único](#central-único-pc--deck)).

**Atenção ao expor a ponte na rede.** Atrás de `tailscale serve --tcp 5121 tcp://localhost:5121` (no Windows), o proxy
conecta ao plugin a partir de loopback: sem senha, a ponte aceitaria qualquer um da tailnet, inclusive as escritas.
Por isso, **sempre defina a senha ao expor a ponte**; a regra do loopback só protege quem não passa por um proxy local.
Se a API roda em contêiner no mesmo PC (`host.docker.internal`), confira que a conexão chega ao plugin como loopback;
se não chegar, defina a senha (e `GameBridgeToken`), que vale de qualquer origem.

## Solução de problemas

**Uma ferramenta falha com "The Football Manager API isn't answering on http://localhost:5120"**
O servidor MCP não consegue falar com a API. Inicie-a (passo 6): `docker compose up -d` na pasta do repositório, ou
`dotnet run --project src\FootballManager\FootballManager.Api`. Confira se <http://localhost:5120/health> responde.
Para que o servidor MCP a inicie sozinho, defina `MCPFM_API_AUTOSTART=true` (Opção A4). Se a mensagem disser que o
auto-start tentou e falhou, ela traz o motivo; a saída da API iniciada por ele está em
`%LOCALAPPDATA%\MCPFM\logs`.

**Uma ferramenta falha com "Football Manager isn't answering on ..."**
A API não consegue falar com o plugin. Confira se o jogo está aberto, se <http://localhost:5121/status> responde e se
há um save carregado: o plugin só lê uma carreira carregada.

**O `/status` não responde**
- Procure no `BepInEx\LogOutput.log`, na pasta do jogo, por `MCPFM Bridge` e por algum erro perto dessa linha.
- Nenhuma linha do BepInEx: o BepInEx não está instalado na pasta certa. O `winhttp.dll` precisa estar ao lado do
  `fm.exe`.
- O BepInEx roda, mas não aparece `MCPFM Bridge`: o plugin não está em `BepInEx\plugins\MCPFM\`. Compile-o de novo com
  o jogo fechado.

**A compilação do plugin não encontra o `BepInEx.Core.dll` ou um `.dll` dentro de `interop`**
O BepInEx não está instalado, ou o jogo ainda não foi aberto uma vez com ele (passos 1 e 2), ou o jogo está em outra
pasta: passe `-p:FM27Dir=...` (passo 4).

**A compilação do plugin dá centenas de erros CS0656 (`NullableAttribute..ctor` ausente)**
Acontece com o BepInEx 6.0.0-be.785, cujo `UnityEngine.CoreModule.dll` de interop expõe um
`System.Runtime.CompilerServices.NullableAttribute` público. Este fork já corrige isso com
`src/Plugin/FootballManager.Plugin/NullableAttributes.cs`; se você vir esses erros, confira se está compilando o
código deste fork.

**Erro NuGet NU1100: "Não foi possível resolver Microsoft.NETCore.App.Ref (= 6.0.36)"**
Não há nenhuma fonte do NuGet configurada na sua máquina. Adicione a fonte oficial e compile de novo:

```powershell
dotnet nuget add source https://api.nuget.org/v3/index.json -n nuget.org
```

**A compilação avisa que não conseguiu copiar o `FootballManager.Plugin.dll`**
O jogo está aberto e com o plugin carregado. Feche o jogo e compile de novo.

**O jogo fecha sozinho com "Stack overflow." no `BepInEx\ErrorLog.log`**
Se o log também tem muitas linhas com `SI.Bindable.SIText::set_text`, outro plugin que intercepta o `SIText.set_text`
(por exemplo, plugins de tradução como o TraducaoLog) entrou em loop. Não é causado pelo MCPFM. Desative esse plugin
renomeando o `.dll` dele para `.dll.off` em `BepInEx\plugins\`.

**Os acentos aparecem quebrados (`�`) no terminal**
A API retorna UTF-8 correto. O problema é a codificação do console (por exemplo, ao usar `curl.exe` no PowerShell), não
os dados.

**Uma ferramenta falha com um erro e "no save loaded" ou algo parecido**
Carregue a sua carreira primeiro. As ferramentas que leem uma partida ou um time precisam do save totalmente carregado,
depois da tela de carregamento.

**Como o cliente MCP mostra os erros**
Toda falha da API (parâmetro inválido, partida inexistente, jogo fechado, API parada, erro interno) chega ao cliente como
resultado com `isError: true` e uma mensagem curta. O SDK acrescenta o prefixo `An error occurred invoking '<tool>': `,
então o cliente vê, por exemplo, `An error occurred invoking 'get_role_fit': Invalid parameters - position: Unknown
position 'XX'...` ou `An error occurred invoking 'get_match': No match was played on 1900-01-01. Use a date listed by
get_matches.`. Se uma chamada passar do limite (3 minutos para leituras, 10 para escritas), ou a API cair no meio de uma escrita, a mensagem avisa que a escrita
pode ter sido aplicada em parte: confira o estado com `get_tactics`, `get_training` ou `get_scouting` (depois de
escritas longas de olheiros) antes de repetir.

**Escritas em vários passos com falha parcial**
`set_tactic`, `set_training`, `scout_team`, `offer_trials` e `end_trials` aplicam vários passos e param no primeiro que o
jogo recusa. A API continua respondendo 200 com o relatório completo, que agora começa com `summary` (por exemplo
`"3 Done, 1 Failed, 5 Skipped"`) e `counts` (`planned`, `done`, `failed`, `unknown`, `skipped`, `notSent`). Os estados:

- `Planned`: passo de uma simulação (nada foi escrito);
- `Done`: gravado e confirmado pelo jogo;
- `Failed`: o jogo recusou, ou guarda outro valor: sabidamente não aplicado;
- `Unknown`: enviado, mas o jogo parou de responder (timeout) ou não mostrou a mudança depois: pode ou não ter sido
  aplicado. No `set_training`, uma alteração enviada que a leitura seguinte não mostra, ou que não pôde ser lida de
  volta porque o jogo parou de responder, também é `Unknown` (uma alteração que nem chegou a ser enviada fica `Skipped`,
  mesmo que o jogo já mostre aquele valor); no `scout_team`, `offer_trials` e `end_trials`, um jogador que o jogo não
  mostra sendo observado, ou no estado de teste pedido, depois do envio idem (a nota diz qual, e o jogador vem com
  `unconfirmed: true`);
- `Skipped`: não tentado porque um passo anterior falhou ou o pedido foi cancelado (numa simulação, porque um passo
  anterior não pode ser aplicado).

Em `scout_team`, `offer_trials` e `end_trials` cada jogador é um passo, e os que vinham depois do ponto em que a
execução parou contam como `notSent`. Esse número não é a lista `skipped` da resposta, que continua existindo e traz os
jogadores deixados de fora no planejamento (já observados, ou que o jogo não oferece), cada um com o motivo.

O servidor MCP decide o resultado pelos números:

- sem `Failed` nem `Unknown`: o relatório volta como está;
- com `Unknown` (haja ou não `Done` e `Failed`): continua sendo um resultado de sucesso, porque não se sabe se foi
  gravado, e o texto começa com `Not confirmed: ...` mandando conferir o jogo (`get_tactics`, `get_training`,
  `get_scouting`, `get_squad`) antes de repetir. Nunca é `isError` nem "Nothing was applied", que seria falso se o jogo
  tivesse aplicado a mudança antes de parar de responder;
- com `Failed` e ao menos um `Done`: continua sendo um resultado de sucesso (o que ficou `Done` está gravado no jogo e um
  `isError` faria o cliente tratar a escrita como se nada tivesse mudado), mas o texto começa com a linha
  `Partially applied: 1 Done, 1 Failed, 1 Skipped. ...` antes do relatório. Uma leitura que falha entre duas etapas do
  `set_tactic` aparece como um passo `Read tactic` com `Failed`, para o resumo mostrar o corte;
- com `Failed` e nenhum `Done` nem `Unknown`: nada mudou no jogo, então é um erro (`isError: true`) com
  `Nothing was applied: ...` e o relatório completo na mensagem. Numa simulação (`apply=false`) cujo plano tem um passo
  impossível, o erro diz `The plan can't be applied: ...`: é coerente com a validação, que responde 400 antes de qualquer
  escrita.

### Cancelamento

Cancelar uma chamada no cliente repassa o cancelamento até a API e o jogo (o servidor MCP passa o `CancellationToken`
da ferramenta ao `HttpClient`). O cancelamento nunca vira o erro de timeout: o cliente só vê a mensagem de "a API não
respondeu em N minutos" quando o limite do servidor MCP estourou de fato (3 minutos para leituras e, em separado, 10
minutos para escritas).

- **Leituras e simulações (`apply=false`)**: cancelam a qualquer momento e não mudam nada no jogo.
- **Escritas (`apply=true`) antes da primeira alteração**: cancelam sem escrever nada.
- **Escritas depois da primeira alteração** (`set_tactic`, `set_training`): a alteração em andamento termina, para que
  nenhuma propriedade fique pela metade (o jogo limita cada escrita ao seu próprio timeout, 60 s por padrão, então a
  trava de uma requisição por vez da API pode ficar presa por cerca de 65 s depois do cancelamento), e a API para entre um passo e o próximo. Os passos que já tinham sido aplicados
  continuam aplicados e os restantes ficam como `Skipped`; como o cliente já desistiu da chamada, esse relatório não
  chega a ele, então confira o estado com `get_tactics` ou `get_training` antes de repetir.
- `offer_trials`, `end_trials` e `scout_team` seguem a mesma regra por jogador: o jogador em andamento termina e os
  seguintes não são enviados. Escritas de um passo só (`create_recruitment_focus`, `remove_recruitment_focus`,
  `create_shortlist`, `scout_player`, `shortlist_player`) cancelam antes de começar ou terminam.
- Quando o cancelamento chega depois de escritas, a API registra um aviso (`LogWarning`) com os passos aplicados.
- Ainda não há notificações de progresso (`notifications/progress`) para escritas longas.

O servidor usa o SDK C# do MCP (`ModelContextProtocol`) 2.4.0 e aceita os protocolos 2024-11-05, 2025-03-26,
2025-06-18 e 2025-11-25, além do 2026-07-28 sem handshake (versão informada em `_meta`).

**Uma alteração é recusada: "A match is being played"**
Espere a partida terminar. As alterações são bloqueadas durante as partidas de propósito.

**A API no Docker não consegue falar com o jogo**
O contêiner chega ao jogo por `host.docker.internal`, e o plugin só responde a requisições endereçadas a `localhost`.
O `docker-compose.yml` configura as duas coisas; mantenha essas duas linhas se for editá-lo.

**O seu cliente não lista as ferramentas, ou estoura o tempo limite ao iniciar o servidor**
Compile o servidor MCP antes (`dotnet build src\McpServer`), use `--no-build` no `dotnet run` (ou registre o
`McpServer.exe` publicado, passo 7), confira o caminho na configuração do seu cliente e depois reconecte ou reinicie o
cliente. No Claude Desktop, use o caminho completo do `dotnet.exe`, confira se está editando o
arquivo de configuração certo (a versão da Microsoft Store usa outro caminho) e feche o app pela bandeja do sistema
antes de abrir de novo (veja o [passo 7](#7-conectar-o-seu-cliente-de-ia)).

**`dotnet test` ou `dotnet build` falha com MSB3027 / MSB3021 (arquivo bloqueado)**
A API (ou o servidor MCP) está rodando a partir de `bin\Debug` e mantém as DLLs bloqueadas, então o MSBuild não
consegue sobrescrevê-las. Pare a API (e feche as sessões que usam o servidor MCP via `dotnet run`) e rode de novo, ou
rode a API pelo executável publicado (passo 6, Opção A2/A3) ou pelo Docker (Opção B), que não usam o `bin`.

**Porta já em uso**
Mude a porta do plugin no `mcpfm.bridge.cfg` e o `InfrastructureSettings__GameBridgeBaseUrl` para combinar.

## Limitações conhecidas

- **Só Windows e Steam.** O projeto original foi testado na 27.0.0.2493426 (leituras também na 27.0.1.2494769) com o
  jogo em francês. Neste fork, as leituras foram testadas na 27.1.1.2511875 com o jogo em Português (Portugal); as
  alterações ainda não. As ferramentas usam os ids do jogo, e não o texto dele, então outros idiomas devem funcionar,
  mas não foram testados.
- **Atualizações do jogo podem quebrá-lo** (veja [Atualização](#atualização)).
- **Alguns dados são os do jogo, do jeito que ele os guarda.** Times distantes das suas competições têm poucos números
  de partida. A posição de um reserva que entrou é a do lugar que ele assumiu: uma reorganização depois de uma
  substituição não é registrada. A tela de estatísticas de uma competição guarda os 100 melhores jogadores de cada
  estatística apenas da temporada atual, e só para as ligas que o jogo simula por completo.
- **A posição de quem saiu na partida ao vivo é a última vista, no seu time.** Capturado ao vivo (#142, #143): no time do usuário o jogo zera a posição (e o `PlayerTeamSelectionIndex`, -1) de quem foi substituído, e não guarda histórico; no time da IA ela é mantida. O servidor guarda, só em memória e para a partida em andamento, a última posição com a bola de cada jogador do seu time visto em campo e o minuto (`positionFrom: "lastSeen"`, `positionSeenMinute`); a memória é esvaziada ao mudar a partida (times, horário de início e competição; o jogo não manda a data) ou quando o relógio volta mais de 10 min ou sem partida, não é gravada em disco e começa vazia quando o servidor reinicia. Quem saiu antes da primeira leitura nunca foi visto: nada é chutado (a posição atual da vaga, a do reserva, não é a dele quando o desenho muda na troca, como nas capturas de 14/12/2026): `"uncertain"` e o aviso `Position not sent by the game...` em `warnings`. A função (papel) não é guardada.
- **A partida ao vivo (`get_live_match`) tem lacunas que o jogo impõe.** No bloco `tactic`, a escalação depois de trocas não traz a função do reserva nem a posição dele sem a bola (o jogo zera esses valores), e o pareamento das posições sem a bola segue a regra de `LineupPairing`. A posse de bola do time não anda durante a partida (e não achamos outra fonte), então não é informada; os totais do time (chutes, xG, passes, faltas...) são a soma dos números dos jogadores. Não há linha do tempo nem comentário, minuto de gol ou de cartão (só a contagem por jogador), nem como saber se a partida está pausada, quantas substituições restam, quem substituiu quem, preleção e gritos. A resposta traz a lista `unavailable` para a IA não inventar. A leitura usa cinco leituras pequenas do jogo (quatro com `includePlayers=false`, que não zera o custo); se o jogo não responder às listas de jogadores, lê item por item (cerca de 100 leituras, no máximo 6 ao mesmo tempo e em até 20 s no total), o que é lento e vem avisado em `warnings`; se o prazo estoura, o resultado costuma ser um erro "não dá para confiar na resposta" (pergunte de novo), não uma resposta parcial.
- **Só times principais, pelo que foi testado.** Depois de ler outro time, o `get_team` volta para o time principal do
  seu clube. Se você treina um time B, um time de base ou uma seleção, confira o seu time depois de usá-lo.
- **Ainda não coberto:** responder mensagens que abrem diálogo ou painel (as de botão simples, sim), fazer propostas de transferência ou de
  contrato e os dias de jogo (escalação final, preleção, partida e substituições): o `continue_game` avança o jogo mas
  para antes da partida.
- **O `continue_game` tem pontos ASSUMIDOS até o teste ao vivo** (nada foi apertado nesta primeira versão): que um clique em `CanContinue`, `Messages`, `NextUnreadMessage`,
  `Fixtures` ou `Results` só avança o fluxo e que, ao apertar na véspera, o jogo para no dia do jogo sem entrar na partida (a trava por data
  vale de qualquer modo); que abrir mensagens já não lidas ao apertar (`NextUnreadMessage`) pode marcá-las como lidas (elas não bloqueiam a execução, e só as que passam do mínimo de não lidas visto contam como novas); que `GameProcessing`, `ManagerResponseRequiredCount`, `NumberUnreadMessages` e
  `Team.NextFixture.FixtureDate` respondem como na issue #10; que os ids das mensagens crescem com o tempo (a lista de
  `newMessages` é feita assim) e que um clique que o jogo ainda não mostrou em até 6 s não é repetido (a chamada para com `NoEffect`), salvo o clique de navegação em `Fixtures`/`Results` (visto ao vivo no FM 27.2.0: o primeiro clique só abre a tela, o segundo processa).
- **Os testes param no plugin.** Tudo o que conversa com o próprio jogo é verificado à mão, dentro do jogo.

## Desenvolvimento

```
src/
  Plugin/FootballManager.Plugin/     BepInEx plugin: HTTP bridge into the game (.NET 6, the runtime BepInEx bundles)
  FootballManager/
    FootballManager.Domain/          The football model: players, tactics, matches, scouting
    FootballManager.Application/     Services: validation and football logic over the game's data
    FootballManager.Infrastructure/  Clients for the plugin: which game paths and events make up each feature
    FootballManager.Api/             ASP.NET Core API (.NET 10)
  McpServer/                         MCP tools over the API (.NET 10)
tests/FootballManager.Tests/         Tests of everything that runs without the game (xUnit)
skills/                              Claude skills that use the tools
```

Em resumo: o plugin do BepInEx (ponte HTTP para dentro do jogo, em .NET 6, o runtime que vem com o BepInEx); o modelo
de futebol (Domain); os serviços com validação e lógica de futebol (Application); os clientes do plugin, que definem
quais caminhos e eventos do jogo formam cada funcionalidade (Infrastructure); a API ASP.NET Core (.NET 10); as
ferramentas MCP sobre a API (.NET 10); os testes de tudo o que roda sem o jogo (xUnit); e as skills do Claude que usam
as ferramentas.

- **O plugin é um cano genérico.** Ele lê qualquer caminho de propriedade que as telas do jogo vinculam (`/get`),
  grava valores (`/set`), envia os eventos do próprio jogo (`/native`) e registra o que as telas do jogo enviam enquanto
  você clica (`/events`), que é como as funcionalidades são descobertas. Qualquer caminho desconhecido, como
  <http://localhost:5121/help>, lista todos os endpoints. As gravações ocultam segredos e ids de conta que o jogo passa
  adiante.
- **`/status`** responde texto (`bridge: MCPFM Bridge 0.14.0`, uma linha `chave: valor` por item) e, com
  `?format=json`, o mesmo em JSON: `{"bridge":{"name","version"},"product":{"name","version"},"unity","scene","focused",
  "runInBackground","frame","uiDocuments"}`. A API pede o JSON; se o plugin é mais antigo e ignora o parâmetro (responde
  texto), ela lê o texto como antes.
- **Quais caminhos formam uma funcionalidade fica na API**, nos clientes da Infrastructure e nas constantes deles. Os
  mapeamentos usam o Mapster.
- **Swagger:** desligado por padrão. Ligue-o com `Swagger__Enabled=true`, ou rodando
  `dotnet run --project src\FootballManager\FootballManager.Api --launch-profile "FootballManager.Api (Swagger)"`, e ele
  fica em <http://localhost:5120/swagger>. O "Try it out" das alterações recebe 403, porque a página não envia o
  cabeçalho `X-MCPFM-Client: mcp`; para testar uma alteração, use `curl` com o cabeçalho (sem `apply=true`, é só uma
  simulação).
- **Compilar tudo:** `dotnet build MCPFM.slnx`. O plugin precisa do jogo com o BepInEx e avisa se eles estiverem
  faltando; a cópia dele para a pasta do jogo avisa se o jogo estiver aberto (`-p:SkipDeploy=true` só compila).
- **Versão:** o esquema das releases é `v<versão do upstream>-br.<n>` (por exemplo `v0.13.1-br.1`). A versão dos
  binários fica em `Directory.Build.props` (`VersionPrefix` = versão do upstream, `VersionSuffix` = `br.<n>`) e é a que
  `get_game_status` (`api.version`), o servidor MCP e a imagem Docker da API (o contexto do build é a raiz do
  repositório, para que o Dockerfile leia esse arquivo) mostram, sem o sufixo `+commit`. Para lançar uma release,
  altere exatamente dois arquivos: `Directory.Build.props` (`VersionPrefix` e `VersionSuffix`) e `Plugin.Version` em
  `Plugin.cs` (uma constante, exigida pelo atributo do BepInEx, que deve ser igual ao `VersionPrefix`). Os testes
  derivam o resto sozinhos e falham se os dois divergirem. Depois faça o commit e crie a tag: o workflow de release usa
  o nome da tag como versão (`-p:Version=`) e falha se ela não for igual a `VersionPrefix[-VersionSuffix]`.
- **Testes:** `dotnet test tests/FootballManager.Tests` cobre os mapeamentos, a lógica de futebol (pareamento da
  escalação, substituições, posições, busca de times) e os serviços contra clientes de jogo falsos: travas de
  contagem, itens pulados, execuções parciais, verificações do banco de reservas, e se as gravações chegam ao plugin do
  jeito que ele exige. Nada precisa do jogo. O CI (`.github/workflows/ci.yml`) compila e testa tudo menos o plugin, e
  gera a imagem Docker da API, a cada push na main e a cada pull request.
  Se a API estiver rodando de `bin\Debug`, o build falha com MSB3027; veja
  [Solução de problemas](#solução-de-problemas).

## Roteiro

O MCPFM começou como um copiloto: um assistente que lê o seu save e ajuda você a decidir. O objetivo é uma IA capaz
de dirigir um clube sozinha enquanto você assiste. Já há `continue_game` (avançar o jogo até o próximo evento, sem
entrar em partida). Próximos passos: o fluxo do dia de jogo (escalação final, preleções, alterações durante a partida)
e voltar ao `continue_game` com o que o teste ao vivo mostrar.

## Como contribuir

Issues e pull requests são bem-vindos. Para mudanças no MCPFM em si, prefira contribuir no
[projeto original](https://github.com/FootballManagerMCP/FootballManagerMCP). Lá, toda mudança na `main` passa por um
pull request: o CI (a compilação e os testes) precisa passar, e um mantenedor revisa.

- Rode `dotnet test tests/FootballManager.Tests` antes de abrir um, e adicione testes para a lógica que roda sem o
  jogo.
- Uma mudança no nome, nos parâmetros (tipo, obrigatoriedade) ou nas anotações de uma ferramenta MCP muda o
  `tools/list`, e o teste de snapshot (`McpProtocolSnapshotTests`) falha de propósito (as descrições ficam de fora).
  Regenere a fixture com `MCPFM_UPDATE_SNAPSHOTS=1 dotnet test tests/FootballManager.Tests`, revise o diff de
  `tests/FootballManager.Tests/Fixtures/tools-list.json` e inclua-o no pull request.
  O snapshot só registra se a ferramenta tem `outputSchema`; o conteúdo dos esquemas (`src/McpServer/Schemas/<ferramenta>.json`, embutidos no McpServer, que não referencia a API) é gerado dos tipos de resposta da API e conferido por `OutputSchemaContractTests`. Ao mudar uma resposta, regenere com a mesma variável (rode duas vezes: a segunda compila o esquema novo). Para dar saída estruturada a outra ferramenta, adicione-a em `ResponseTypes` nesse teste e gere o arquivo.
  O teste roda o build completo do McpServer, copiado da saída do próprio projeto referenciado para `mcp-server/`;
  isso funciona também com `--artifacts-path`. O build falha se o `McpServer.dll` não existir; como a cópia vem da saída que o próprio build acabou de gerar, não há binário antigo de outro build.
- Uma mudança no plugin, ou em como uma ferramenta chega ao jogo, só pode ser verificada dentro do jogo: diga no pull
  request o que você testou, e em qual versão do jogo.
- Siga o código ao redor: Mapster para todo mapeamento, um tipo por arquivo, chaves em todo `if`, e comentários que
  digam o que o jogo faz e por quê.
- **Faça funcionar em qualquer idioma do jogo.** Todo texto do jogo segue o idioma de exibição (nomes, rótulos, notas,
  placeholders, até os códigos de posição). Repasse o texto ao usuário, mas nunca baseie lógica nele: decida por chaves,
  caminhos de propriedade, ids, números e estrutura. O idioma de referência dos testes deste fork é o português de
  Portugal. Mais em [AGENTS.md](AGENTS.md).

## Licença

[MIT](LICENSE), a mesma do projeto original
([FootballManagerMCP/FootballManagerMCP](https://github.com/FootballManagerMCP/FootballManagerMCP)).
