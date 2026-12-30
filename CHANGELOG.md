# Registro de mudanças

Todas as mudanças do MiusicMaster, da mais nova para a mais antiga. Cada item diz o que mudou para quem usa a jam e, quando importa, o que muda para quem cuida do servidor.

Detalhes de uso de cada recurso estão no [README](README.md).

---

## v1.6.2 · Uma pessoa, um voto

- Abas do mesmo navegador contam como uma pessoa só em **Golpe de Estado**, **Cartão vermelho**, 👍/👎, enquetes e reações do chat. Dá para continuar na sala com vários apelidos, mas sem somar votos.
- O intervalo de 15 segundos entre efeitos sonoros e o de dois minutos entre propostas valem para todas as abas, inclusive ao sair e entrar de novo.
- O **Cartão vermelho** suspende todas as abas da pessoa.
- Outro navegador, outro perfil do Chrome ou uma janela anônima ainda contam como outra pessoa.

## v1.6.1 · Sugestões direto na fila

- Em **Descobrir semelhantes**, cada sugestão mostra miniatura e o botão **Adicionar à fila**, para quem tem permissão de adicionar músicas. Se a sala estiver sem música, a faixa começa a tocar.
- **Reduzir vídeo** e **Ampliar vídeo** ficam sobre o canto do vídeo: aparecem ao passar o mouse ou pelo teclado, e ficam sempre visíveis em telas de toque.

## v1.6.0 · Resenha sem repetição e votações

- O **Modo Resenha** sorteia entre todas as músicas com mais curtidas do que dislikes, sem repetir na mesma rodada. O host escolhe o ranking geral ou o da semana.
- **Descobrir semelhantes** mostra à sala links de músicas parecidas com as mais bem votadas. Sem sugestões, a sala usa o sorteio do ranking.
- O pulo por dislikes, o **Golpe de Estado** e o **Cartão vermelho** passam de 70% para 60%. A pessoa alvo não vota nem entra na conta.
- O ranking conta um voto por navegador em cada música, com um cookie anônimo de um ano.
- O chat mostra a foto de quem escreveu, e o host pode apagar mensagens de qualquer pessoa. O host também pode ocultar a banda.
- **Para quem cuida do servidor:** a Administração lista as salas abertas e permite dar nome às máquinas por IP. O banco ganha as tabelas `MusicVotes` e `AdminMachineNames`.

## v1.5.7 · Início das músicas sem repetição

- Quem carregava a música antes do host era puxado para trás segundos depois do início. Agora, quem está até oito segundos à frente continua ouvindo sem repetir o trecho.
- Uma única sincronização atrasada não move mais o player, e atualizações da sala não reposicionam o player do host. Avançar ou voltar pela barra continua valendo na hora para todos.

## v1.5.6 · Controle único de áudio

- O botão de áudio ao lado de **Chat** substitui o sino e abre um painel com o volume e o liga/desliga das **Notificações** e dos **Efeitos sonoros**.
- As notificações ganharam controle de volume. As preferências já salvas de sino e efeitos continuam valendo, e o volume da música segue no player.

## v1.5.5 · Sons do Myinstants

- Em **Sons → Criar som**, cole o link da página de um som do Myinstants e clique em **Importar**. O nome é sugerido pelo título, e a prévia e o envio usam os primeiros cinco segundos.
- O servidor acessa somente o `myinstants.com`, a pedido de quem está em uma sala, com até dez importações por minuto por participante. O áudio salvo fica no banco e não depende mais do site.

## v1.5.4 · Lista e recorte de sons

- Ao salvar um som, o painel volta à lista completa. Para arquivos longos, a prévia e o envio usam os primeiros cinco segundos.
- O controle de volume dos efeitos voltou ao painel **Sons** e a preferência fica salva no navegador.

## v1.5.3 · Administração de mídias

- A área Administração fica no lobby e exige a senha mestre. Durante a participação, o criador também pode excluir os próprios itens pela galeria.

## v1.5.2 · Painel e gestão de mídias

