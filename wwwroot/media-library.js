const $ = selector => document.querySelector(selector);
const kind = $('#media-kind'), items = $('#media-items'), status = $('#media-status');
const login = $('#media-admin'), edit = $('#media-edit'), more = $('#media-more');
const viewer = $('#media-image'), fullImage = viewer.querySelector('img');
const rooms = $('#admin-room-list'), roomsStatus = $('#admin-rooms-status'), roomsRefresh = $('#admin-rooms-refresh');
const machines = $('#admin-machine-list'), machinesStatus = $('#admin-machines-status');
const machineEditor = $('#machine-editor'), machineIp = $('#machine-ip'), machineName = $('#machine-name');
const machineIpInput = $('#machine-ip-input');
const machineStatus = $('#machine-status'), machineSave = $('#machine-save'), machineCancel = $('#machine-cancel');
let token = '', offset = 0, currentRequest, roomsRequest, machinesRequest, sessionTimer, pending, machineAction;
function renderAccess() {
  $('#media-locked').hidden = !!token;
  $('#media-controls').hidden = !token;
  $('#media-logout').hidden = !token;
  $('#media-admin-open').hidden = !!token;
  $('#admin-rooms').hidden = !token;
  $('#admin-machines').hidden = !token;
  if (!token) {
    items.replaceChildren();
    rooms.replaceChildren();
    machines.replaceChildren();
    roomsStatus.textContent = '';
    machinesStatus.textContent = '';
    roomsRefresh.disabled = false;
    more.hidden = true;
  }
}

if (new URLSearchParams(location.search).get('tipo') === 'sticker') kind.value = 'sticker';

function headers() {
  return token ? {'X-Media-Admin': token} : {};
}

function logout() {
  token = '';
  clearTimeout(sessionTimer);
  viewer.close();
  edit.close();
  machineEditor.close();
  currentRequest?.abort();
  roomsRequest?.abort();
  machinesRequest?.abort();
  renderAccess();
}

function expireSession() {
  logout();
  status.textContent = 'A sessão administrativa expirou.';
  login.showModal();
}

function openMachineEditor(ipAddress, name, {roomCode = null, removing = false, creating = false} = {}) {
  machineAction = { ipAddress, roomCode, removing, creating };
  machineIp.textContent = ipAddress;
  machineIpInput.value = '';
  machineIpInput.required = creating;
  machineName.value = name;
  machineName.required = creating;
  machineStatus.textContent = '';
  $('#machine-editor-title').textContent = removing ? 'Remover nome da máquina?' : creating ? 'Cadastrar máquina' : 'Editar nome da máquina';
  $('#machine-ip-readonly').hidden = creating;
  $('#machine-ip-field').hidden = !creating;
  $('#machine-name-field').hidden = removing;
  $('#machine-help').hidden = removing || creating;
  const description = $('#machine-remove-description');
  description.hidden = !removing;
  description.textContent = removing ? `Após remover “${name}”, as salas vão exibir o IP desta máquina.` : '';
  machineSave.textContent = removing ? 'Remover' : creating ? 'Cadastrar' : 'Salvar';
  machineSave.classList.toggle('danger-outline', removing);
  machineSave.classList.toggle('primary', !removing);
  machineEditor.showModal();
  if (removing) machineCancel.focus();
  else if (creating) machineIpInput.focus();
  else machineName.focus();
}

function renderRoom(room) {
  const card = document.createElement('details');
  card.dataset.code = room.code;
  const heading = document.createElement('summary');
  const count = room.participants.length;
  const host = room.host ? ' · Host ' + room.host : '';
  heading.textContent = `Sala ${room.code} · ${count} ${count === 1 ? 'participante' : 'participantes'}${host}`;
  const participants = document.createElement('ul');
  for (const participant of room.participants) {
    const row = document.createElement('li');
    const name = document.createElement('strong');
    name.textContent = participant.isHost ? `${participant.name} (host)` : participant.name;
    row.append(name, ' · ');
    if (participant.ipAddress) {
      const label = document.createElement('button');
      label.type = 'button';
      label.className = 'machine-label';
      label.dataset.ip = participant.ipAddress;
      label.textContent = participant.machineName || participant.ipAddress;
      label.title = 'Editar nome da máquina de ' + participant.name;
      label.onclick = () => openMachineEditor(participant.ipAddress, participant.machineName || '', {roomCode:room.code});
      row.append(label);
    } else row.append('IP indisponível');
    participants.append(row);
  }
  card.append(heading, participants);
  return card;
}

