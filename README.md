# MiusicMaster 🎧

Crie uma sala, compartilhe o código e montem a fila juntos com links do **YouTube**, **YouTube Music** e **Spotify**.

Feito em **C# / ASP.NET Core 10** com **SignalR** (tempo real) e front-end em HTML/CSS/JS puro.

O que mudou em cada atualização está no [CHANGELOG](CHANGELOG.md).

O botão **Novidades** ao lado da versão abre as notas de atualização. O navegador lembra a última versão carregada e mostra as mudanças ao abrir uma versão mais recente. Na primeira migração de uma instalação sem esse registro, quem já tem apelido salvo vê as novidades a partir da 1.3.7.

## Salas ativas

Antes de entrar, qualquer pessoa com acesso ao site vê o total de participantes e a música atual com capa e estado de reprodução em cada sala ativa. A numeração indica apenas a posição na lista. Os apelidos e as fotos aparecem dentro da sala. A prévia é atualizada a cada 10 segundos enquanto a tela de entrada está visível. No celular, deslize para o lado para ver outras salas.

Para entrar, peça o código de seis caracteres a qualquer participante. A lista pública não inclui o código, fotos, fila ou mensagens. A página usa o mesmo endereço para todas as salas. Ao recarregar, digite o código novamente.

## Rodando para desenvolver

```bash
dotnet run
```

Abra `http://localhost:5170` (porta definida em `Properties/launchSettings.json`).

## Instalar no PC

Use a opção de instalação no menu do Chrome ou Edge. Para instalar a PWA, use HTTPS na rede ou localhost no próprio servidor. A reprodução e as salas precisam de conexão com o servidor.

## Subindo na rede (Docker)

A jam da rede roda em Docker no PC `dev-fernando-pe`, na porta 8080. Endereço para divulgar: **http://dev-fernando-pe:8080**. Abra sempre pelo nome do PC, não pelo IP (veja [Limitações conhecidas](#limitações-conhecidas)).

Subir pela primeira vez, na pasta do projeto:

```bash
git pull
docker compose up -d --build
```

