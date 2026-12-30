// Liga um par de liga/desliga e volume do painel Áudio às preferências do navegador.
function audioControl(name, isOn, saveOn, volumeKey, defaultVolume, changed) {
  const toggle = $('#' + name + '-on'), slider = $('#' + name + '-volume');
  const output = slider.nextElementSibling;
  toggle.checked = isOn;
  slider.value = localStorage.getItem(volumeKey) ?? defaultVolume;
  function render() {
    slider.disabled = !toggle.checked;
    output.textContent = slider.value + '%';
    $('#audio-menu').classList.toggle('all-off', !$('#notify-on').checked && !$('#effects-on').checked);
  }
  toggle.onchange = () => { saveOn(toggle.checked); render(); changed(); };
  slider.oninput = () => { localStorage.setItem(volumeKey, slider.value); render(); changed(); };
  render();
  return {
    slider,
    get on() { return toggle.checked; },
    get level() { return slider.valueAsNumber / 100; },
    turnOn() { toggle.checked = true; toggle.onchange(); }
  };
}

function initChatSound() {
  const key = 'jam.chatSound';
  const control = audioControl('notify', localStorage.getItem(key) !== '0',
    on => localStorage.setItem(key, on ? '1' : '0'), 'jam.chatVolume', '50',
    () => { if (control.on) enable(); else close(); });
  let context;

  function close() {
    context?.close().catch(() => {});
    context = null;
  }
  // A entrada na sala e o uso do painel Áudio são gestos que permitem áudio no navegador.
  function enable() {
    if (!control.on || !window.AudioContext) return;
    try {
      context ??= new AudioContext();
      if (context.state !== 'running') context.resume().catch(() => {});
    } catch { /* A conversa continua disponível mesmo sem saída de áudio. */ }
  }
  function notify() {
    if (!control.on || !control.level || context?.state !== 'running') return;
    const now = context.currentTime;
    const tone = context.createOscillator();
    const gain = context.createGain();
    tone.frequency.setValueAtTime(740, now);
    tone.frequency.exponentialRampToValueAtTime(988, now + 0.065);
    gain.gain.setValueAtTime(0, now);
    gain.gain.linearRampToValueAtTime(0.15 * control.level, now + 0.012);
    gain.gain.exponentialRampToValueAtTime(0.0001, now + 0.24);
    tone.connect(gain).connect(context.destination);
    tone.start(now);
    tone.stop(now + 0.25);
  }
  $('#audio-menu').hidden = !window.AudioContext;
  // Ao soltar o controle, toca o aviso no volume escolhido.
  control.slider.onchange = notify;
  return {enable, close, notify};
}

