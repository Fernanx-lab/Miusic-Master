const $ = selector => document.querySelector(selector);
const kind = $('#media-kind'), items = $('#media-items'), status = $('#media-status');
const login = $('#media-admin'), edit = $('#media-edit'), more = $('#media-more');
const viewer = $('#media-image'), fullImage = viewer.querySelector('img');
let token = '', offset = 0, currentRequest, pending;
function renderAccess() {
  $('#media-locked').hidden = !!token;
  $('#media-controls').hidden = !token;
  $('#media-logout').hidden = !token;
  $('#media-admin-open').hidden = !!token;
  if (!token) {
    items.replaceChildren();
    more.hidden = true;
  }
}

if (new URLSearchParams(location.search).get('tipo') === 'sticker') kind.value = 'sticker';

function headers() {
  return token ? {'X-Media-Admin': token} : {};
}

function logout() {
  token = '';
  viewer.close();
  currentRequest?.abort();
  renderAccess();
}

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
    if (res.status === 401 && token) {
      logout();
      status.textContent = 'A sessão administrativa expirou.';
      login.showModal();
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
    const res = await fetch('/api/media-library/login', {method:'POST', headers:{'Content-Type':'application/json'},
      body:JSON.stringify({password:$('#media-password').value})});
    $('#media-password').value = '';
    if (!res.ok) {
      notice.textContent = res.status === 401 ? 'Senha incorreta.' : res.status === 429 ? 'Aguarde antes de tentar novamente.' :
        'Confira se a senha foi configurada. A administração requer HTTPS ou acesso local.';
      return;
    }
    ({token} = await res.json());
    notice.textContent = '';
    renderAccess();
    login.close();
    await load();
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
