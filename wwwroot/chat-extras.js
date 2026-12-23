// Recursos da conversa que não precisam trafegar no estado do player.
function initChatExtras(input, selectMedia, showPicker, bottom) {
  const log = $('#chat-log'), draft = $('#reply-draft'), list = $('#mention-list');
  const card = input.closest('.chat'), viewer = $('#image-dialog'), pollDialog = $('#poll-dialog');
  const messages = new Map(), votes = new Map(), images = new Map();
  let replyTo = null, mentionIndex = 0, mentionStart = 0, preparing = 0, viewed = null;

  function button(label, title, click) {
    const b = document.createElement('button');
    b.type = 'button';
    b.textContent = label;
    b.title = title;
    b.setAttribute('aria-label', title);
    b.onclick = click;
    return b;
  }

  // As respostas referenciam o ID. Não mantemos uma cópia de texto apagado.
  function excerpt(id) {
    const m = messages.get(id);
    if (!m || m.deleted) return m ? 'Mensagem apagada' : 'Mensagem fora do histórico';
    return m.author + ' · ' + (m.text || (m.imageId ? 'Imagem' : 'GIF ou figurinha'));
  }
  function setReply(id) {
    replyTo = id;
    draft.hidden = !id;
    draft.querySelector('span').textContent = id ? excerpt(id) : '';
    if (id) input.focus();
  }
  draft.querySelector('button').onclick = () => setReply(null);
  function forget(id) {
    messages.delete(id);
    votes.delete(id);
    if (viewed === id) viewer.close();
    const image = images.get(id);
    if (image) {
      observer.unobserve(image);
      URL.revokeObjectURL(image.src);
      images.delete(id);
    }
    if (replyTo === id) setReply(null);
    for (const quote of log.querySelectorAll('[data-quote="' + id + '"]')) quote.textContent = excerpt(id);
  }
  function remember(m) {
    if (m.deleted) forget(m.id);
    messages.set(m.id, m);
    if (m.deleted) {
      for (const q of log.querySelectorAll('[data-quote="' + m.id + '"]')) q.textContent = excerpt(m.id);
    }
  }
  function decorate(row, m, initial) {
    const reply = button('↩', 'Responder', () => setReply(m.id));
    reply.className = 'react-message';
    row.append(reply);
    if (m.replyTo) {
      const quote = button(excerpt(m.replyTo), 'Ir à mensagem original', () => {
        const original = log.querySelector('[data-id="' + m.replyTo + '"]');
        if (!original) return toast('A mensagem saiu do histórico.');
        original.scrollIntoView({block:'nearest'});
        original.animate([{background:'#6751ac'}, {background:getComputedStyle(original).backgroundColor}], 1000);
      });
      quote.className = 'quote';
      quote.dataset.quote = m.replyTo;
      row.append(quote);
    }
    if (m.mentions?.includes(myId) && m.authorId !== myId) {
      row.classList.add('mentioned');
      if (!initial) toast(m.author + ' mencionou você no chat.');
    }
    if (m.imageId) {
      const image = new Image();
      image.alt = 'Imagem de ' + m.author;
      image.dataset.id = m.id;
      const view = button('', 'Ampliar imagem', async () => {
        if (!image.src) await loadImage(image);
        if (!image.src || !images.has(m.id)) return;
        viewed = m.id;
        viewer.querySelector('img').src = image.src;
        viewer.showModal();
      });
      view.className = 'image-button';
      view.append(image);
      row.append(view);
      images.set(m.id, image);
      observer.observe(image);
    }
  }

  // As imagens são solicitadas apenas quando se aproximam da área visível.
  const downloads = new WeakMap();
  function loadImage(target) {
    if (downloads.has(target)) return downloads.get(target);
    const id = Number(target.dataset.id);
    const m = messages.get(id);
    if (images.get(id) !== target || !m?.imageId) return;
    const download = fetch('/api/chat/images/' + m.imageId, {headers:{'X-Media-Token':mediaToken}, cache:'no-store'})
      .then(res => res.ok ? res.blob() : Promise.reject())
      .then(blob => { if (images.get(id) === target) target.src = URL.createObjectURL(blob); })
      .catch(() => { target.alt = 'Imagem indisponível. Clique para tentar de novo.'; })
      .finally(() => downloads.delete(target));
    downloads.set(target, download);
    return download;
  }
  const observer = new IntersectionObserver(entries => {
    for (const {target, isIntersecting} of entries) {
      if (!isIntersecting) continue;
      observer.unobserve(target);
      loadImage(target);
    }
  }, {root:log, rootMargin:'200px'});
  viewer.onclose = () => { viewed = null; viewer.querySelector('img').removeAttribute('src'); };
  $('#image-close').onclick = () => viewer.close();
  $('#image-sticker').onclick = async () => {
    const id = viewed;
    const blob = await fetch(viewer.querySelector('img').src).then(r => r.blob()).catch(() => null);
    if (!blob || !images.has(id) || id !== viewed) return;
    const data = new DataTransfer();
    data.items.add(new File([blob], 'imagem.webp', {type:'image/webp'}));
    viewer.close();
    $('#sticker-file').files = data.files;
    $('#sticker-file').dispatchEvent(new Event('change'));
    $('#sticker-dialog').showModal();
  };

  async function prepare(file) {
    if (!['image/jpeg','image/png','image/webp'].includes(file.type) || file.size > 10 * 1024 * 1024)
      return toast('Escolha PNG, JPG ou WebP de até 10 MB.', true);
    const job = ++preparing;
    input.setAttribute('aria-busy', 'true');
    input.placeholder = 'Preparando imagem…';
    let bitmap;
    try {
      bitmap = await createImageBitmap(file);
      const canvas = document.createElement('canvas');
      let scale = Math.min(1, 1600 / Math.max(bitmap.width, bitmap.height));
      for (let i = 0; i < 5 && job === preparing; i++) {
        canvas.width = Math.max(1, Math.round(bitmap.width * scale));
        canvas.height = Math.max(1, Math.round(bitmap.height * scale));
        canvas.getContext('2d').drawImage(bitmap, 0, 0, canvas.width, canvas.height);
        const blob = await new Promise(resolve => canvas.toBlob(resolve, 'image/webp', 0.9 - i * 0.08));
        if (job !== preparing) return;
        if (blob?.type === 'image/webp' && blob.size <= 500 * 1024) {
          selectMedia(URL.createObjectURL(blob), 'Imagem do chat');
          return;
        }
        scale *= 0.8;
      }
      if (job === preparing) toast('Não foi possível reduzir a imagem a 500 KB.', true);
    } catch { toast('Não foi possível abrir esta imagem.', true); }
    finally {
      bitmap?.close();
      if (job === preparing) finishPreparing();
    }
  }
  function finishPreparing() {
    input.removeAttribute('aria-busy');
    input.placeholder = 'Mensagem…';
  }
  function fileDrag(e) {
    return roomCode && e.dataTransfer?.types.includes('Files') && !e.target.closest('input[type=file]');
  }
  function endDrag() { card.classList.remove('drop-active'); }
  document.addEventListener('dragover', e => {
    if (!fileDrag(e)) return;
    // Evita que o navegador abra o arquivo e desconecte a sala se a pessoa errar o alvo.
    e.preventDefault();
    const inside = card.contains(e.target);
    e.dataTransfer.dropEffect = inside ? 'copy' : 'none';
    card.classList.toggle('drop-active', inside);
  });
  card.addEventListener('dragleave', e => {
    if (!card.contains(e.relatedTarget)) endDrag();
  });
  document.addEventListener('dragend', endDrag);
  document.addEventListener('drop', e => {
    endDrag();
    if (!fileDrag(e)) return;
    e.preventDefault();
    if (!card.contains(e.target)) return;
    if (e.dataTransfer.files.length !== 1) return toast('Solte uma imagem por vez.', true);
    showPicker(false);
    prepare(e.dataTransfer.files[0]);
  });
  async function send(text, media) {
    const reply = replyTo;
    const sender = myId;
    const token = mediaToken;
    if (media?.startsWith('blob:')) {
      try {
        const form = new FormData();
        form.append('file', await fetch(media).then(r => r.blob()), 'imagem.webp');
        form.append('text', text);
        if (reply) form.append('replyTo', reply);
        if (sender !== myId) return;
        const res = await fetch('/api/chat/images', {method:'POST', body:form, headers:{'X-Media-Token':token}});
        if (!res.ok) throw Error(res.status === 400 ? await res.json() : 'Falha ao enviar a imagem.');
      } catch (err) { toast(err.message || 'Falha ao enviar a imagem.', true); throw err; }
    } else if (reply) await invoke('Reply', text, media, reply);
    else await invoke('SendMessage', text, media);
    if (myId !== sender) return;
    if (replyTo === reply) setReply(null);
    list.hidden = true;
  }

  function mentions() {
    list.hidden = true;
    const prefix = input.value.slice(0, input.selectionStart);
    const match = prefix.match(/(?:^|\s)@([^@\n]{0,24})$/u);
    if (!match || !state) return;
    const query = match[1].toLocaleLowerCase();
    const people = state.participants.filter(p => p.name.toLocaleLowerCase().startsWith(query) && p.id !== myId);
    if (!people.length) return;
    showPicker(false);
    mentionStart = prefix.lastIndexOf('@');
    mentionIndex = 0;
    list.replaceChildren(...people.map((p, i) => {
      const item = button('@' + p.name, 'Mencionar ' + p.name, () => {
        const value = '@' + p.name + ' ';
        if (input.value.length - input.selectionEnd + mentionStart + value.length > input.maxLength)
          return toast('A mensagem pode ter até 500 caracteres.', true);
        input.setRangeText(value, mentionStart, input.selectionEnd, 'end');
        input.focus();
        input.dispatchEvent(new Event('input'));
        list.hidden = true;
      });
      item.classList.toggle('active', i === 0);
      return item;
    }));
    list.hidden = false;
    list.scrollTop = 0;
  }
  function keydown(e) {
    if (list.hidden || e.isComposing) return false;
    if (e.key === 'Escape') list.hidden = true;
    else if (e.key === 'Enter' || e.key === 'Tab') list.children[mentionIndex].click();
    else if (e.key === 'ArrowUp' || e.key === 'ArrowDown') {
      const n = list.childElementCount;
      list.children[mentionIndex].classList.remove('active');
      mentionIndex = (mentionIndex + (e.key === 'ArrowUp' ? -1 : 1) + n) % n;
      list.children[mentionIndex].classList.add('active');
      list.children[mentionIndex].scrollIntoView({block:'nearest'});
    } else return false;
    e.preventDefault();
    return true;
  }
  document.addEventListener('pointerdown', e => {
    if (!list.contains(e.target) && e.target !== input) list.hidden = true;
  });

  const options = $('#poll-options'), question = $('#poll-question'), error = $('#poll-error');
  function addOption() {
    const field = document.createElement('input');
    field.placeholder = 'Opção ' + (options.childElementCount + 1);
    field.setAttribute('aria-label', field.placeholder);
    field.maxLength = 60;
    field.required = options.childElementCount < 2;
    options.append(field);
    $('#more-options').hidden = options.childElementCount >= 5;
    return field;
  }
  $('#new-poll').onclick = () => {
    showPicker(false);
    question.value = '';
    error.hidden = true;
    options.replaceChildren();
    addOption(); addOption();
    pollDialog.showModal();
  };
  $('#more-options').onclick = () => addOption().focus();
  $('#poll-cancel').onclick = () => pollDialog.close();
  $('#poll-form').onsubmit = async e => {
    e.preventDefault();
    const choices = Array.from(options.children, el => el.value.trim()).filter(Boolean);
    const publish = e.currentTarget.querySelector('.primary');
    if (publish.disabled) return;
    publish.disabled = true;
    try {
      await invoke('CreatePoll', question.value.trim(), choices);
      pollDialog.close();
      bottom();
    } catch(err) {
      error.hidden = false;
      error.textContent = userMessage(err,'Não foi possível publicar a enquete.');
    } finally { publish.disabled = false; }
  };
  function paintPoll(row, m) {
    const poll = m.poll;
    if (!poll) return;
    let box = row.querySelector('.poll-results');
    if (!box) {
      box = document.createElement('div');
      box.className = 'poll-results';
      row.insertBefore(box, row.querySelector('.message-counts'));
    }
    const total = poll.counts.reduce((a,b) => a+b, 0);
    const summary = document.createElement('small');
    summary.textContent = (poll.closed ? 'Encerrada · ' : '') + total + (total === 1 ? ' voto' : ' votos');
    box.replaceChildren(...poll.options.map((option, i) => {
      const count = poll.counts[i];
      const item = button(option, option + ' · ' + count, async () => {
        item.disabled = true;
        try {
          await invoke('VotePoll', m.id, i);
          if (messages.get(m.id)?.poll) {
            votes.set(m.id, votes.get(m.id) === i ? -1 : i);
            paintPoll(row, messages.get(m.id));
          }
        } catch { item.disabled = false; }
      });
      item.disabled = poll.closed;
      item.setAttribute('aria-pressed', String(votes.get(m.id) === i));
      const label = document.createElement('b');
      label.textContent = count;
      item.append(label);
      item.style.setProperty('--pct', (total ? count * 100 / total : 0) + '%');
      return item;
    }), summary);
    if (!poll.closed && m.authorId === myId) {
      const end = button('Encerrar', 'Encerrar enquete', async () => {
        if (await askAction('Encerrar enquete?', 'Os resultados continuarão visíveis, mas ninguém poderá votar ou mudar o voto.', 'Encerrar', {detail:m.text, icon:'poll'}))
          invoke('ClosePoll', m.id).catch(() => {});
      });
      end.className = 'btn tiny';
      box.append(end);
    }
  }
  function clear() {
    endDrag();
    preparing++;
    finishPreparing();
    setReply(null);
    pollDialog.close();
    viewer.close();
    list.hidden = true;
    messages.clear();
    votes.clear();
    observer.disconnect();
    for (const image of images.values()) URL.revokeObjectURL(image.src);
    images.clear();
  }
  return {clear, send, decorate, remember, forget, prepare, mentions, keydown, paintPoll};
}
