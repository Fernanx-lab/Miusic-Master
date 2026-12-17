function initChat() {
  const log = $('#chat-log'), more = $('#chat-new');
  const form = $('#chat-form'), input = $('#chat-text');
  const toggle = $('#gif-toggle'), picker = $('#gif-picker'), preview = $('#gif-preview');
  const search = $('#gif-search'), grid = $('#gif-grid'), status = $('#gif-status');
  const credit = $('#gif-credit'), expand = $('#chat-expand');
  const dialog = $('#chat-dialog'), card = $('.chat');
  const people = $('#participants');
  document.addEventListener('pointerdown', e => {
    if (people.open && !people.contains(e.target)) people.open = false;
  });
  document.addEventListener('keydown', e => {
    if (e.key !== 'Escape' || !people.open || $('#photo-dialog').open) return;
    e.preventDefault();
    people.open = false;
    people.querySelector('summary').focus();
  });
  people.ontoggle = () => { if (people.open && !picker.hidden) showPicker(false); };
  const historyLimit = 200;
  const tenorGif = /^https:\/\/media[0-9]?\.tenor\.com\/[A-Za-z0-9_-]+\/[A-Za-z0-9_%-]+\.gif$/;
  const reactions = [
    ['bis', 'Bis, de novo'], ['amei', 'Amei, amor'], ['hit', 'Hit, sucesso'],
    ['dj', 'DJ, aumenta'], ['kkk', 'KKK, risada'], ['danca', 'Dança, festa']
  ];
  let key = '', timer, request, selected = null;
  let stickers = [], stickerMode = false, shortcut = '';
  function fitDraft() {
    if (CSS.supports('field-sizing', 'content')) return;
    input.style.height = 'auto';
    input.style.height = (input.scrollHeight + 2) + 'px';
  }
  let formWidth = 0;
  new ResizeObserver(([entry]) => {
    const { width, height } = entry.contentRect;
    if (!width) return;
    card.style.setProperty('--draft-height', height + 'px');
    if (width !== formWidth) {
      formWidth = width;
      fitDraft();
    }
  }).observe(form);
  const closeCreator = initStickerCreator(sticker => {
    stickerAdded(sticker);
    selectMedia(sticker.url, ':' + sticker.name + ':');
  });

  function stickerAdded(sticker) {
    if (stickers.some(item => item.name === sticker.name)) return;
    stickers.unshift(sticker);
    if (stickerMode && !picker.hidden) refresh();
  }
  let pending = [];
  let joining = false;

  function bottom() {
    log.scrollTop = log.scrollHeight;
    more.hidden = true;
  }

  more.onclick = bottom;
  const nearBottom = () => log.scrollHeight - log.scrollTop - log.clientHeight < 35;
  log.onscroll = () => { if (nearBottom()) more.hidden = true; };

  function toggleSize(open) {
    people.open = false;
    const atEnd = nearBottom();
    const top = log.getBoundingClientRect().top;
    const anchor = atEnd ? null : Array.from(log.children).find(el => el.getBoundingClientRect().bottom > top);
    const offset = anchor && anchor.getBoundingClientRect().top - top;
    if (open) {
      dialog.append(card);
      dialog.showModal();
    } else {
      dialog.close();
      dialog.after(card);
    }
    expand.textContent = open ? 'Reduzir ↙' : 'Ampliar ↗';
    expand.setAttribute('aria-expanded', String(open));
    if (anchor) log.scrollTop += anchor.getBoundingClientRect().top - log.getBoundingClientRect().top - offset;
    else bottom();
    expand.focus({preventScroll: true});
  }
  expand.onclick = () => toggleSize(!dialog.open);
  dialog.oncancel = e => {
    e.preventDefault();
    if (reactionMenu) closeReactions();
    else if (!picker.hidden) showPicker(false);
    else toggleSize(false);
  };

  let reactionMenu;
  const emojis = ['😂', '❤️', '🔥', '👏', '👍', '💀'];
  function closeReactions() {
    if (!reactionMenu) return;
    reactionMenu.closest('.bubble')?.querySelector('.react-message')?.setAttribute('aria-expanded', 'false');
    reactionMenu.remove();
    reactionMenu = null;
  }
  document.addEventListener('pointerdown', e => {
    if (reactionMenu && !reactionMenu.contains(e.target) && !e.target.closest('.react-message')) closeReactions();
  });
  card.addEventListener('keydown', e => {
    if (e.key === 'Escape' && reactionMenu) {
      e.preventDefault();
      closeReactions();
    }
  });
  function emojiButton(id, emoji, count) {
    const button = document.createElement('button');
    button.type = 'button';
    button.textContent = count ? emoji + ' ' + count : emoji;
    button.title = 'Reagir com ' + emoji;
    button.onclick = async () => {
      button.disabled = true;
      closeReactions();
      try { await invoke('ReactToMessage', id, emoji); }
      catch { button.disabled = false; }
    };
    return button;
  }
  function paintReactions(row, message) {
    const counts = row.querySelector('.message-counts');
    counts.replaceChildren(...Object.entries(message.reactions || {}).map(
      ([emoji, count]) => emojiButton(message.id, emoji, count)));
    row.dataset.revision = message.revision;
  }

  function append(m, initial = false) {
    const next = Number(log.lastElementChild?.dataset.id) >= m.id
      ? Array.from(log.children).find(el => Number(el.dataset.id) >= m.id) : null;
    const existing = Number(next?.dataset.id) === m.id;
    if (existing) {
      if (Number(next.dataset.revision) >= m.revision) return;
      if (next.contains(reactionMenu)) closeReactions();
      if (!m.deleted) {
        const atEnd = nearBottom();
        paintReactions(next, m);
        if (atEnd) bottom();
        return;
      }
    }
    const mine = m.authorId === myId;
    const follow = !initial && ((mine && !m.deleted) || nearBottom());
    const row = document.createElement('div');
    row.dataset.id = m.id;
    row.dataset.revision = m.revision;
    row.className = mine ? 'bubble mine' : 'bubble';
    const author = document.createElement('strong');
    author.textContent = mine ? 'Você' : m.author;
    const time = document.createElement('time');
    time.textContent = new Date(m.sentAt).toLocaleTimeString('pt-BR', {hour:'2-digit', minute:'2-digit'});
    if (m.isNotice) {
      row.className = 'chat-notice';
      row.append(time);
    } else row.append(author, time);
    if (m.deleted) {
      const notice = document.createElement('div');
      notice.className = 'deleted';
      notice.textContent = 'Mensagem apagada';
      row.append(notice);
    } else if (mine && !m.isNotice) {
      const remove = document.createElement('button');
      remove.className = 'delete-message';
      remove.title = 'Apagar mensagem';
      remove.setAttribute('aria-label', remove.title);
      remove.innerHTML = '<svg width="15" height="15" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" aria-hidden="true"><path d="M3 6h18M9 6V3h6v3M6 6l1 15h10l1-15M10 10v7m4-7v7"/></svg>';
      remove.onclick = async () => {
        if (!confirm('Apagar esta mensagem para todos na sala? Essa ação não pode ser desfeita.')) return;
        remove.disabled = true;
        try { await invoke('DeleteMessage', m.id); }
        catch { remove.disabled = false; }
      };
      row.append(remove);
    }
    if (!m.deleted && !m.isNotice) {
      const react = document.createElement('button');
      react.className = 'react-message';
      react.textContent = '☺+';
      react.title = 'Reagir à mensagem';
      react.setAttribute('aria-label', react.title);
      react.setAttribute('aria-expanded', 'false');
      react.onclick = () => {
        const open = row.contains(reactionMenu);
        closeReactions();
        if (open) return;
        const atEnd = nearBottom();
        reactionMenu = document.createElement('div');
        reactionMenu.className = 'message-emojis';
        reactionMenu.append(...emojis.map(emoji => emojiButton(m.id, emoji)));
        row.append(reactionMenu);
        react.setAttribute('aria-expanded', 'true');
        if (atEnd) bottom();
        else reactionMenu.scrollIntoView({block: 'nearest'});
      };
      row.append(react);
    }
    if (m.gif) {
      const image = new Image();
      image.loading = 'lazy';
      image.alt = m.gif.startsWith('/api/stickers/') ? ':' + m.gif.split('/').pop() + ':' : 'GIF de ' + m.author;
      image.referrerPolicy = 'no-referrer';
      image.src = m.gif;
      row.append(image);
    }
    if (m.text) {
      const body = document.createElement('div');
      body.className = 'message-text';
      body.textContent = m.text;
      row.append(body);
    }
    if (!m.deleted && !m.isNotice) {
      const counts = document.createElement('div');
      counts.className = 'message-counts';
      row.append(counts);
      paintReactions(row, m);
    }
    if (existing) {
      next.replaceWith(row);
      if (follow) bottom();
      return;
    }
    log.insertBefore(row, next || null);
    if (log.childElementCount > historyLimit) log.firstElementChild.remove();
    if (initial) return;
    if (follow) bottom();
    else more.hidden = false;
  }

  function receive(code, message) {
    if (joining) {
      pending.push({code, message});
      if (pending.length > historyLimit) pending.shift();
    }
    else if (code === roomCode) append(message);
  }

  function join(messages) {
    closeReactions();
    const sender = myId;
    fetch('/api/stickers').then(res => res.json()).then(items => {
      if (sender !== myId) return;
      const names = new Set(items.map(item => item.name));
      stickers = [...stickers.filter(item => !names.has(item.name)), ...items];
      if (stickerMode && !picker.hidden) refresh();
    }).catch(() => toast('Não foi possível carregar as figurinhas.', true));
    joining = false;
    log.replaceChildren();
    messages.forEach(m => append(m, true));
    pending.forEach(({code, message}) => receive(code, message));
    pending = [];
    bottom();
  }

  function selectMedia(url, title) {
    selected = url;
    const image = preview.querySelector('img');
    image.onerror = () => {
      if (selected !== url) return;
      resetDraft();
      toast('Não foi possível carregar a imagem. Escolha outro arquivo ou link.', true);
    };
    image.src = url;
    image.title = title;
    $('#gif-change span').textContent = url.startsWith('/api/stickers/') ? 'Trocar figurinha' : 'Trocar GIF';
    if (shortcut && input.value.endsWith(shortcut)) input.value = input.value.slice(0, -shortcut.length);
    fitDraft();
    preview.hidden = false;
    showPicker(false);
    input.focus();
  }

  function option(url, title) {
    const button = document.createElement('button');
    button.className = 'btn';
    button.title = title;
    button.setAttribute('aria-pressed', String(selected === url));
    const image = new Image();
    image.alt = title;
    image.loading = 'lazy';
    image.referrerPolicy = 'no-referrer';
    image.src = url;
    button.append(image);
    if (stickerMode) {
      const label = document.createElement('span');
      label.textContent = title;
      button.append(label);
    }
    button.onclick = () => selectMedia(url, title);
    grid.append(button);
  }

  function refresh() {
    clearTimeout(timer);
    request?.abort();
    grid.replaceChildren();
    grid.scrollTop = 0;
    status.textContent = '';
    const term = search.value.trim();
    credit.hidden = true;
    if (stickerMode) {
      for (const sticker of stickers) {
        if (sticker.name.includes(term.toLowerCase())) option(sticker.url, ':' + sticker.name + ':');
      }
      if (!grid.children.length) status.textContent = term ? 'Nenhuma figurinha encontrada.' : 'Crie a primeira figurinha para todas as salas.';
      return;
    }
    if (/^https?:\/\//i.test(term)) {
      if (tenorGif.test(term)) option(term, 'GIF do Tenor');
      else status.textContent = 'No Tenor, use “Copiar endereço da imagem” e cole o link que termina em .gif.';
      return;
    }
    if (!term) {
      for (const [name, title] of reactions) option('/gifs/' + name + '.gif', title);
    }
    const useGiphy = Boolean(key);
    const base = useGiphy ? 'https://api.giphy.com/v1/gifs/' : 'https://gifsnap.com/api/v1/gifs/';
    credit.href = useGiphy ? 'https://giphy.com/' : 'https://gifsnap.com/';
    credit.textContent = useGiphy ? 'Powered by GIPHY' : 'GIFs por GifSnap';
    credit.hidden = false;
    status.textContent = term ? 'Buscando…' : 'Carregando GIFs em alta…';
    timer = setTimeout(async () => {
      const {signal} = request = new AbortController();
      const params = new URLSearchParams({limit:24});
      if (term) params.set('q', term.slice(0, 70));
      if (useGiphy) {
        params.set('api_key', key);
        params.set('rating', 'pg');
        params.set('lang', 'pt');
      }
      try {
        const res = await fetch(base + (term ? 'search?' : 'trending?') + params, {
          signal: AbortSignal.any([signal, AbortSignal.timeout(15000)]), referrerPolicy: 'no-referrer'
        });
        if (!res.ok) throw new Error();
        const {data} = await res.json();
        if (signal.aborted) return;
        for (const gif of data) {
          const url = useGiphy ? gif.images?.fixed_width?.url : gif.url;
          if (!useGiphy && !/^https:\/\/media\.gifsnap\.com\/gifs\/[A-Za-z0-9_-]{1,240}\.(gif|webp)$/.test(url)) continue;
          if (url) option(url, gif.title || term);
        }
        status.textContent = grid.children.length ? '' : 'Nenhum GIF encontrado.';
      } catch {
        if (!signal.aborted) status.textContent = 'Não foi possível buscar GIFs agora. Tente novamente.';
      }
    }, 350);
  }

  function showPicker(open, showStickers = false, token = '') {
    if (open) people.open = false;
    stickerMode = showStickers;
    shortcut = token;
    picker.hidden = !open;
    toggle.setAttribute('aria-expanded', String(open));
    $('#tab-gifs').setAttribute('aria-pressed', String(!stickerMode));
    $('#tab-stickers').setAttribute('aria-pressed', String(stickerMode));
    $('#sticker-add').hidden = !stickerMode;
    $('#gif-change').setAttribute('aria-expanded', String(open));
    search.placeholder = stickerMode ? 'Buscar figurinha' : 'Pesquisar GIFs';
    search.setAttribute('aria-label', search.placeholder);
    search.value = token.slice(1);
    clearTimeout(timer);
    request?.abort();
    if (open) {
      refresh();
      if (!token) search.focus();
    } else grid.replaceChildren();
  }

  fetch('/api/chat/config').then(res => res.json()).then(config => {
    key = config.giphyKey;
    if (!key) return;
    if (stickerMode) return;
    if (!picker.hidden) refresh();
  }).catch(() => {});
  search.oninput = () => refresh();
  input.addEventListener('paste', e => {
    const url = e.clipboardData?.getData('text/plain').trim();
    if (!url || url.length > 500 || !tenorGif.test(url)) return;
    e.preventDefault();
    selectMedia(url, 'GIF do Tenor');
  });
  toggle.onclick = () => showPicker(picker.hidden);
  $('#tab-gifs').onclick = () => showPicker(true);
  $('#tab-stickers').onclick = () => showPicker(true, true);
  input.oninput = () => {
    fitDraft();
    const complete = input.value.match(/(?:^|\s):([a-z0-9_-]{1,32}):$/i);
    const exact = complete && stickers.find(item => item.name === complete[1].toLowerCase());
    if (exact) {
      shortcut = ':' + complete[1] + ':';
      selectMedia(exact.url, ':' + exact.name + ':');
      return;
    }
    const token = input.value.match(/(?:^|\s)(:[a-z0-9_-]{0,32})$/i)?.[1];
    if (token) showPicker(true, true, token);
    else if (shortcut) showPicker(false);
  };
  input.onkeydown = e => {
    if (e.key === 'Escape') showPicker(false);
    if (e.key !== 'Enter' || e.shiftKey || e.isComposing) return;
    e.preventDefault();
    if (shortcut && grid.firstElementChild) {
      grid.firstElementChild.click();
    } else if (!e.repeat) {
      form.requestSubmit();
    }
  };
  picker.onkeydown = e => {
    if (e.key === 'Escape') { showPicker(false); toggle.focus(); }
  };

  function resetDraft() {
    selected = null;
    preview.hidden = true;
    preview.querySelector('img').removeAttribute('src');
    showPicker(false);
  }
  $('#gif-change').onclick = () => showPicker(true, selected.startsWith('/api/stickers/'));
  $('#gif-remove').onclick = resetDraft;
  form.onsubmit = async e => {
    e.preventDefault();
    if (!input.value.trim() && !selected) return;
    const sender = myId;
    const draft = input.value, gif = selected;
    try {
      await invoke('SendMessage', draft, gif);
      if (myId !== sender) return;
      if (input.value === draft) input.value = '';
      fitDraft();
      if (selected === gif) resetDraft();
      input.focus();
    } catch { /* invoke já exibiu o erro */ }
  };

  function clear() {
    closeReactions();
    people.open = false;
    closeCreator();
    if (dialog.open) toggleSize(false);
    stickers = [];
    joining = false;
    pending = [];
    log.replaceChildren();
    input.value = '';
    fitDraft();
    resetDraft();
  }
  return {beginJoin() { joining = true; pending = []; }, join, receive, clear, stickerAdded};
}