async function loadRooms(saved = null) {
  if (!token) return;
  roomsRequest?.abort();
  const request = roomsRequest = new AbortController();
  roomsRefresh.disabled = true;
  roomsStatus.textContent = 'Carregando salas…';
  try {
    const res = await fetch('/api/media-library/rooms', {headers:headers(), signal:request.signal});
    if (request.signal.aborted) return;
    if (res.status === 401 || res.status === 403) {
      expireSession();
      return;
    }
    if (!res.ok) throw Error();
    const activeRooms = await res.json();
    if (request.signal.aborted) return;
    const open = new Set(Array.from(rooms.querySelectorAll('details[open]'), card => card.dataset.code));
    const cards = activeRooms.map(renderRoom);
    for (const card of cards) card.open = open.has(card.dataset.code);
    rooms.replaceChildren(...cards);
    roomsStatus.textContent = saved ? 'Cadastro atualizado.' : activeRooms.length ? '' : 'Nenhuma sala aberta.';
    if (saved) {
      const card = cards.find(card => card.dataset.code === saved.code);
      const updated = Array.from(card?.querySelectorAll('.machine-label') || []).find(label => label.dataset.ip === saved.ipAddress);
      (updated || card?.querySelector('summary'))?.focus();
    }
  } catch {
    if (!request.signal.aborted) roomsStatus.textContent = 'Não foi possível carregar as salas.';
  } finally {
    if (!request.signal.aborted) roomsRefresh.disabled = false;
  }
}

function renderMachine({ ipAddress, name }) {
  const row = document.createElement('li');
  const entry = document.createElement('div');
  entry.className = 'machine-entry';
  const label = document.createElement('strong');
  label.textContent = name;
  const address = document.createElement('code');
  address.textContent = ipAddress;
  entry.append(label, address);
  const actions = document.createElement('div');
  actions.className = 'sound-actions';
  const editName = document.createElement('button');
  editName.type = 'button';
  editName.className = 'btn tiny';
  editName.dataset.ip = ipAddress;
  editName.textContent = 'Editar';
  editName.setAttribute('aria-label', `Editar ${name}, ${ipAddress}`);
  editName.onclick = () => openMachineEditor(ipAddress, name);
  const removeName = document.createElement('button');
  removeName.type = 'button';
  removeName.className = 'btn tiny danger-outline';
  removeName.textContent = 'Remover';
  removeName.setAttribute('aria-label', `Remover ${name}, ${ipAddress}`);
  removeName.onclick = () => openMachineEditor(ipAddress, name, {removing:true});
  actions.append(editName, removeName);
  row.append(entry, actions);
  return row;
}

async function loadMachines(saved = null) {
  if (!token) return;
  machinesRequest?.abort();
  const request = machinesRequest = new AbortController();
  machinesStatus.textContent = 'Carregando máquinas…';
  try {
    const res = await fetch('/api/media-library/machines', {headers:headers(), signal:request.signal});
    if (request.signal.aborted) return;
    if (res.status === 401 || res.status === 403) {
      expireSession();
      return;
    }
    if (!res.ok) throw Error();
    const entries = await res.json();
    if (request.signal.aborted) return;
    machines.replaceChildren(...entries.map(renderMachine));
    machinesStatus.textContent = entries.length ? '' : 'Nenhuma máquina cadastrada.';
    if (saved) {
      const edited = Array.from(machines.querySelectorAll('button[data-ip]')).find(button => button.dataset.ip === saved.ipAddress);
      (edited || $('#admin-machines-title')).focus();
      if (entries.length) machinesStatus.textContent = saved.creating ? 'Máquina cadastrada.'
        : edited ? 'Cadastro atualizado.' : 'Cadastro removido.';
    }
  } catch {
    if (!request.signal.aborted) machinesStatus.textContent = 'Não foi possível carregar as máquinas cadastradas.';
  }
}

