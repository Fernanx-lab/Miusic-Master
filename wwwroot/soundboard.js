function initSoundboard() {
  const dialog = $('#sounds-dialog'), list = $('#sounds-list'), editor = $('#sound-editor');
  const search = $('#sound-search'), status = $('#sound-status'), more = $('#sounds-more');
  const mute = $('#effects-mute'), record = $('#sound-record');
  const volume = $('#effects-volume');
  const preview = $('#sound-preview'), save = $('#sound-save');
  const audioFile = $('#sound-file'), name = $('#sound-name'), emoji = $('#sound-emoji');
  const link = $('#sound-link'), importButton = $('#sound-import');
  const toasts = $('#toasts');
  const ownSounds = new Set();
  let toastParent;
  let context, output, source, recording, take, loading, timer, offset = 0, generation = 0;
  let maxSeconds = 2;
  let suggestedName = '';
  function setMaxSeconds(value) {
    if (Number.isInteger(value) && value >= 2) maxSeconds = value;
  }
  let muted = localStorage.getItem('jam.effectsMuted') === '1';
  volume.value = localStorage.getItem('jam.effectsVolume') ?? '45';

  function renderAudio() {
    mute.setAttribute('aria-pressed', String(muted));
    mute.textContent = muted ? 'Ativar efeitos' : 'Silenciar efeitos';
    if (output) output.gain.value = muted ? 0 : volume.valueAsNumber / 100;
  }

  function unlock() {
    if (muted || !window.AudioContext) return;
    if (!context) {
      context = new AudioContext();
      output = context.createGain();
      output.connect(context.destination);
      renderAudio();
    }
    if (context.state !== 'running') context.resume().catch(() => {});
  }

  function stopSound() {
    if (source) {
      source.stop();
      source = null;
    }
  }

  async function play(url) {
    if (!context || muted || context.state !== 'running') return;
    const current = context;
    const room = roomCode;
    try {
      const res = await fetch(url, {signal:AbortSignal.timeout(5000)});
      if (!res.ok) return;
      const buffer = await current.decodeAudioData(await res.arrayBuffer());
      if (muted || room !== roomCode || current !== context) return;
      stopSound();
      source = current.createBufferSource();
      source.buffer = buffer;
      source.connect(output);
      const playing = source;
      playing.onended = () => { if (source === playing) source = null; };
      playing.start(0, 0, maxSeconds);
    } catch { /* A conversa segue se o efeito não carregar. */ }
  }

  function receive(code, url) {
    if (roomCode !== code || !/^\/api\/sounds\/[a-z0-9_-]+$/.test(url)) return;
    play(url);
  }

  mute.onclick = () => {
    muted = !muted;
    localStorage.setItem('jam.effectsMuted', muted ? '1' : '0');
    if (muted) stopSound(); else unlock();
    renderAudio();
  };
  volume.oninput = () => {
    localStorage.setItem('jam.effectsVolume', volume.value);
    renderAudio();
  };
  renderAudio();

  function send(name) {
    unlock();
    return invoke('PlaySound', name);
  }

  async function load(reset) {
    if (reset) {
      list.replaceChildren();
      offset = 0;
    }
    loading?.abort();
    const request = loading = new AbortController();
    const query = new URLSearchParams({q:search.value, offset});
    more.hidden = true;
    try {
      const res = await fetch('/api/sounds?' + query, {signal:request.signal});
      if (!res.ok) throw Error();
      const clips = (await res.json()).filter(clip => !clip.builtIn);
      if (request.signal.aborted) return;
      status.textContent = clips.length || list.children.length ? '' : 'Nenhum som encontrado.';
      offset += clips.length;
      more.hidden = clips.length < 24 || offset >= 1000;
      for (const clip of clips) {
        const row = document.createElement('div');
        const playButton = document.createElement('button');
        playButton.className = 'btn tiny primary';
        playButton.textContent = 'Enviar ao chat';
        playButton.setAttribute('aria-label', 'Enviar ao chat: ' + (clip.label || clip.name));
        playButton.onclick = () => send(clip.name).catch(() => {});
        const listen = document.createElement('button');
        listen.className = 'btn tiny';
        listen.textContent = 'Ouvir';
        listen.onclick = () => { unlock(); play(clip.url); };
        const title = document.createElement('span');
        title.className = 'sound-title';
        title.textContent = clip.emoji + ' ' + (clip.label || clip.name);
        const actions = document.createElement('div');
        actions.className = 'sound-actions';
        actions.append(listen, playButton);
        if (ownSounds.has(clip.name)) {
          const remove = document.createElement('button');
          remove.className = 'btn tiny danger-outline';
          remove.textContent = 'Excluir';
          remove.onclick = () => deleteSessionMedia('sound', clip.name);
          actions.append(remove);
        }
        row.append(title, actions);
        list.append(row);
      }
    } catch {
      if (!request.signal.aborted) status.textContent = 'Não foi possível carregar os sons.';
    }
  }

  search.oninput = () => {
    clearTimeout(timer);
    timer = setTimeout(() => load(true), 180);
  };
  more.onclick = () => load(false);
  $('#sounds-close').onclick = () => dialog.close();
  $('#sound-new').onclick = () => { editor.hidden = !editor.hidden; };
  function open() {
    unlock();
    toastParent = toasts.parentElement;
    dialog.showModal();
    dialog.append(toasts);
    load(true);
  }

  async function decode(blob) {
    const job = ++generation;
    take = null;
    preview.disabled = save.disabled = true;
    status.textContent = 'Preparando áudio…';
    try {
      if (blob.size > 8 * 1024 * 1024) throw Error('Escolha um arquivo de até 8 MB.');
      const decoder = new OfflineAudioContext(1, 1, 12000);
      const buffer = await decoder.decodeAudioData(await blob.arrayBuffer());
      if (job !== generation) return;
      if (buffer.duration < 0.01) throw Error('O áudio é muito curto.');
      take = buffer;
      preview.disabled = save.disabled = false;
      status.textContent = take.duration > maxSeconds
        ? 'A prévia e o envio usam os primeiros ' + maxSeconds + ' segundos.'
        : 'Áudio pronto para ouvir e salvar.';
    } catch (err) {
      if (job === generation) status.textContent = err.name === 'EncodingError' ? 'Formato de áudio não reconhecido.' : err.message;
    }
  }

  function wave() {
    const length = Math.min(12000 * maxSeconds, take.length);
    const buffer = new ArrayBuffer(44 + length * 2);
    const view = new DataView(buffer);
    function tag(at, value) {
      for (const [i, c] of [...value].entries()) view.setUint8(at + i, c.charCodeAt(0));
    }
    tag(0,'RIFF'); view.setUint32(4,buffer.byteLength - 8,true);
    tag(8,'WAVE'); tag(12,'fmt '); view.setUint32(16,16,true);
    view.setUint16(20,1,true); view.setUint16(22,1,true);
    view.setUint32(24,12000,true); view.setUint32(28,24000,true);
    view.setUint16(32,2,true); view.setUint16(34,16,true);
    tag(36,'data'); view.setUint32(40,length*2,true);
    const channels = Array.from({length:take.numberOfChannels}, (_, i) => take.getChannelData(i));
    for (let i = 0; i < length; i++) {
      const sample = channels.reduce((sum, channel) => sum + channel[i], 0) / channels.length;
      const fade = Math.min(1, i / 100, (length - i - 1) / 100);
      view.setInt16(44+i*2, Math.round(Math.max(-1,Math.min(1,sample)) * 32767 * fade), true);
    }
    return new Blob([buffer], {type:'audio/wav'});
  }

  function slugify(value) {
    return value.normalize('NFD').replace(/[\u0300-\u036f]/g,'').trim().toLowerCase().replace(/\s+/g,'_');
  }

  // O servidor busca o áudio no Myinstants. Depois disso, o caminho é o mesmo de um arquivo escolhido.
  async function importLink() {
    if (!link.value.trim()) { status.textContent = 'Cole o link da página de um som do Myinstants.'; link.focus(); return; }
    const job = ++generation;
    take = null;
    preview.disabled = save.disabled = importButton.disabled = true;
    status.textContent = 'Buscando o som no Myinstants…';
    try {
      const res = await fetch('/api/sound-import?url=' + encodeURIComponent(link.value.trim()),
        {headers:{'X-Media-Token':mediaToken}, signal:AbortSignal.timeout(20000)});
      if (!res.ok) throw Error(res.headers.get('content-type')?.includes('json') ? await res.json() : await res.text());
      const blob = await res.blob();
      if (job !== generation) return;
      audioFile.value = '';
      // Troca só o nome sugerido por uma importação anterior, nunca o que a pessoa digitou.
      if (!name.value.trim() || name.value === suggestedName) {
        const title = decodeURIComponent(res.headers.get('X-Sound-Title') || '');
        name.value = suggestedName = slugify(title).replace(/[^a-z0-9_-]/g,'').slice(0, 32);
      }
      await decode(blob);
    } catch (err) {
      if (job === generation) status.textContent = err.name === 'Error' && err.message
        ? err.message : 'Não foi possível buscar o som. Tente de novo ou envie o arquivo.';
    } finally {
      importButton.disabled = false;
      // O aviso fica no fim do painel e pode estar fora da área visível.
      if (dialog.open) status.scrollIntoView({block:'nearest'});
    }
  }
  importButton.onclick = importLink;
  link.onkeydown = e => {
    if (e.key !== 'Enter') return;
    e.preventDefault();
    if (!importButton.disabled) importLink();
  };

  audioFile.onchange = () => {
    if (!audioFile.files[0]) return;
    link.value = '';
    if (name.value === suggestedName) name.value = '';
    decode(audioFile.files[0]);
  };
  record.disabled = !navigator.mediaDevices?.getUserMedia || !window.MediaRecorder;
  if (record.disabled) record.title = 'O microfone requer suporte do navegador e HTTPS ou localhost.';
  record.onclick = async () => {
    if (recording) { recording.stop(); return; }
    const job = generation;
    record.disabled = true;
    let stream;
    try {
      stream = await navigator.mediaDevices.getUserMedia({audio:true});
      if (job !== generation || !dialog.open) { stream.getTracks().forEach(track => track.stop()); return; }
      const recorder = new MediaRecorder(stream);
      const parts = [];
      recording = recorder;
      recorder.ondataavailable = e => parts.push(e.data);
      recorder.onstop = () => {
        stream.getTracks().forEach(track => track.stop());
        if (recording === recorder) recording = null;
        record.textContent = 'Gravar microfone';
        if (job === generation) decode(new Blob(parts, {type:recorder.mimeType}));
      };
      recorder.start();
      record.textContent = 'Parar gravação';
      setTimeout(() => { if (recorder.state !== 'inactive') recorder.stop(); }, maxSeconds * 1000);
    } catch {
      stream?.getTracks().forEach(track => track.stop());
      status.textContent = 'Não foi possível acessar o microfone. Confira a permissão ou escolha um arquivo.';
    } finally { record.disabled = false; }
  };

  preview.onclick = () => {
    unlock();
    const url = URL.createObjectURL(wave());
    play(url).finally(() => URL.revokeObjectURL(url));
  };
  editor.onsubmit = async e => {
    e.preventDefault();
    if (!take || save.disabled) return;
    const slug = slugify(name.value);
    if (!/^[a-z0-9_-]{1,32}$/.test(slug)) { status.textContent = 'Use até 32 letras, números, hífens ou _. '; return; }
    const token = mediaToken;
    save.disabled = true;
    try {
      const res = await fetch('/api/sounds/' + slug + '?emoji=' + encodeURIComponent(emoji.value),
        {method:'POST', headers:{'X-Media-Token':token}, body:wave()});
      if (!res.ok) throw Error(res.status === 409 ? 'Nome já usado ou galeria cheia.' : 'Não foi possível salvar.');
      if (token !== mediaToken) return;
      ownSounds.add(slug);
      if (!dialog.open) return;
      editor.hidden = true;
      editor.reset();
      take = null;
      preview.disabled = true;
      search.value = '';
      clearTimeout(timer);
      await load(true);
      status.textContent = 'Som salvo para todas as salas.';
    } catch (err) { status.textContent = err.message; }
    finally { save.disabled = !take; }
  };
  dialog.onclose = () => {
    toastParent?.append(toasts);
    toastParent = null;
    generation++;
    loading?.abort();
    clearTimeout(timer);
    if (recording?.state === 'recording') recording.stop();
    editor.hidden = true;
    editor.reset();
    take = null;
    preview.disabled = save.disabled = true;
    status.textContent = '';
  };
  function clear() {
    clearOwnership();
    // Ao sair da sala os avisos voltam para a página, inclusive com o chat ampliado.
    if (toastParent) {
      toastParent.append(toasts);
      toastParent = null;
    }
    dialog.close();
    stopSound();
    context?.close().catch(() => {});
    context = output = null;
  }
  function clearOwnership() { ownSounds.clear(); }
  function removed(name) {
    ownSounds.delete(name);
    if (dialog.open) load(true);
  }
  return {open, unlock, receive, send, clear, clearOwnership, removed, setMaxSeconds};
}
