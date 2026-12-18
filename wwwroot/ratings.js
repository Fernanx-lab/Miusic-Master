function initRatings() {
  const like = $('#like'), dislike = $('#dislike'), auto = $('#auto-dislikes');
  const lists = $('#music-lists'), ranking = $('#ranking'), info = $('#ranking-info');
  let selection = 'queue', trackId, participant, choice = 0;
  let timer, request = 0, lastRevision, mayAdd;

  function paint() {
    const totals = state.reactions;
    dance.setBooing(!!trackId && totals.dislikes > totals.likes);
    const hint = $('#dislike-hint');
    hint.hidden = !trackId;
    const remaining = state.dislikesNeeded - totals.dislikes;
    hint.textContent = !state.autoSkipDislikes ? 'Pulo automático desativado pelo host.'
      : remaining <= 0 ? 'Pulando por rejeição…'
      : (remaining === 1 ? 'Falta 1' : 'Faltam ' + remaining) +
        ' 👎 para pular (' + totals.dislikes + ' de ' + state.dislikesNeeded + ' · 70% da sala).';
    like.querySelector('span').textContent = totals.likes;
    dislike.querySelector('span').textContent = totals.dislikes;
    like.setAttribute('aria-label', 'Curtir, ' + totals.likes + ' curtidas');
    dislike.setAttribute('aria-label', 'Não curtir, ' + totals.dislikes + ' dislikes');
    like.setAttribute('aria-pressed', String(choice === 1));
    dislike.setAttribute('aria-pressed', String(choice === -1));
    const { dj, mostDisliked, mostRejected } = totals.awards;
    $('#room-dj').hidden = !dj;
    $('#room-dj bdi').textContent = dj?.name || '';
    $('#room-dj span').textContent = dj ? '· ' + dj.points + ' 👍' : '';
    const awards = [
      ['👑 DJ Supremo', dj, 'Curtidas recebidas'],
      ['🍅 Inimigo do Bom Gosto', mostRejected, 'Músicas puladas por rejeição'],
      ['💀 Rei do Dislike', mostDisliked, 'Dislikes recebidos']
    ];
    $('#award-list').replaceChildren(...awards.map(([title, winner, rule]) => {
      const item = document.createElement('li');
      const label = document.createElement('strong'), detail = document.createElement('span');
      label.textContent = title;
      detail.textContent = winner ? winner.name + ' · ' + rule + ' (' + winner.points + ')' : rule + ' · Em disputa';
      item.append(label, detail);
      return item;
    }));
    if (lastRevision !== totals.revision || mayAdd !== can('addTracks')) {
      lastRevision = totals.revision;
      mayAdd = can('addTracks');
      if (selection !== 'queue' && !timer) timer = setTimeout(loadRanking, 350);
    }
  }

  function render() {
    if (participant !== myId || trackId !== state.current?.id) {
      participant = myId;
      trackId = state.current?.id;
      choice = 0;
    }
    $('#reactions').hidden = !trackId;
    auto.checked = state.autoSkipDislikes;
    $('#resenha').checked = state.resenha;
    $('#queue-empty').hidden = !!state.queue.length || state.resenha;
    const status = $('#resenha-status');
    status.hidden = !state.resenha;
    status.textContent = trackId ? '🎲 Resenha ativa · Sorteio ao fim da fila.'
      : '🎲 Sem outra música disponível no ranking. Adicione uma faixa para continuar.';
    const winner = state.participants.find(p => p.id === state.rouletteWinner);
    $('#roulette-winner').hidden = !winner;
    $('#roulette-winner').textContent = winner ? '🎰 ' + (winner.id === myId
      ? 'Sua vez! Adicione uma música para tocar a seguir.'
      : winner.name + ' ganhou a roleta e escolhe a próxima música!') : '';
    $('#roulette').textContent = winner ? 'Cancelar sorteio' : '🎰 Girar roleta musical';
    paint();
  }

  function receive(totals, reaction) {
    if (!state?.current || state.current.id !== totals.trackId || totals.revision <= state.reactions.revision) return;
    state.reactions = totals;
    paint();
    if (!reaction || document.hidden || matchMedia('(prefers-reduced-motion: reduce)').matches) return;
    const button = reaction === 1 ? like : dislike;
    if (button.querySelectorAll('.floating-reaction').length >= 5) return;
    const icon = document.createElement('span');
    icon.className = 'floating-reaction';
    icon.setAttribute('aria-hidden', 'true');
    icon.textContent = reaction === 1 ? '👍' : '👎';
    icon.style.setProperty('--drift', (Math.random() * 44 - 22) + 'px');
    icon.onanimationend = () => icon.remove();
    button.append(icon);
  }

  async function react(value) {
    const id = trackId, sender = myId;
    if (!id || like.disabled) return;
    const next = choice === value ? 0 : value;
    like.disabled = dislike.disabled = true;
    try {
      await invoke('React', id, next);
      if (sender !== myId || trackId !== id) return;
      choice = next;
      paint();
    } catch { /* invoke exibe o erro */ }
    finally { like.disabled = dislike.disabled = false; }
  }
  like.onclick = () => react(1);
  dislike.onclick = () => react(-1);
  $('#resenha').onchange = async e => {
    const box = e.currentTarget;
    box.disabled = true;
    try { await invoke('SetResenha', box.checked); }
    catch { box.checked = !!state?.resenha; }
    finally { box.disabled = false; }
  };
  $('#roulette').onclick = async e => {
    const button = e.currentTarget;
    button.disabled = true;
    try { await invoke('Roulette', !state.rouletteWinner); }
    catch { /* invoke exibe o erro */ }
    finally { button.disabled = false; }
  };
  auto.onchange = async () => {
    auto.disabled = true;
    try { await invoke('SetAutoSkipDislikes', auto.checked); }
    catch { auto.checked = !!state?.autoSkipDislikes; }
    finally { auto.disabled = false; }
  };

  function select(value) {
    clearTimeout(timer);
    timer = null;
    request++;
    selection = value;
    for (const button of lists.querySelectorAll('button'))
      button.setAttribute('aria-pressed', String(button.dataset.list === value));
    $('#queue-view').hidden = value !== 'queue';
    $('#ranking-view').hidden = value === 'queue';
    ranking.replaceChildren();
    if (value !== 'queue') {
      info.textContent = 'Carregando ranking…';
      loadRanking();
    }
  }
  lists.onclick = e => {
    const button = e.target.closest('button');
    if (button) select(button.dataset.list);
  };
  function refreshGlobal() {
    if (selection !== 'queue' && !document.hidden && !timer && conn?.state === 'Connected') loadRanking();
  }
  setInterval(refreshGlobal, 15000);
  document.addEventListener('visibilitychange', refreshGlobal);

  async function loadRanking() {
    timer = null;
    const id = ++request, liked = selection === 'likes', weekly = selection === 'week';
    try {
      const rows = weekly ? await invoke('WeeklyRanking') : await invoke('Ranking', liked);
      if (request !== id) return;
      info.textContent = weekly
        ? (rows.length ? 'Top 15 por curtidas · Desde segunda-feira, 0h de Brasília · Todas as salas' : 'Ainda não há curtidas nesta semana.')
        : rows.length ? 'Top 15 geral · Reações acumuladas em todas as salas'
        : liked ? 'Ainda não há músicas com curtidas no ranking geral.' : 'Ainda não há músicas com dislikes no ranking geral.';
      ranking.replaceChildren(...rows.map(({ track, likes, dislikes }, index) => {
        const item = trackItem(track, index + 1, can('addTracks')
          ? '<button class="btn tiny">Colocar na fila</button>' : '');
        item.querySelector('.added-by').textContent = '👍 ' + likes + '   👎 ' + dislikes;
        const add = item.querySelector('button');
        if (add) add.onclick = async () => {
          add.disabled = true;
          try {
            if (weekly) await invoke('QueueWeekly', track.id);
            else await invoke('QueueRanked', track.id, liked);
            toast('Música adicionada!');
          } catch { /* invoke exibe o erro */ }
          finally { add.disabled = false; }
        };
        return item;
      }));
    } catch {
      if (request === id) info.textContent = 'Não foi possível carregar. Clique no ranking para tentar novamente.';
    }
  }

  function clear() {
    $('#awards').open = false;
    select('queue');
    participant = trackId = lastRevision = null;
    choice = 0;
  }
  return { receive, render, clear };
}