$('#machine-add').onclick = () => openMachineEditor('', '', {creating:true});
machineCancel.onclick = () => machineEditor.close();
machineEditor.oncancel = event => { if (machineSave.disabled) event.preventDefault(); };
$('#machine-form').onsubmit = async event => {
  event.preventDefault();
  const session = token;
  const {roomCode, removing, creating} = machineAction;
  const ipAddress = creating ? machineIpInput.value.trim() : machineAction.ipAddress;
  const name = removing ? '' : machineName.value.trim();
  machineSave.disabled = machineCancel.disabled = true;
  machineStatus.textContent = '';
  try {
    const res = await fetch('/api/media-library/machines', {
      method:creating ? 'POST' : 'PUT', headers:{...headers(),'Content-Type':'application/json'}, body:JSON.stringify({ipAddress, name})
    });
    if (token !== session) return;
    if (res.status === 401 || res.status === 403) {
      expireSession();
      return;
    }
    if (res.status === 400 || res.status === 409) {
      const message = await res.json();
      if (token === session && typeof message === 'string') machineStatus.textContent = message;
      return;
    }
    if (!res.ok) throw Error();
    const savedIp = creating ? (await res.json()).ipAddress : ipAddress;
    if (token !== session) return;
    machineEditor.close();
    await Promise.all([
      loadRooms(roomCode ? {code:roomCode, ipAddress} : null),
      loadMachines(roomCode ? null : {ipAddress:savedIp, creating})
    ]);
  } catch {
    if (token === session) machineStatus.textContent = removing ? 'Não foi possível remover o cadastro.' : 'Não foi possível salvar o nome da máquina.';
  } finally {
    machineSave.disabled = machineCancel.disabled = false;
  }
};

$('#media-image-close').onclick = () => viewer.close();
viewer.addEventListener('close', () => fullImage.removeAttribute('src'));
fullImage.onerror = () => { $('#media-image-error').hidden = false; };

function stickerPreview(item) {
  const title = item.label || item.name;
  const path = '/api/stickers/';
  const name = encodeURIComponent(item.name);
  const button = document.createElement('button');
  button.type = 'button';
  button.className = 'media-thumb';
  button.setAttribute('aria-label', 'Ampliar ' + title);
  const image = new Image();
  image.alt = '';
  image.loading = 'lazy';
  image.src = path + 'thumb/' + name;
  const fallback = document.createElement('span');
  fallback.textContent = 'Ampliar';
  fallback.hidden = true;
  image.onerror = () => { image.hidden = true; fallback.hidden = false; };
  button.append(image, fallback);
  button.onclick = () => {
    $('#media-image-title').textContent = title;
    $('#media-image-error').hidden = true;
    fullImage.alt = title;
    fullImage.src = path + name;
    viewer.showModal();
  };
  return button;
}

function choose(item, deleting) {
  pending = {item, deleting, kind:kind.value};
  $('#media-edit-title').textContent = deleting ? 'Excluir mídia?' : 'Editar nome';
  $('#media-edit-description').textContent = deleting
    ? '“' + (item.label || item.name) + '” será removida de todas as salas.' : item.name;
  $('#media-label-field').hidden = deleting;
  $('#media-label').required = !deleting;
  $('#media-label').value = item.label || item.name;
  $('#media-submit').textContent = deleting ? 'Excluir' : 'Salvar';
  const preview = $('#media-edit-preview');
  preview.replaceChildren();
  if (kind.value === 'sticker') preview.append(stickerPreview(item));
  edit.showModal();
  if (deleting) $('#media-cancel').focus();
}