function initChat() {
  const sound = initChatSound();
  const log = $('#chat-log'), more = $('#chat-new');
  const form = $('#chat-form'), input = $('#chat-text');
  const toggle = $('#gif-toggle'), picker = $('#gif-picker'), preview = $('#gif-preview');
  const search = $('#gif-search'), grid = $('#gif-grid'), status = $('#gif-status');
  const credit = $('#gif-credit'), expand = $('#chat-expand');
  const dialog = $('#chat-dialog'), card = $('.chat');
  const people = $('#participants'), audioMenu = $('#audio-menu');
  const extras = initChatExtras(input, selectMedia, showPicker, bottom);
  document.addEventListener('pointerdown', e => {
    for (const menu of [people, audioMenu]) if (menu.open && !menu.contains(e.target)) menu.open = false;
  });
  document.addEventListener('keydown', e => {
    const menu = [people, audioMenu].find(item => item.open);
    if (e.key !== 'Escape' || !menu || $('#photo-dialog').open || $('#action-dialog').open) return;
    e.preventDefault();
    menu.open = false;
    menu.querySelector('summary').focus();
  });
  for (const menu of [people, audioMenu]) menu.ontoggle = () => { if (menu.open && !picker.hidden) showPicker(false); };
  function closeMenus() { people.open = audioMenu.open = false; }
  const historyLimit = 200;
  const tenorGif = /^https:\/\/media[0-9]?\.tenor\.com\/[A-Za-z0-9_-]+\/[A-Za-z0-9_%-]+\.gif$/;
  const reactions = [
    ['bis', 'Bis, de novo'], ['amei', 'Amei, amor'], ['hit', 'Hit, sucesso'],
    ['dj', 'DJ, aumenta'], ['kkk', 'KKK, risada'], ['danca', 'Dança, festa']
  ];
  let key = '', timer, request, selected = null;
  const gallery = initStickerGallery(grid, status, option);
  let stickerMode = false, shortcut = '', exactRequest, submitAfterLookup = false;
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
  const ownStickers = new Set();
  const deleteSticker = $('#sticker-delete');
  const closeCreator = initStickerCreator(sticker => {
    ownStickers.add(sticker.name);
    stickerAdded(sticker);
    selectMedia(sticker.url, ':' + sticker.name + ':');
  });

  function stickerAdded(sticker) {
    if (stickerMode && !picker.hidden && grid.scrollTop === 0) refresh();
  }
  function stickerRemoved(name) {
    ownStickers.delete(name);
    if (selected === '/api/stickers/' + name) resetDraft();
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
    closeMenus();
    const atEnd = nearBottom();
    const top = log.getBoundingClientRect().top;
    const anchor = atEnd ? null : Array.from(log.children).find(el => el.getBoundingClientRect().bottom > top);
    const offset = anchor && anchor.getBoundingClientRect().top - top;
    if (open && !dialog.open) {
      dialog.append(card, $('#toasts'));
      dialog.showModal();
    } else if (!open) {
      dialog.close();
      dialog.after(card);
      document.body.append($('#toasts'));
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
      extras.remember(m);
      if (next.contains(reactionMenu)) closeReactions();
      if (!m.deleted) {
        const atEnd = nearBottom();
        paintReactions(next, m);
        extras.paintPoll(next, m);
        if (atEnd) bottom();
        return;
      }
    }
    if (!existing) extras.remember(m);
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
    } else row.append(photos.chatAvatar(m.authorId, m.author), author, time);
    if (m.deleted) {
      const notice = document.createElement('div');
      notice.className = 'deleted';
      notice.textContent = 'Mensagem apagada';
      row.append(notice);
    } else if (!m.isNotice) {
      const remove = document.createElement('button');
      remove.className = 'delete-message';
      remove.title = 'Apagar mensagem';
      remove.setAttribute('aria-label', remove.title);
      remove.innerHTML = '<svg width="15" height="15" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" aria-hidden="true"><path d="M3 6h18M9 6V3h6v3M6 6l1 15h10l1-15M10 10v7m4-7v7"/></svg>';
      remove.onclick = async () => {
        if (!await askAction('Apagar mensagem?', 'A mensagem será apagada para todos na sala. Essa ação não pode ser desfeita.', 'Apagar', {danger:true, icon:'trash'})) return;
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
      extras.decorate(row, m, initial);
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
      extras.paintPoll(row, m);
    }
    if (existing) {
      next.replaceWith(row);
      if (follow) bottom();
      return;
    }
    log.insertBefore(row, next || null);
    if (log.childElementCount > historyLimit) {
      extras.forget(Number(log.firstElementChild.dataset.id));
      log.firstElementChild.remove();
    }
    if (initial) return;
    if (!mine && !m.isNotice && !m.deleted && !m.revision) sound.notify();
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
    extras.clear();
    closeReactions();
    joining = false;
    log.replaceChildren();
    messages.forEach(m => append(m, true));
    pending.forEach(({code, message}) => receive(code, message));
    pending = [];
    bottom();
  }

  function selectMedia(url, title) {
    if (selected?.startsWith('blob:')) URL.revokeObjectURL(selected);
    selected = url;
    const image = preview.querySelector('img');
    image.onerror = () => {
      if (selected !== url) return;
      resetDraft();
      toast('Não foi possível carregar a imagem. Escolha outro arquivo ou link.', true);
    };
    image.src = url;
    image.title = title;
    $('#gif-change').hidden = url.startsWith('blob:');
    $('#gif-change').textContent = url.startsWith('/api/stickers/') ? 'Trocar figurinha' : 'Trocar GIF';
    if (shortcut && input.value.endsWith(shortcut)) input.value = input.value.slice(0, -shortcut.length);
    fitDraft();
    preview.hidden = false;
    const sticker = url.startsWith('/api/stickers/') ? url.slice('/api/stickers/'.length) : null;
    deleteSticker.hidden = !ownStickers.has(sticker);
    deleteSticker.onclick = () => deleteSessionMedia('sticker', sticker);
    showPicker(false);
    input.focus();
  }

  function option(url, title, thumbnail) {
    const button = document.createElement('button');
    button.className = 'btn';
    button.title = title;
    button.setAttribute('aria-pressed', String(selected === url));
    const image = new Image();
    image.alt = title;
    image.loading = 'lazy';
    image.referrerPolicy = 'no-referrer';
    image.src = thumbnail || url;
    button.append(image);
    if (stickerMode) {
      const label = document.createElement('span');
      label.textContent = title;
      button.append(label);
    }
    button.onclick = () => selectMedia(url, title);
    if (!thumbnail) grid.append(button);
    return button;
  }

  function refresh() {
    gallery.close();
    clearTimeout(timer);
    request?.abort();
    grid.replaceChildren();
    grid.scrollTop = 0;
    status.textContent = '';
    const term = search.value.trim();
    credit.hidden = true;
    if (stickerMode) {
      if (term) timer = setTimeout(() => gallery.open(term), 180);
      else gallery.open(term);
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
    gallery.close();
    if (open) closeMenus();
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
    const file = e.clipboardData?.files[0];
    if (file?.type.startsWith('image/')) {
      e.preventDefault();
      extras.prepare(file);
      return;
    }
    const url = e.clipboardData?.getData('text/plain').trim();
    if (!url || url.length > 500 || !tenorGif.test(url)) return;
    e.preventDefault();
    selectMedia(url, 'GIF do Tenor');
  });
  toggle.onclick = () => showPicker(picker.hidden);
  $('#open-sounds').onclick = () => { showPicker(false); soundboard.open(); };
  $('#tab-gifs').onclick = () => showPicker(true);
  $('#tab-stickers').onclick = () => showPicker(true, true);
  input.oninput = () => {
    exactRequest?.abort();
    exactRequest = null;
    submitAfterLookup = false;
    fitDraft();
    extras.mentions();
    const complete = input.value.match(/(?:^|\s):([a-z0-9_-]{1,32}):$/i);
    if (complete) {
      showPicker(false);
      const url = '/api/stickers/' + complete[1].toLowerCase();
      const controller = exactRequest = new AbortController();
      fetch(url, {method:'HEAD', signal:AbortSignal.any([controller.signal, AbortSignal.timeout(4000)])})
        .then(res => {
          if (!res.ok || controller.signal.aborted) return;
          shortcut = ':' + complete[1] + ':';
          selectMedia(url, shortcut);
        }).catch(() => {}).finally(() => {
          if (controller !== exactRequest) return;
          exactRequest = null;
          if (submitAfterLookup && !controller.signal.aborted) form.requestSubmit();
          submitAfterLookup = false;
        });
      return;
    }
    const token = input.value.match(/(?:^|\s)(:[a-z0-9_-]{0,32})$/i)?.[1];
    if (token) showPicker(true, true, token);
    else if (shortcut) showPicker(false);
  };
  input.onkeydown = e => {
    if (extras.keydown(e)) return;
    if (e.key === 'Escape') showPicker(false);
    if (e.key !== 'Enter' || e.shiftKey || e.isComposing) return;
    e.preventDefault();
    if (shortcut && grid.querySelector('button')) {
      grid.querySelector('button').click();
    } else if (!e.repeat) {
      form.requestSubmit();
    }
  };
  picker.onkeydown = e => {
    if (e.key === 'Escape') { showPicker(false); toggle.focus(); }
  };

  function resetDraft() {
    if (selected?.startsWith('blob:')) URL.revokeObjectURL(selected);
    selected = null;
    preview.hidden = true;
    preview.querySelector('img').removeAttribute('src');
    showPicker(false);
  }
  $('#gif-change').onclick = () => showPicker(true, selected.startsWith('/api/stickers/'));
  $('#gif-remove').onclick = resetDraft;
  form.onsubmit = async e => {
    e.preventDefault();
    if (exactRequest) { submitAfterLookup = true; return; }
    if (input.getAttribute('aria-busy') === 'true') return toast('Aguarde o preparo da imagem.');
    if ((!input.value.trim() && !selected) || form.getAttribute('aria-busy') === 'true') return;
    form.setAttribute('aria-busy', 'true');
    const sender = myId;
    const draft = input.value, gif = selected;
    try {
      const command = !gif && state?.soundsEnabled !== undefined && draft.trim().match(/^\/som ([a-z0-9_-]{1,32})$/i);
      if (command) await soundboard.send(command[1].toLowerCase());
      else await extras.send(draft, gif);
      if (myId !== sender) return;
      if (input.value === draft) input.value = '';
      fitDraft();
      if (selected === gif) resetDraft();
      input.focus();
    } catch { /* o envio já exibiu o erro */ }
    finally { form.removeAttribute('aria-busy'); }
  };

  function clear() {
    sound.close();
    extras.clear();
    closeReactions();
    closeMenus();
    closeCreator();
    if (dialog.open) toggleSize(false);
    exactRequest?.abort();
    joining = false;
    pending = [];
    log.replaceChildren();
    input.value = '';
    fitDraft();
    resetDraft();
  }
  return {beginJoin() { joining = true; pending = []; ownStickers.clear(); soundboard.clearOwnership(); },
    join, receive, clear, stickerAdded, stickerRemoved, enableAudio:sound.enable};
}