- Os sons têm ações separadas para ouvir e enviar ao chat. A galeria começa com os sons criados pelos participantes.
- **Gerenciar mídias** permite excluir itens criados no navegador. Administradores podem editar o nome exibido e excluir itens de toda a galeria.

## v1.5.1 · Duração dos efeitos

- O limite de gravação e recorte dos efeitos subiu para cinco segundos.

## v1.5.0 · Efeitos sonoros no chat

- O painel **Sons** traz efeitos padrão e permite criar clipes de até dois segundos a partir de um arquivo ou do microfone.
- Avisos de mensagem e efeitos têm controles independentes. O host pode desativar os efeitos da sala.

## v1.4.8 · Som do chat

- O sino ao lado de Chat liga ou desliga o som das mensagens de outras pessoas. O navegador lembra sua preferência.

## v1.4.7 · Apelido

- **Mudar apelido** voltou. A troca atualiza os participantes e os próximos envios sem publicar um aviso no chat.

## v1.4.6 · Enquetes

- Só quem criou a enquete pode encerrá-la. Os votos de quem saiu continuam no placar. Sem encerramento manual, a enquete fica aberta enquanto estiver no histórico da sala.

## v1.4.5 · Confirmações e enquetes

- As confirmações seguem o tema do aplicativo. Ao adicionar um link com música e playlist, escolha entre a lista inteira, só a faixa ou cancelar sem adicionar nada.
- Novas enquetes aceitam de duas a cinco opções.

## v1.4.4 · Apelido

- Removemos a troca de apelido dentro da sala e o aviso de mudança de nome no chat.

## v1.4.3 · Tamanho do chat

- O chat mantém **Ampliar** e **Reduzir**. Removemos a opção de maximizar.

## v1.4.2 · Imagens no chat

- Arraste uma imagem para o chat normal, ampliado ou maximizado. O envio continua dependendo da confirmação pelo botão de envio ou Enter. Removemos o botão de escolha de arquivo do menu.

## v1.4.1 · Convite e instalação

- **Copiar código** copia com um clique, sem abrir uma janela. A instalação continua disponível pelo navegador.

## v1.4.0 · Chat, votação e novidades

- ⛶ Maximize o chat para usar a janela inteira sem parar a música.
- A galeria carrega miniaturas por páginas durante a rolagem e busca nomes no servidor.

- 🟥 O cartão vermelho suspende a inclusão de músicas por cinco minutos com apoio de 70% da sala.
- 📷 Cole ou escolha uma imagem, confira a prévia e envie com legenda. Clique para ampliar ou criar uma figurinha.
- ↩ Responda a uma mensagem e clique na citação para encontrar o original.
- 💬 Digite @ para mencionar alguém. A mensagem ganha destaque para quem foi mencionado.
- 📊 Crie enquetes de duas a seis opções, acompanhe os votos e encerre a votação.
- ✨ A janela de novidades mostra o que mudou desde a última versão registrada no navegador.

## v1.3.7 · Golpe de Estado e troca de músicas

- 👑 Em **Participantes → Golpe de Estado**, qualquer convidado pode se candidatar a host. Para assumir, precisa do apoio de 70% da sala em até dois minutos, contando o próprio voto e incluindo o host no total.
- A fila ignora o tempo final da faixa anterior enquanto a próxima carrega. Isso evita que músicas apareçam em “Já tocaram” sem começar.
- O host deixa de transmitir uma pausa aos convidados enquanto o YouTube carrega o vídeo.

## v1.3.6 · Banda da sala

- Clique nos músicos e nas caixas de som para animar o palco. Quando há mais dislikes que likes, os músicos recebem uma chuva de lixo e protestam a cada clique.

---

## v1.3.5 · Palco da sala

- Os cinco personagens abaixo do player dançam quando alguém clica neles. Cada um tem um passo próprio e a sala inteira vê a dança.

---

## v1.3.4 · Entradas no chat

- Quando alguém entra na sala, o chat registra o apelido e o horário de entrada no histórico da conversa.