function renderItem(item) {
  const row = document.createElement('li');
  const details = document.createElement('div');
  const name = document.createElement('strong');
  name.textContent = item.label || item.name;
  const author = document.createElement('small');
  author.textContent = item.creator ? 'Criado por ' + item.creator : 'Autor não registrado';
  details.append(name, author);
  const actions = document.createElement('div');
  actions.className = 'sound-actions';
  if (kind.value === 'sticker') row.append(stickerPreview(item));
  else {
    const preview = document.createElement('a');
    preview.className = 'btn tiny';
    preview.href = '/api/sounds/' + encodeURIComponent(item.name);
    preview.target = '_blank';
    preview.rel = 'noopener';
    preview.textContent = 'Ouvir';
    actions.append(preview);
  }
  if (token) {
    const rename = document.createElement('button');
    rename.className = 'btn tiny';
    rename.textContent = 'Editar nome';
    rename.onclick = () => choose(item, false);
    actions.append(rename);
  }
  const remove = document.createElement('button');
  remove.className = 'btn tiny danger-outline';
  remove.textContent = 'Excluir';
  remove.onclick = () => choose(item, true);
  actions.append(remove);
  row.append(details, actions);
  return row;
}

async function load(reset = true) {
  if (!token) return;
  currentRequest?.abort();
  const request = currentRequest = new AbortController();
  if (reset) { offset = 0; items.replaceChildren(); }
  more.hidden = true;
  status.textContent = 'Carregando…';
  try {
    const res = await fetch('/api/media-library?kind=' + kind.value + '&offset=' + offset,
      {headers:headers(), signal:request.signal});
    if (request.signal.aborted) return;
    if (res.status === 401 || res.status === 403) {
      expireSession();
      return;
    }
    if (!res.ok) throw Error();
    const page = await res.json();
    if (request.signal.aborted) return;
    items.append(...page.items.map(renderItem));
    offset += page.items.length;
    more.hidden = !page.more;
    status.textContent = items.children.length ? '' : 'Nenhuma mídia encontrada.';
  } catch {
    if (!request.signal.aborted) status.textContent = 'Não foi possível carregar as mídias.';
  }
}
kind.onchange = () => load();
more.onclick = () => load(false);
roomsRefresh.onclick = () => Promise.all([loadRooms(), loadMachines()]);
$('#media-admin-open').onclick = () => login.showModal();
$('#media-cancel-login').onclick = () => login.close();
$('#media-cancel').onclick = () => edit.close();
$('#media-logout').onclick = () => {
  fetch('/api/media-library/logout', {method:'POST', headers:headers()}).catch(() => {});
  logout();
  status.textContent = '';
};
$('#media-login').onsubmit = async e => {
  e.preventDefault();
  const submit = e.currentTarget.querySelector('.primary');
  submit.disabled = true;
  const notice = $('#media-login-status');
  try {
    const started = Date.now();
    const res = await fetch('/api/media-library/login', {method:'POST', headers:{'Content-Type':'application/json'},
      body:JSON.stringify({password:$('#media-password').value})});
    $('#media-password').value = '';
    if (!res.ok) {
      notice.textContent = res.status === 401 ? 'Senha incorreta.' : res.status === 429 ? 'Aguarde antes de tentar novamente.' :
        'Confira se a senha foi configurada. A administração requer HTTPS ou acesso local.';
      return;
    }
    const session = await res.json();
    token = session.token;
    const lifetime = (session.expiresInSeconds ?? 900) * 1000;
    sessionTimer = setTimeout(expireSession, Math.max(0, lifetime - (Date.now() - started)));
    notice.textContent = '';
    renderAccess();
    login.close();
    await Promise.all([load(), loadRooms(), loadMachines()]);
  } catch { notice.textContent = 'Não foi possível entrar.'; }
  finally { submit.disabled = false; }
};
$('#media-action').onsubmit = async e => {
  e.preventDefault();
  const {kind, item, deleting} = pending;
  const submit = $('#media-submit');
  submit.disabled = true;
  try {
    const res = await fetch('/api/media-library/' + kind + '/' + encodeURIComponent(item.name), {
      method:deleting ? 'DELETE' : 'PUT', headers:{...headers(),'Content-Type':'application/json'},
      body:deleting ? undefined : JSON.stringify({label:$('#media-label').value.trim()})
    });
    edit.close();
    if (!res.ok) {
      status.textContent = res.status === 401 || res.status === 403 ? 'Você não tem acesso a esta mídia.' :
        'Não foi possível salvar a alteração.';
      return;
    }
    await load();
  } catch { edit.close(); status.textContent = 'Não foi possível salvar a alteração.'; }
  finally { submit.disabled = false; }
};
renderAccess();
login.showModal();
