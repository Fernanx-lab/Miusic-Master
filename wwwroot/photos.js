function initPhotos() {
  const dialog = $('#photo-dialog'), preview = $('#photo-preview'), file = $('#photo-file');
  const choose = $('#photo-choose'), remove = $('#photo-remove'), save = $('#photo-save');
  const error = $('#photo-error'), close = $('#photo-close');
  const cache = new Map();
  let viewing = null, draft = null, saved = null;

  function draw(container, p, url) {
    container.textContent = Array.from(p.name)[0]?.toUpperCase() || '?';
    if (!url) return;
    const img = new Image();
    img.alt = '';
    img.src = url;
    container.replaceChildren(img);
  }

  async function load(id) {
    const token = mediaToken;
    cache.set(id, null);
    try {
      const res = await fetch('/api/photos/' + id, { headers: { 'X-Media-Token': token } });
      if (!res.ok) throw new Error();
      const blob = await res.blob();
      if (mediaToken !== token || cache.get(id) !== null) return;
      const url = URL.createObjectURL(blob);
      cache.set(id, url);
      const p = state.participants.find(person => person.photoId === id);
      if (!p) return;
      const thumb = document.querySelector('[data-photo="' + id + '"]');
      if (thumb) draw(thumb, p, url);
      for (const avatar of document.querySelectorAll('#chat-log .chat-avatar[data-author="' + p.id + '"]'))
        drawChatAvatar(avatar, p);
      if (viewing === p.id && !draft) draw(preview, p, url);
    } catch {
      if (mediaToken === token && cache.get(id) === null) cache.delete(id);
    }
  }

  function sync(people) {
    const active = new Set(people.map(p => p.photoId).filter(Boolean));
    for (const [id, url] of cache) {
      if (active.has(id)) continue;
      if (url) URL.revokeObjectURL(url);
      cache.delete(id);
    }
    for (const id of active) if (!cache.has(id)) load(id);
    const members = new Map(people.map(p => [p.id, p]));
    for (const avatar of document.querySelectorAll('#chat-log .chat-avatar'))
      drawChatAvatar(avatar, members.get(avatar.dataset.author));
    if (viewing) {
      const p = members.get(viewing);
      if (!p || (p.id !== myId && !p.photoId)) dialog.close();
      else if (p.id !== myId) show(p);
    }
  }

  function drawChatAvatar(avatar, p) {
    const url = cache.get(p?.photoId);
    if (!url) {
      if (!avatar.disabled || !avatar.textContent) {
        avatar.textContent = avatar.dataset.initial;
        delete avatar.dataset.photo;
        avatar.disabled = true;
        avatar.setAttribute('aria-hidden', 'true');
        avatar.removeAttribute('aria-label');
        avatar.removeAttribute('title');
      }
      return;
    }
    if (avatar.dataset.photo !== p.photoId) {
      draw(avatar, p, url);
      avatar.dataset.photo = p.photoId;
      avatar.disabled = false;
      avatar.removeAttribute('aria-hidden');
    }
    const title = 'Ampliar foto de ' + p.name;
    if (avatar.title !== title) {
      avatar.title = title;
      avatar.setAttribute('aria-label', title);
    }
  }

  function chatAvatar(id, name) {
    const avatar = document.createElement('button');
    avatar.type = 'button';
    avatar.className = 'chat-avatar';
    avatar.dataset.author = id;
    avatar.dataset.initial = Array.from(name)[0]?.toUpperCase() || '?';
    avatar.onclick = () => {
      const p = state?.participants.find(person => person.id === id);
      if (cache.get(p?.photoId)) show(p, false);
    };
    drawChatAvatar(avatar, state?.participants.find(p => p.id === id));
    return avatar;
  }

  function person(p) {
    const clickable = p.id === myId || p.photoId;
    const row = document.createElement(clickable ? 'button' : 'div');
    row.className = 'name';
    const avatar = document.createElement('span');
    avatar.className = 'avatar';
    if (p.photoId) avatar.dataset.photo = p.photoId;
    draw(avatar, p, cache.get(p.photoId));
    const label = document.createElement('span');
    label.textContent = (p.isHost ? '👑 ' : '') + p.name;
    row.append(avatar, label);
    if (p.id === myId) {
      const self = document.createElement('em');
      self.className = 'me';
      self.textContent = '(você)';
      row.append(self);
    }
    if (clickable) {
      row.title = p.id === myId ? 'Minha foto' : 'Ampliar foto de ' + p.name;
      row.onclick = () => show(p);
    }
    return row;
  }

  function show(p, editable = true) {
    viewing = p.id;
    const mine = p.id === myId;
    $('#photo-title').textContent = mine ? 'Minha foto' : p.name;
    $('#photo-editor').hidden = !mine || !editable;
    draw(preview, p, cache.get(p.photoId));
    remove.hidden = !p.photoId;
    save.hidden = true;
    choose.textContent = p.photoId ? 'Trocar foto' : 'Escolher foto';
    error.hidden = true;
    if (!dialog.open) dialog.showModal();
  }

  function busy(value) {
    for (const button of [choose, remove, save, close]) button.disabled = value;
  }

  $('#my-photo').onclick = () => show(me());
  close.onclick = () => dialog.close();
  dialog.oncancel = e => { if (save.disabled) e.preventDefault(); };
  dialog.onclose = () => {
    viewing = draft = null;
    preview.replaceChildren();
    file.value = '';
  };
  choose.onclick = () => file.click();

  file.onchange = async () => {
    const image = file.files[0];
    if (!image) return;
    const owner = myId;
    busy(true);
    error.hidden = true;
    let bitmap;
    try {
      if (!['image/jpeg','image/png','image/webp','image/gif'].includes(image.type)) throw new Error();
      bitmap = await createImageBitmap(image);
      if (owner !== myId || !dialog.open) return;
      const side = Math.min(bitmap.width, bitmap.height);
      const canvas = document.createElement('canvas');
      canvas.width = canvas.height = Math.min(side, 320);
      const ctx = canvas.getContext('2d');
      ctx.fillStyle = '#282040';
      ctx.fillRect(0, 0, canvas.width, canvas.height);
      ctx.imageSmoothingQuality = 'high';
      ctx.drawImage(bitmap, (bitmap.width - side) / 2, (bitmap.height - side) / 2,
        side, side, 0, 0, canvas.width, canvas.height);
      for (const quality of [0.86, 0.7, 0.5]) {
        const url = canvas.toDataURL('image/jpeg', quality);
        const base64 = url.split(',')[1];
        if (!base64 || base64.length > 65536) continue;
        draft = base64;
        draw(preview, me(), url);
        save.hidden = false;
        remove.hidden = true;
        choose.textContent = 'Escolher outra foto';
        return;
      }
      throw new Error();
    } catch {
      error.textContent = 'Não foi possível preparar a foto. Escolha outra imagem.';
      error.hidden = false;
    } finally {
      bitmap?.close();
      file.value = '';
      busy(false);
    }
  };

  async function send(data) {
    const owner = myId;
    if (data) {
      const stream = new signalR.Subject();
      const done = conn.invoke('SetPhoto', owner, stream);
      // Base64 em múltiplos de quatro para cada parte ser decodificada separadamente.
      for (let i = 0; i < data.length; i += 4096) stream.next(data.slice(i, i + 4096));
      stream.complete();
      await done;
    } else await conn.invoke('RemovePhoto', owner);
    if (owner === myId) saved = data;
  }

  async function update(data) {
    if (save.disabled) return;
    busy(true);
    try {
      await send(data);
      dialog.close();
    } catch (err) {
      error.textContent = userMessage(err, 'Não foi possível atualizar a foto. Tente novamente.');
      error.hidden = false;
    } finally {
      busy(false);
    }
  }

  $('#photo-form').onsubmit = e => {
    e.preventDefault();
    if (draft) update(draft);
  };
  remove.onclick = () => update(null);
  function clear() {
    saved = null;
    dialog.close();
    sync([]);
  }
  function restore() {
    if (saved) send(saved).catch(() => toast('Não foi possível recuperar a foto.', true));
  }
  return {person, chatAvatar, sync, clear, restore};
}