Para atualizar uma jam que já está no ar, siga [Atualizar o servidor](#atualizar-o-servidor): esse comando também funciona, mas substitui a imagem anterior e encerra as salas abertas sem aviso.

- Recriar o contêiner **encerra as salas abertas**. A atualização da interface é opcional enquanto a aba estiver aberta. Todos usam o mesmo servidor.
- Antes de publicar uma nova versão, incremente o número em `wwwroot/version.json` (por exemplo, de `1.0.0` para `1.0.1`) e reconstrua a imagem. Reiniciar a mesma versão mantém o botão desativado.
- Reserve o botão **Novidades** para mudanças visíveis aos participantes. Registre as mudanças administrativas na documentação interna.
- A entrada e a sala exibem a versão da aba. A jam verifica se há uma versão maior a cada minuto com a página visível, ao voltar à aba e ao reconectar. Clique em **Atualizar** para recarregar ou continue usando a interface atual. Reabrir ou recarregar a página também carrega a versão publicada.
- As figurinhas e o ranking geral ficam no volume `stickers` e sobrevivem às atualizações. Não use `docker compose down -v`, que apaga o volume.
- O contêiner volta sozinho depois de reiniciar o PC, desde que o Docker Desktop abra junto com o Windows.
- Se outro PC não conseguir abrir, libere a porta no firewall do Windows (PowerShell como administrador):
  `New-NetFirewallRule -DisplayName "MiusicMaster 8080" -Direction Inbound -Protocol TCP -LocalPort 8080 -Action Allow -Profile Any`

### Arquivo `.env`

Segredos e ajustes do servidor ficam no arquivo `.env`, na pasta do projeto. Ele não vai para o Git nem para a imagem Docker. Todas as variáveis são opcionais:

| Variável | Para que serve |
|---|---|
| `YOUTUBE_API_KEY` | Chave da YouTube Data API v3: liga a busca por nome e a importação de playlist. |
| `GIPHY_PUBLIC_KEY` | Chave pública do GIPHY para a busca de GIFs do chat. Sem ela, a busca usa o GifSnap. |
| `URL_PREFERIDA` | Endereço para onde vai quem abre pelo IP. Padrão: `http://dev-fernando-pe:8080`. |
| `PORT` | Porta publicada pelo Docker. Padrão: `8080`. |

Depois de mudar o `.env`, rode `docker compose up -d` de novo.

### Atualizar o servidor

Roteiro usado na troca da v1.1.3 para a v1.3.2. A jam continua no ar até o passo 5. Os comandos são para o PowerShell, na pasta do projeto; troque `1.3.2` pela versão de `wwwroot/version.json` e `1.1.3` pela versão que está no ar.

1. **Backup do banco** (figurinhas e ranking) e da configuração:

   ```powershell
   $bk = "D:\MiusicMaster-backups\antes-1.3.2-$(Get-Date -Format yyyyMMdd-HHmm)"
   New-Item -ItemType Directory $bk
   docker cp miusicmaster:/app/data/stickers.db "$bk\stickers.db"
   Copy-Item .env, docker-compose.yml, appsettings.json $bk
   ```

2. **Guardar a imagem atual** para poder voltar atrás:

   ```powershell
   docker tag miusicmaster:latest miusicmaster:rollback-1.1.3
   ```

3. **Construir a nova imagem** sem tocar no contêiner que está no ar:

   ```powershell
   git pull
   docker build -t miusicmaster:1.3.2 .
   ```

4. **Testar na porta 8081** com uma cópia do banco num volume separado. `UrlPreferida` vazio evita que a página de teste leve para o endereço oficial:

   ```powershell
   docker volume create miusicmaster_stickers_teste
   docker run --rm -v miusicmaster_stickers_teste:/app/data -v "${bk}:/bk:ro" --entrypoint sh miusicmaster:1.3.2 -c "cp /bk/stickers.db /app/data/"
   docker run -d --name miusicmaster-teste -p 8081:8080 -v miusicmaster_stickers_teste:/app/data -e UrlPreferida= miusicmaster:1.3.2
   ```

   Abra `http://localhost:8081`, confira a versão no rodapé, crie uma sala e mande uma figurinha no chat. Depois, pare o teste com `docker stop miusicmaster-teste`.

5. **Conferir se há salas abertas.** A troca encerra todas elas:

   ```powershell
   curl.exe -s http://localhost:8080/api/rooms
   ```

   `[]` quer dizer que não há ninguém. Se houver sala, combine o horário com quem está nela ou espere a música acabar.

6. **Trocar**, mantendo `.env`, porta e volume:

   ```powershell
   docker tag miusicmaster:1.3.2 miusicmaster:latest
   docker compose up -d --no-build
   ```

7. **Validar:** `http://dev-fernando-pe:8080/version.json` mostra a versão nova, `/api/stickers/` lista as figurinhas e uma sala nova conecta e recebe mensagens no chat.

**Voltar para a versão anterior**, se algo der errado:

```powershell
docker tag miusicmaster:rollback-1.1.3 miusicmaster:latest
docker compose up -d --no-build
```

Versões novas só acrescentam tabelas ao `stickers.db`, e as antigas ignoram o que não conhecem, então o banco não precisa voltar. Se precisar restaurar o backup, pare o contêiner com `docker stop miusicmaster` e copie o arquivo de volta com `docker cp "$bk\stickers.db" miusicmaster:/app/data/stickers.db` antes de ligar de novo com `docker start miusicmaster`.

Não apague as imagens `rollback-*` nem o volume de teste sem necessidade. Nunca use `docker compose down -v`.

## Chat da sala

Abra **Sons** no menu do chat para ouvir a prévia, enviar um efeito ou salvar um trecho de até cinco segundos para todas as salas. Cole o link da página de um som do [Myinstants](https://www.myinstants.com/pt/index/br/), use um arquivo de áudio ou grave com o microfone em HTTPS ou localhost, com permissão do navegador. O atalho `/som nome_do_som` também funciona. O volume e o silêncio dos efeitos ficam no botão de áudio do chat. O host controla se a sala pode disparar efeitos. O intervalo é de 15 segundos por participante e três segundos na sala.

### Administração de mídias

Abra **Administração** no lobby ou acesse `/midias.html`. A página solicita a senha mestre antes de mostrar os itens. Os itens novos registram o apelido usado na criação. O criador pode apagar o próprio som no painel **Sons** ou selecionar a própria figurinha e usar **Excluir da galeria** durante a participação em que criou o item. Ao sair ou iniciar outra sessão, a exclusão passa a depender do administrador. A edição administrativa muda o nome exibido sem trocar os endereços já usados no chat.

Use HTTPS ou abra a página localmente no servidor. No Docker, configure a senha mestre em `MEDIA_ADMIN_PASSWORD` no `.env`. Em uma instalação local, o servidor também aceita o verificador provisionado em `data/media-admin.sha256`. A aplicação não oferece edição da senha. Sessões administrativas duram 15 minutos e **Sair da administração** encerra a sessão.

**Salas abertas** · A administração mostra o código de cada sala, o host e os participantes conectados. Clique no IP para cadastrar um nome de máquina. Se houver nome cadastrado, a lista mostra o nome e você pode clicar nele para editar e consultar o IP original. O cadastro fica salvo para futuras conexões com aquele IP. Use **Atualizar** para consultar a situação atual.

**Máquinas cadastradas** · A administração lista os nomes e IPs salvos, inclusive quando as máquinas estão fora das salas. Use **Cadastrar máquina** para informar o IP e o nome antes da primeira conexão. É possível editar ou remover cada cadastro. Ao remover, as salas passam a mostrar o IP naquela conexão.

O botão de áudio ao lado de **Chat** abre os controles de som. Em **Notificações**, ajuste o volume ou desligue o som de novas mensagens de outras pessoas. Em **Efeitos sonoros**, faça o mesmo com os sons enviados ao chat. Os dois começam ligados, são independentes do volume da música e ficam salvos no navegador. O histórico, os próprios envios, avisos da sala, reações e votos não tocam o alerta.

- **Responder** · Use a seta ↩ na mensagem. Clique na citação para localizar o original. Se ele for apagado ou sair do histórico, a citação perde o conteúdo.
- **Mencionar** · Digite @ e escolha um nome com o mouse ou as setas e Enter. Quem for mencionado recebe um aviso dentro do aplicativo e vê a mensagem destacada. Apelidos iguais recebem o mesmo destaque.
- **Enquete** · No menu ao lado do campo de mensagem, escolha **Enquete**. Escreva a pergunta e de duas a cinco opções diferentes. Cada navegador tem um voto, mesmo com várias abas. Escolha outra opção para trocar ou repita a mesma para retirar. Só quem criou a enquete pode encerrá-la, durante a participação original. Os votos continuam no placar após a saída. Se o autor sair ou reconectar, a enquete continua aberta até sair das últimas 200 mensagens ou a sala acabar.
- **Imagem** · Arraste um arquivo para o chat ou cole com Ctrl + V. Confira a prévia, acrescente uma legenda se quiser e envie. Para trocar a imagem, solte outra no chat. Clique na imagem enviada para ampliar. **Transformar em figurinha** abre o editor e **Salvar** publica uma cópia para todas as salas.

O navegador aceita PNG, JPG e WebP de até 10 MB e reduz a imagem para WebP de até 1600 px no maior lado e 500 KB. Há um intervalo de 3 segundos entre envios de imagem. A leitura exige participação na sala. O arquivo temporário é removido quando o envio é apagado, sai das últimas 200 mensagens ou a sala é encerrada.

Todos os participantes podem enviar texto de até 500 caracteres, GIF ou ambos. O campo cresce até seis linhas. **Enter** envia e **Shift + Enter** insere uma quebra de linha. Clique em **GIFs e figurinhas**, escolha uma reação e pressione **Enviar**. Antes do envio, use **Trocar GIF** ou **Remover** sem perder a legenda. Quem entra na sala vê as últimas 200 mensagens. O histórico fica em memória até a saída do último participante ou o reinício do servidor.

Use **Ampliar** para ler a conversa em uma janela maior e **Reduzir** ou Esc para voltar à sala. **Participantes** abre a lista sobre o chat. Clique fora ou pressione Esc para recolher. A lixeira permite apagar o próprio envio após confirmação. O texto e a mídia dão lugar ao aviso “Mensagem apagada” para toda a sala. A figurinha original continua na galeria. O vínculo com o autor vale para a participação atual e muda ao sair ou reconectar.

O seletor mostra seis reações locais e GIFs em alta. Digite um termo para pesquisar no próprio chat. A busca envia o termo ao [GifSnap](https://gifsnap.com/docs) por padrão. Para usar o GIPHY, configure uma [chave pública do GIPHY](https://developers.giphy.com/dashboard/) em `Giphy__PublicKey` antes de rodar o servidor ou em `GIPHY_PUBLIC_KEY` no arquivo `.env` do Docker Compose. A chave fica visível no navegador. O chat também aceita links diretos de imagens do Tenor com final `.gif`.

### Figurinhas compartilhadas

A galeria consulta nomes em páginas de 18 ao abrir, buscar ou rolar. A grade mantém na tela somente as linhas próximas da área visível. Miniaturas estáticas WebP de até 128 px são geradas no primeiro acesso e guardadas na tabela `StickerThumbnails` no mesmo banco. O original, inclusive animado, aparece na prévia e no chat. A rota que lista todos os nomes continua disponível para versões anteriores.

Qualquer participante pode clicar em **GIFs e figurinhas** → **Figurinhas**, escolher **+ Criar** e selecionar PNG, JPG, WebP ou GIF. Confira a prévia, marque o recorte quadrado central se quiser e escolha um nome único. **Salvar** publica a figurinha na galeria de todas as salas e a seleciona no rascunho. Para mandar no chat, pressione **Enviar**. Digite `:` para buscar pelo nome ou `:nome:` para selecionar diretamente.

O navegador recorta e reduz imagens estáticas antes de enviar. A figurinha salva tem até 384 pixels por lado. O servidor aceita até 5 MB, 4096 pixels por lado, 100 quadros e 20 milhões de pixels somados entre os quadros. Para animações acima desses limites, navegadores com ImageDecoder podem reduzir o arquivo e amostrar os quadros antes do envio. Essa conversão usa gifenc 1.0.3 (licença MIT em wwwroot/vendor/gifenc).

A galeria é compartilhada entre as salas desta instalação. O apelido usado na criação aparece na administração.

A galeria e o ranking geral usam o mesmo SQLite em `data/stickers.db`. O aplicativo cria as tabelas automaticamente. Para mudar a pasta, configure `StickerDirectory`. No Docker Compose, o volume `stickers` mantém os dados em `/app/data` entre recriações do contêiner. Preserve esse volume ao atualizar.

## Como funciona

1. **Criar nova sala** → digite seu apelido e clique nesse botão para ser o **host**. Para entrar em uma sala existente, informe o apelido e o código de seis caracteres e clique em **Entrar na sala**.
2. **Convidar** → dentro da sala, use **Copiar código** e envie o código apenas a quem deseja convidar. Links antigos abrem a tela inicial sem preencher o código.
3. **Adicionar música** → digite o nome da música e escolha nos resultados (veja [Busca por nome](#busca-por-nome-e-importação-de-playlist-youtube)) ou cole um link no campo. Aceita:
   - `youtube.com/watch?v=…`, `youtu.be/…`, `youtube.com/shorts/…`
   - `music.youtube.com/watch?v=…`
   - `open.spotify.com/track|album|playlist|episode/…` e `spotify:track:…`
4. A primeira música começa a tocar; as demais entram na fila. Quando termina, avança sozinha.

Use **Mudar apelido** para escolher outro nome dentro da sala. A lista de participantes é atualizada sem aviso no chat. Mensagens anteriores mantêm o apelido usado no envio.

Em **Participantes → Minha foto**, escolha uma imagem, confira o recorte central e clique em **Salvar**. Clique no nome ou na miniatura de alguém com foto para ampliá-la. A foto é estática, tem até 320 × 320 pixels e 48 KB e fica apenas na memória durante a participação na sala. Ao sair, a foto é descartada. O navegador tenta restaurá-la em reconexões automáticas.

### Permissões

**Palco da sala** · O gato canta com o robô no teclado, o sapo na bateria, a joaninha no pandeiro, a coelha na guitarra, o pinguim nas maracas e a criatura peluda no saxofone. O palco começa visível e o host pode ocultá-lo para todos em **Mostrar banda na sala**. Clique nos músicos para animar a banda ou nas caixas de som para fazê-las pulsar. Quando os dislikes superam os likes, o palco fica vermelho e cada clique em um músico joga lixo nele. O empate encerra a vaia. Dá para animar vários ao mesmo tempo, inclusive com a fila vazia. Durante o show, notas amarelas acompanham seus toques e notas rosas aparecem quando outra pessoa clica. Com o teclado, use Tab e Espaço. A animação respeita a preferência de movimento reduzido.

**Reações** · Use 👍 ou 👎 na música atual. Clique novamente para retirar ou escolha a outra reação para trocar. As outras pessoas veem os totais e o emoji, sem o nome de quem reagiu. O placar ao vivo considera as pessoas conectadas e zera a cada reprodução. Abas do mesmo navegador dividem uma única reação.

**Ranking geral** · Ao lado de **Fila**, abra **Mais curtidas** ou **Mais rejeitadas**. Cada lista mostra até 15 músicas com pelo menos uma reação daquele tipo, em ordem decrescente. A mesma música pode aparecer nas duas. O ranking soma reações de todas as salas e sobrevive ao encerramento delas. Em empate, vem primeiro a faixa cadastrada antes no ranking. **Colocar na fila** usa as permissões e os limites normais e atribui a nova inclusão a quem clicou.

O ranking conta o voto mais recente de cada navegador por música. Um cookie anônimo de um ano mantém o voto associado ao navegador, inclusive ao voltar com outro apelido ou entrar em outra sala. Trocar ou retirar a reação corrige os totais. Os pontos já registrados antes desse controle continuam no ranking. O pulo por dislikes usa as reações da reprodução atual, e o destaque **DJ da sala** acumula as curtidas recebidas na sala até ela fechar.

**Top da semana** · Mostra as 15 músicas com mais curtidas em todas as salas desde segunda-feira às 00h de Brasília. Para cada navegador e música, vale a reação mais recente naquela semana. A semana começa do zero e o ranking geral mantém os votos acumulados. A opção **Colocar na fila** também funciona aqui.

**Modo Resenha** · No painel, o host pode ativar o sorteio automático e escolher o ranking geral (padrão) ou o da semana. Quando a fila termina, a sala sorteia entre todas as faixas com mais curtidas do que dislikes no ranking escolhido. Cada ranking tem uma rodada própria na sala e cada faixa sai uma vez por rodada. A rodada semanal reinicia junto com o ranking da semana, às segundas-feiras à 0h de Brasília. Se nenhuma faixa estiver elegível, a sala aguarda uma inclusão manual ou uma troca de ranking. Desligar o modo preserva a música atual e o progresso das rodadas. Faixas automáticas não dão títulos a ninguém.

**Descobrir semelhantes** · O host pode mostrar para a sala sugestões de faixas novas com miniaturas e links para o YouTube. Quem tem permissão para adicionar músicas pode usar **Adicionar à fila** em cada sugestão. Se a sala estiver sem música, a faixa começa a tocar ao ser adicionada. A busca usa os tópicos e, quando faltam tópicos, os artistas das faixas mais bem votadas no ranking escolhido. Faixas já avaliadas, na fila ou no histórico recente da sala ficam fora das próximas sugestões. A busca é atualizada periodicamente enquanto ativa. Se a busca estiver indisponível ou não encontrar opções, a sala usa o sorteio do ranking ao fim da fila.

**Roleta musical** · O host sorteia uma pessoa com permissão e espaço para adicionar músicas, incluindo o próprio host. A próxima inclusão dessa pessoa passa à frente da fila sem interromper a reprodução. Em playlists, só a primeira faixa ganha prioridade. O host pode cancelar o sorteio. Se a pessoa sair ou perder a permissão, a prioridade expira.

**Reações no chat** · Use o botão ☺+ para escolher um emoji em mensagens, GIFs e figurinhas. Escolha outro para trocar ou repita o mesmo para retirar. A sala vê os totais. Cada pessoa pode apagar as próprias mensagens, e o host pode apagar as de qualquer pessoa da sala. Apagar a mensagem também remove as reações.

**Títulos da sessão** · Abra a seção abaixo das abas da fila para acompanhar quem lidera em curtidas recebidas (DJ Supremo), músicas puladas automaticamente por rejeição (Inimigo do Bom Gosto) e dislikes recebidos (Rei do Dislike). O placar fica na memória da sala.

**Pulo automático** · Ativo por padrão. A música avança quando pelo menos 60% dos participantes presentes dão 👎. Por exemplo, 3 de 4 ou 6 de 10. O host pode desativar essa regra no painel.

O botão **⏭** permite pular a própria música, mesmo sem a permissão geral para avançar. Mudar de apelido mantém essa opção. Sair e entrar novamente cria uma nova participação.

Para pedir o avanço de outra faixa, use 👎. Abaixo das reações, veja quantos dislikes ainda faltam. O cálculo inclui o host e arredonda para cima. Em uma sala de três pessoas, por exemplo, dois dislikes equivalem a 66,7%, então são necessários três.

| Permissão | O que libera |
|---|---|
| ➕ Adicionar | colocar músicas na fila |
| 🗑 Remover | tirar músicas dos outros e reordenar |
| ⏯ Controlar | tocar, pausar e avançar no tempo |
| ⏭ Pular | pular e escolher a próxima |
| 📃 Playlist | importar uma playlist inteira de uma vez (começa liberada; o host pode bloquear) |

- O **host** tem todas as permissões, sempre.
- No **Painel do host** você define as permissões padrão de quem entra.
- Na lista de participantes o host liga/desliga cada permissão por pessoa, pode **expulsar** e **transferir o host**.
- Qualquer um pode remover a própria música da fila.
- Se o host sai, o participante mais antigo vira host automaticamente.

### 👑 Golpe de Estado

Se o host continua conectado, mas está ausente, abra **Participantes → Golpe de Estado** e confirme. Você se candidata a host e já começa com um voto. A sala tem dois minutos para apoiar a proposta acima do chat. Cada pessoa pode retirar o próprio apoio e quem iniciou pode cancelar. Só uma votação fica aberta por vez. Cada pessoa pode iniciar uma proposta a cada dois minutos.

Abas do mesmo navegador contam como uma pessoa só: têm um voto, somam um no total de presentes e dividem os intervalos de propostas e de efeitos sonoros. Outro navegador, outro perfil do Chrome ou uma janela anônima ainda contam como outra pessoa.

É preciso atingir 60% dos presentes, excluindo o host atual do cálculo e da votação, com arredondamento para cima. Com dez pessoas, são necessários seis apoios entre os nove aptos. A quantidade necessária acompanha as entradas e saídas. Se o candidato sair ou o host mudar, a votação termina. Com a aprovação, o novo host assume os controles e o anterior volta às permissões padrão da sala.

### 🟥 Cartão vermelho

Em **Participantes**, escolha **Cartão vermelho** na pessoa desejada. A proposta dura dois minutos e exige 60% dos presentes, arredondados para cima. A pessoa indicada fica fora do cálculo e da votação. O host pode votar se outra pessoa for o alvo. O voto inicial já conta. Só pode haver uma votação de moderação por vez.

A aprovação suspende por cinco minutos a inclusão de músicas por link, busca, playlist, histórico e ranking. O restante das permissões continua igual. O cartão acompanha o navegador na mesma sala durante esse prazo, em todas as abas e inclusive após recarregar ou trocar de apelido. A identificação é pelo mesmo cookie anônimo dos votos, sem conta ou registro permanente.

### Busca por nome e importação de playlist (YouTube)

Com a chave da YouTube Data API configurada, o campo de adicionar aceita também o **nome da música**: aparece uma lista de resultados (só vídeos da categoria Música que permitem incorporação) com a duração, e cada um tem um botão ➕.

Colar um **link de playlist** do YouTube ou do YouTube Music (`...playlist?list=...`) importa a playlist inteira, respeitando os limites da fila. Se o link tiver música e playlist (`watch?v=...&list=...`), a jam pergunta se é para importar tudo ou só a música. Mixes automáticos (`list=RD...`) e playlists privadas não podem ser importados.

**Configurar a chave:** crie um projeto no Google Cloud, ative a *YouTube Data API v3*, gere uma chave de API e coloque no arquivo `.env` (na pasta do projeto, fora do Git):

```
YOUTUBE_API_KEY=sua-chave
```

A cota grátis é de 10.000 unidades por dia: cada busca nova gasta ~101 (dá umas 90 buscas por dia; buscas repetidas vêm do cache por 12 h) e cada 50 músicas de playlist gastam 1. O limite diário de buscas fica em `YouTube:BuscasPorDia` (padrão 90). Sem a chave, a jam funciona como antes, só com links.

### Vídeo compacto

Passe o mouse sobre o vídeo do YouTube para mostrar **Reduzir vídeo** ou **Ampliar vídeo** no canto superior direito. O controle também aparece pelo teclado e fica visível em telas de toque. O vídeo continua tocando e a preferência de tamanho fica salva no navegador.

### Volume individual

Abaixo do player, cada pessoa pode ajustar o volume de 0 a 100% ou silenciar o próprio áudio. O valor fica salvo no navegador. O controle funciona no YouTube e YouTube Music. No Spotify, ele fica oculto e o ajuste é feito no dispositivo.

### Proteções contra abuso

- **Por navegador**, o servidor pausa a entrada após 5 códigos incorretos por 30 segundos, após 10 por 2 minutos, após 15 por 10 minutos e a partir de 20 por 30 minutos a cada novo erro. Tentar durante a pausa não prolonga o prazo. A contagem expira após uma hora sem erros ou ao reiniciar o servidor. Um cookie anônimo válido por um dia identifica o navegador entre abas e reconexões. Outros perfis e navegadores têm contagens separadas, mesmo no mesmo IP.
- **Por conexão** (vale em qualquer lugar): até ~4 ações por segundo, até 5 músicas seguidas (depois 1 a cada 5 s) e até 5 entradas em sala seguidas. Quem passa do limite recebe um aviso "Calma!"; quem insiste 60 vezes seguidas é desconectado.
- **Por sala**: até 50 participantes, 200 músicas na fila e 15 músicas na fila por pessoa (o host não tem esse limite). No servidor todo, até 100 salas.
- **Por IP** (seção `Seguranca` do `appsettings.json`) há limites de conexões abertas e requisições por minuto. No Docker Desktop todo mundo chega com o mesmo IP, por isso o `docker-compose.yml` usa valores mais folgados.
- Entradas validadas: links de até 500 caracteres, posição do player válida, nomes sem caracteres invisíveis, mensagens de até 8 KB e respostas do YouTube/Spotify com tamanho limitado.

### Sincronização

O player do host é a fonte da verdade: ele avisa o fim da faixa e envia a posição a cada 4 s. Os demais corrigem o próprio player se a diferença passar de ~2,5 s.

## Estrutura

```
Program.cs                      – configuração, limites, SignalR, arquivos estáticos e rotas /api
Hubs/JamHub.cs                  – métodos chamados pelo cliente e eventos enviados
Models/Models.cs                – Room, Participant, Track, Permissions, ChatMessage, DTOs
Services/RoomManager.cs         – salas em memória, fila, chat, reações e regras de permissão
Services/HubRateLimitFilter.cs  – limite de chamadas por conexão e de conexões por IP
Services/MusicLinkParser.cs     – reconhece links e playlists do YouTube / YT Music / Spotify
Services/MetadataService.cs     – título/thumbnail via oEmbed (sem chave de API)
Services/MyInstantsImporter.cs  – busca o áudio de um link do Myinstants para o painel Sons
Services/YouTubeDataService.cs  – busca por nome e leitura de playlists (YouTube Data API)
Models/MusicRatings.cs          – reações da música atual, placar e títulos da sessão
Services/JamDatabase.cs         – conexão com o SQLite compartilhado (data/stickers.db)
Services/StickerStore.cs        – figurinhas no SQLite
Services/RankingStore.cs        – ranking geral e top da semana no mesmo SQLite
Services/StickerEndpoints.cs    – rotas /api/stickers (listar, ler, criar)
Services/RoomEntryGuard.cs      – pausa progressiva após códigos de sala errados (cookie anônimo)
wwwroot/index.html, style.css   – página e visual
wwwroot/app.js                  – conexão, sala, fila, players, volume, busca e controles de reprodução
wwwroot/chat.js                 – chat, GIFs, figurinhas, reações e apagar mensagens
wwwroot/ratings.js              – reações na música, rankings, top da semana, Resenha e roleta
wwwroot/stickers.js             – galeria e criação de figurinhas
wwwroot/sticker-resize.js       – redução de imagens/animações no navegador (usa vendor/gifenc)
wwwroot/photos.js               – foto de perfil temporária
wwwroot/install.js, sw.js       – instalação como app (PWA) e tela sem conexão
wwwroot/manifest.webmanifest    – nome e ícones do app instalado
wwwroot/version.json            – versão publicada; aumente antes de cada atualização
wwwroot/gifs/                   – as seis reações prontas do chat
```

## Limitações conhecidas

- **Spotify** toca via embed oficial: sem login no Spotify no navegador, toca só a prévia de 30 s; logado (Premium), toca inteira. Não há API de volume no embed.
- **YouTube Music** não tem player incorporável; o link é tocado pelo player do YouTube (mesmo vídeo/áudio).
- Vídeos com incorporação bloqueada pelo dono são pulados automaticamente.
- **Abra a jam pelo nome do PC, não pelo IP.** O YouTube recusa músicas de gravadora (erro 150, comum no YouTube Music) quando a página é aberta por um IP como `http://192.168.1.204:8080`; pelo nome (`http://nome-do-pc:8080`) elas tocam. Defina o endereço em `UrlPreferida` (no `docker-compose.yml`, variável `URL_PREFERIDA`): quem abrir pelo IP é levado para ele, ou vê um aviso com o link quando o navegador não consegue confirmar o endereço.
- Navegadores exigem um clique para liberar áudio; o botão "Entrar na jam" cuida disso.
- Salas vivem em memória. Reiniciar o servidor encerra as salas, mas preserva as figurinhas e o ranking geral. Quedas de conexão fazem o cliente reentrar na sala com o mesmo nome (o host pode mudar nesse intervalo).
