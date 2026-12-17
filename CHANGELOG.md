# Registro de mudanças

Todas as mudanças do MiusicMaster, da mais nova para a mais antiga. Cada item diz o que mudou para quem usa a jam e, quando importa, o que muda para quem cuida do servidor.

Detalhes de uso de cada recurso estão no [README](README.md).

---

## Em desenvolvimento

- 💬 O campo de mensagem cresce até seis linhas. Enter envia, Shift + Enter quebra a linha e um único botão abre GIFs e figurinhas.
- 🔒 **Proteção do código da sala** após cinco erros, a entrada fica pausada por 30 segundos. O aviso mostra quanto esperar, e a pausa aumenta se os erros continuarem.
- 🎲 **Modo Resenha** sorteia uma das mais curtidas quando acaba a fila.
- 🏆 **Top da semana** mostra as 15 músicas com mais curtidas desde segunda-feira, à meia-noite de Brasília.
- 🎰 **Roleta musical** dá prioridade à próxima música de um participante sorteado.
- 😂 **Reações no chat** permitem reagir a mensagens, GIFs e figurinhas.
- 🏅 **Títulos da sessão** destacam o DJ Supremo, o Inimigo do Bom Gosto, o Fiscal da Playlist e o Rei do Dislike.
- A sala ganhou reações na música atual e destaque de DJ. O ranking geral mantém as pontuações de todas as salas no SQLite e mostra até 15 músicas por categoria. Cada faixa pode voltar à fila.
- Por padrão, a música avança com 70% de dislikes. O host pode desligar essa regra separadamente da votação.
- A barra de progresso e o tempo decorrido continuam atualizando após clicar na barra sem permissão de controle ou trocar de faixa.
- Quando alguém sai, o chat exibe “Fulano abandonou os coleguinhas” com o apelido da pessoa.
- Quem adicionou a música atual pode pulá-la sem esperar pelos votos, mesmo com a votação desativada.
- O campo de mensagem do chat ficou maior no computador e no celular.
- A tela de entrada mostra as salas ativas, o total de pessoas e a música atual com miniatura. Os participantes só são identificados dentro da sala.
- A entrada exige o código compartilhado por um participante. O aplicativo deixou de incluir o código em URLs e nos registros de criação de sala e importação de playlist. Fotos e envio de figurinhas usam uma credencial temporária individual.
- A versão aparece na entrada e na sala. O botão **Atualizar** fica ativo quando há uma versão mais recente e substitui o recarregamento automático.
- Cada participante pode minimizar o vídeo do YouTube sem interromper a música. O navegador lembra a escolha.
- O botão **Instalar no PC** abre a instalação da PWA ou mostra as instruções para o navegador.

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