---

## v1.3.3 · Pulo por rejeição

- Use 👎 para pedir que a sala pule a música. O contador mostra quantas rejeições faltam para atingir 70% dos participantes ou avisa quando o host desativa a regra.
- Removidos o voto separado e o título Fiscal da Playlist. O botão ⏭ continua disponível para quem tem permissão ou adicionou a faixa.

---

## 17/12/2026 · Servidor atualizado da v1.1.3 para a v1.3.2

Imagem `miusicmaster:1.3.2` (commit `3be5133`) · publicada às 14:52

- A jam da rede passou da **v1.1.3** direto para a **v1.3.2**. As versões 1.1.6 e 1.3.1 não chegaram a rodar sozinhas no servidor; tudo o que elas trazem entrou junto nesta troca.
- A troca seguiu o roteiro de [Atualizar o servidor](README.md#atualizar-o-servidor): backup do banco, imagem nova construída sem parar a jam, teste na porta 8081 com uma cópia do banco num volume separado e troca no fim de uma música.
- A sala aberta na hora foi encerrada, porque as salas ficam na memória. Quem estava nela precisou criar a sala de novo.
- Endereço, porta, `.env` e volume `stickers` continuaram os mesmos. As 34 figurinhas foram preservadas, e o banco ganhou as tabelas do ranking (`MusicScores` e `WeeklyScores`).
- A imagem anterior ficou guardada como `miusicmaster:rollback-1.1.3-20261217`. A v1.1.3 ignora as tabelas novas, então voltar para ela não exige mexer no banco.

---

## 17/12/2026 · v1.3.2 · Campo de chat expansível e botão único para GIFs e figurinhas (PR #8, João Daniel)

Commit `e783f52` · merge `3be5133`

- 💬 O campo de mensagem cresce com o texto até seis linhas e depois rola por dentro, inclusive em palavras longas sem espaço.
- **Enter** envia e **Shift + Enter** quebra a linha. As quebras aparecem no histórico.
- Um único botão, **GIFs e figurinhas**, abre as duas abas. O seletor acompanha a altura do campo.
- O limite continua em 500 caracteres.

---

## 17/12/2026 · v1.3.1 · Rankings, reações, novos modos de sala e proteção do código de entrada (PR #7, João Daniel)

Commit `d146c94` · merge `50264cf`

**Para quem usa**
- 👍 👎 **Reações na música atual**, com placar ao vivo e destaque de **DJ da sala** para quem recebe mais curtidas na sessão.
- **Ranking geral** com as 15 músicas mais curtidas e as 15 mais rejeitadas de todas as salas. Cada faixa pode voltar à fila pelo botão **Colocar na fila**.
- 🏆 **Top da semana** com as 15 mais curtidas desde segunda-feira, à meia-noite de Brasília.
- **Pulo automático:** a música avança quando 70% dos presentes dão 👎. Começa ligado, e o host pode desligar sem mexer na votação para pular.
- 🎲 **Modo Resenha:** quando a fila acaba, a sala sorteia uma das 15 mais curtidas.
- 🎰 **Roleta musical:** o host sorteia uma pessoa, e a próxima música dela passa à frente da fila.
- 😂 **Reações no chat** em mensagens, GIFs e figurinhas.
- 🏅 **Títulos da sessão:** DJ Supremo, Inimigo do Bom Gosto, Fiscal da Playlist e Rei do Dislike.
- 🔒 **Proteção do código da sala:** depois de cinco códigos errados, a entrada fica pausada por 30 segundos. O aviso mostra quanto falta, e a pausa aumenta se os erros continuarem.

**Para quem cuida do servidor**
- O ranking fica no mesmo SQLite das figurinhas (`data/stickers.db`, volume `stickers`), em tabelas criadas sozinhas na primeira execução. Ele guarda só a faixa e os contadores, sem apelidos nem códigos de sala. **Preserve o volume.**
- O Top da semana só conta reações feitas depois desta versão.
- A pausa por erro de código usa um cookie anônimo válido por um dia para reconhecer o navegador. A contagem fica na memória e zera quando o servidor reinicia. Perfis ou navegadores diferentes têm contagens separadas, mesmo no mesmo IP.

---

## 17/12/2026 · v1.1.6 · Barra de progresso, pular a própria música e aviso de saída (PR #6, João Daniel)

Commit `27c7677` · merge `e433946`

- **Correção:** o tempo e a barra de progresso congelavam depois de clicar na barra sem permissão de controle. Agora voltam a acompanhar a faixa ao soltar a barra ou trocar de música. A correção vale quando a aba carrega a nova versão.
- **Pular minha música:** quem adicionou a faixa atual pode pulá-la sem esperar votos, mesmo com a votação desligada. O servidor confere a pessoa e a faixa, para que um clique atrasado não pule a música seguinte.
- Quando alguém sai ou fecha a aba, o chat mostra “Fulano abandonou os coleguinhas” com o apelido atual. A expulsão continua com o aviso próprio.

---

## 16/12/2026 · v1.1.3 · Salas ativas na entrada e convite só pelo código (PR #5, João Daniel)

Commit `85e22ae` · merge `7137716`

**Para quem usa**
- A tela de entrada mostra as **salas ativas**, com o total de pessoas e a música atual com miniatura e estado. Apelidos e fotos só aparecem dentro da sala.
- O convite é feito por **Copiar código**. O código saiu das URLs, e links antigos abrem a entrada sem preencher o código.
- O campo de mensagem do chat ficou maior no computador e no celular.

**Para quem cuida do servidor**
- Nova rota pública `GET /api/rooms` com a prévia das salas. Ela não devolve códigos, nomes nem fotos e serve para conferir se há salas abertas antes de uma atualização (`[]` quando não há nenhuma).
- O código da sala deixou de aparecer nos registros de criação de sala e de importação de playlist.
- Fotos e envio de figurinhas usam uma credencial temporária de cada participante, revogada quando a pessoa sai ou é removida.
- Depois da troca para esta versão, quem ficou com uma aba antiga aberta precisa recarregar antes de criar ou entrar em uma sala.
- Publicada no servidor em 16/12/2026.

---

## 15/12/2026 · v1.0.0 · Versão na tela e atualização opcional (PR #4, João Daniel)

Commit `3dde64e` · merge `38e54be`

- A versão da interface aparece na entrada e na sala.
- O botão **Atualizar** fica ativo quando o servidor tem uma versão mais nova. A jam confere a cada minuto com a aba visível, ao voltar para a aba e ao reconectar.
- A página não recarrega mais sozinha depois de uma atualização: cada pessoa escolhe quando atualizar.
- **Para quem cuida do servidor:** antes de publicar, aumente o número em `wwwroot/version.json`. Sem isso, o botão **Atualizar** não acende.

---

## 15/12/2026 · Vídeo compacto e instalação como app (PR #3, João Daniel)

Commit `0643206` · merge `cc92ac3`

- **Minimizar vídeo:** cada pessoa pode encolher o vídeo do YouTube sem interromper a música. O navegador lembra a escolha.
- **Instalar no PC:** o botão abre a instalação da jam como app (PWA) ou mostra como instalar pelo menu do navegador. Sem conexão com o servidor, aparece uma tela para tentar de novo.
- **Para quem cuida do servidor:** o navegador só oferece a instalação em HTTPS ou em `localhost`. Pela rede em HTTP, o botão mostra as instruções. Um acesso por HTTPS não é mais redirecionado para HTTP.

---

## 15/12/2026 · Fotos, votação para pular e mais recursos no chat (PR #2, João Daniel)

Commits `2e288ab`, `98b477d` · merge `ac9329e`

**Para quem usa**
- **Foto de perfil temporária:** em *Participantes → Minha foto*, cada pessoa escolhe uma imagem, confere o recorte central e salva. Clicar no nome ou na miniatura de alguém amplia a foto. A foto é descartada quando a pessoa sai da sala.
- **Votar para pular:** qualquer participante pode votar para pular a música atual, mesmo sem a permissão ⏭ Pular. A música é pulada quando a maioria vota (metade dos participantes + 1). Cada pessoa vota uma vez por música; trocar de faixa zera os votos. Começa ligada, e o host pode desligar no painel.
- **Apagar mensagem:** a lixeira apaga o próprio envio no chat, depois de confirmar. Para todos, aparece "Mensagem apagada".
- **Chat ampliado:** botão **Ampliar** abre a conversa numa janela maior. O histórico passou de 50 para **200 mensagens**.
- **Busca de GIFs sem chave:** a busca do chat usa o GifSnap por padrão, sem precisar configurar nada. O GIPHY continua disponível com chave própria.
- **Links do Tenor:** o chat aceita links diretos de GIFs do Tenor (terminados em `.gif`).
- **Quem adicionou:** cada música da fila mostra em destaque "Adicionada por *nome*".

**Para quem cuida do servidor**
- Fotos: até 320 × 320 pixels e 48 KB, só JPEG, enviadas em partes pelo SignalR e reprocessadas no servidor (metadados removidos). Ficam só na memória e são servidas em `/api/rooms/{código}/photos/{id}` sem cache.
- A busca de GIFs pelo GifSnap envia o termo digitado para o serviço externo `gifsnap.com`.

---

## 15/12/2026 · Chat por sala e figurinhas (PR #1, João Daniel)

Commits `a3d4884`, `9b147cf`, `6450d71`, `64c5d8e` · merge `1f02f25`

**Para quem usa**
- **Chat por sala:** texto de até 500 caracteres, GIF ou os dois juntos. Seis reações prontas (bis, amei, hit, dj, kkk, dança) e busca de GIFs.
- **Figurinhas compartilhadas:** qualquer pessoa cria figurinhas a partir de PNG, JPG, WebP ou GIF, com recorte quadrado opcional. Elas ficam salvas para **todas as salas** e para sempre. Digite `:` no chat para buscar pelo nome ou `:nome:` para usar direto.
- **Nova tela de entrada:** apelido primeiro, depois **Criar nova sala** ou código + **Entrar na sala**.
- **Mudar apelido** sem sair da sala; o chat avisa a troca para todos.
- **Confirmação** antes de remover uma música da fila.
- **Volume individual** mudou de lugar e fica oculto nas músicas do Spotify, em vez de aparecer desativado.
- Reconexão mais confiável: ao cair e voltar, a pessoa reentra na sala sem ficar duplicada.

**Para quem cuida do servidor**
- Novas dependências: `Microsoft.Data.Sqlite` (banco das figurinhas) e `Magick.NET` (tratamento das imagens).
- As figurinhas ficam em `data/stickers.db` (SQLite). No Docker, o volume `stickers` guarda esse arquivo entre atualizações. **Não apague o volume ao atualizar**, senão as figurinhas somem.
- Envio de figurinha: até 5 MB, 4096 px por lado, 100 quadros; o servidor confere o tipo real do arquivo e reduz para no máximo 384 px.
- Opcional: chave pública do GIPHY em `GIPHY_PUBLIC_KEY` no `.env`.
- Ponto de atenção: não existe como apagar figurinhas pela interface, e o envio só passa pelo limite geral de requisições.

---

## 15/12/2026 · Host pode bloquear importação de playlist

Commit `2b94805`

- Nova permissão **📃 Playlist**, que começa liberada. O host desliga para todos no Painel do host ou para cada pessoa na lista de participantes.
- Quem está bloqueado: um link só de playlist é recusado; um link com música e playlist adiciona só a música.

---

## 15/12/2026 · Busca por nome e importação de playlist do YouTube

Commit `bc7ee40`

**Para quem usa**
- O campo de adicionar aceita o **nome da música**: aparecem 8 resultados com miniatura, canal e duração, cada um com um botão ➕. Só entram vídeos da categoria Música que permitem incorporação.
- Colar um **link de playlist** do YouTube ou do YouTube Music importa a playlist inteira, respeitando os limites da fila (200 na sala, 15 por pessoa; o host não tem o limite por pessoa). Se o link tiver música e playlist, a jam pergunta qual dos dois usar.
- Mixes automáticos do YouTube (`list=RD...`) e playlists privadas são recusados com explicação.

**Para quem cuida do servidor**
- Usa a YouTube Data API v3. A chave fica em `YOUTUBE_API_KEY` no `.env`, que não vai para o Git nem para a imagem Docker.
- Cota grátis de 10.000 unidades por dia: cada busca nova gasta cerca de 101, então o servidor limita a **90 buscas por dia** (`YouTube:BuscasPorDia`). Buscas repetidas ficam em cache por 12 horas e não gastam cota.
- Sem a chave, tudo funciona como antes, só com links.

---

## 15/12/2026 · Abrir a jam pelo nome do PC

Commit `8a283e3`

- **Problema:** músicas de gravadora (a maioria do YouTube Music) davam "erro 150 / bloqueio de incorporação". O YouTube recusa essas músicas quando a página é aberta por um IP numérico (`http://192.168.1.204:8080`).
- **Solução:** o endereço oficial passou a ser **`http://dev-fernando-pe:8080`**. Quem abre pelo IP é levado automaticamente para o nome; se o navegador não conseguir confirmar o endereço, aparece uma faixa amarela com o link.
- O endereço fica em `UrlPreferida` (variável `URL_PREFERIDA` do `docker-compose.yml`).

---

## 15/12/2026 · Correção: navegadores usando a versão antiga

Commit `3cf181a`

- **Problema:** depois de uma atualização, o controle de volume só aparecia no navegador de quem tinha baixado os arquivos novos. Os outros continuavam com o `app.js` antigo guardado no cache.
- **Solução:** o servidor agora manda o navegador sempre conferir se há versão nova (cabeçalho `Cache-Control: no-cache`), e a página recarrega sozinha quando a conexão cai e volta depois de uma atualização.
- Ao mudar `app.js` ou `style.css`, aumente o `?v=` deles no `index.html` para furar caches antigos.

---

## 15/12/2026 · Proteções contra abuso

Commit `1f02c37`

- **Por conexão:** até ~4 ações por segundo; até 5 músicas seguidas (depois 1 a cada 5 s); até 5 entradas em sala seguidas. Quem passa do limite recebe "Calma!"; quem insiste 60 vezes seguidas é desconectado.
- **Por sala:** até 50 participantes, 200 músicas na fila e 15 músicas por pessoa (exceto o host). No servidor, até 100 salas.
- **Por IP:** limite de requisições e de consultas de código de sala (contra quem fica chutando códigos), configuráveis na seção `Seguranca`.
- Validação de links, posição do player, nomes (sem caracteres invisíveis) e tamanho das mensagens (8 KB).
- Cabeçalhos básicos de segurança no navegador.
- No Docker Desktop todos chegam com o mesmo IP (o gateway do Docker), por isso os limites por IP do `docker-compose.yml` são mais folgados. Os limites por conexão valem normalmente.

---

## 15/12/2026 · Volume individual

Commit `0063cca`

- Cada pessoa ajusta o volume e o mudo do próprio player, sem mexer no volume do PC nem no dos outros. O valor fica salvo no navegador.
- Funciona no YouTube e no YouTube Music. O player do Spotify não deixa o site controlar o volume.

---

## 15/12/2026 · Jam disponível na rede

Commit `049bdb4` e configuração do servidor

- A aplicação roda em Docker (`docker compose up -d --build`) no PC `dev-fernando-pe` e fica acessível para toda a rede cabeada na porta **8080**.
- O contêiner reinicia sozinho (`restart: unless-stopped`), desde que o Docker Desktop abra junto com o Windows.
- As salas ficam na memória: cada atualização do contêiner encerra as salas abertas.
