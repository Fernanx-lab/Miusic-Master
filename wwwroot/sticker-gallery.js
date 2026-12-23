// Só os nomes das páginas visitadas ficam em memória enquanto o seletor está aberto.
function initStickerGallery(grid, status, option) {
  const rowHeight = 90, columns = 3;
  let active = null;

  function close() {
    if (active) active.controller.abort();
    active = null;
    grid.classList.remove('gallery');
  }

  function draw(page) {
    if (page !== active) return;
    const first = Math.max(0, Math.floor(grid.scrollTop / rowHeight) - 2);
    const last = Math.min(Math.ceil(page.names.length / columns),
      Math.ceil((grid.scrollTop + grid.clientHeight) / rowHeight) + 2);
    if (first !== page.first || last !== page.last) {
      page.first = first;
      page.last = last;
      const offscreen = Math.ceil(page.names.length / columns) - last;
      page.container.style.paddingBlock = first * rowHeight + 'px ' + offscreen * rowHeight + 'px';
      const visible = page.names.slice(first * columns, last * columns);
      const keep = new Set(visible);
      for (const node of Array.from(page.container.children)) {
        if (!keep.has(node.dataset.name)) node.remove();
      }
      visible.forEach((name, i) => {
        const current = page.container.children[i];
        if (current?.dataset.name === name) return;
        const node = option('/api/stickers/' + name, page.labels.get(name) || ':' + name + ':', '/api/stickers/thumb/' + name);
        node.dataset.name = name;
        page.container.insertBefore(node, current || null);
      });
    }
    if (page.next && grid.scrollHeight - grid.scrollTop - grid.clientHeight < rowHeight && !page.loading)
      load(page);
  }

  async function load(page) {
    page.loading = true;
    const params = new URLSearchParams({q:page.term});
    if (page.next) params.set('before', page.next);
    try {
      const res = await fetch('/api/stickers/gallery/page?' + params, {
        signal: AbortSignal.any([page.controller.signal, AbortSignal.timeout(10000)]), cache:'no-store'
      });
      if (!res.ok) throw Error();
      const {names, labels, next} = await res.json();
      if (page !== active) return;
      page.names.push(...names);
      for (const [name, label] of Object.entries(labels || {})) page.labels.set(name, label);
      page.next = next;
      page.last = -1;
      status.textContent = page.names.length ? '' :
        page.term ? 'Nenhuma figurinha encontrada.' : 'Crie a primeira figurinha para todas as salas.';
      draw(page);
    } catch {
      if (page !== active) return;
      const retry = document.createElement('button');
      retry.className = 'btn tiny';
      retry.textContent = 'Tentar novamente';
      retry.onclick = () => { status.replaceChildren(); load(page); };
      status.replaceChildren(retry);
    } finally { page.loading = false; }
  }

  grid.addEventListener('scroll', () => { if (active) draw(active); }, {passive:true});
  new ResizeObserver(() => { if (active) draw(active); }).observe(grid);
  function open(term) {
    close();
    grid.classList.add('gallery');
    const container = document.createElement('div');
    container.className = 'sticker-window';
    grid.replaceChildren(container);
    active = {names:[], labels:new Map(), term, container, controller:new AbortController()};
    status.textContent = 'Carregando figurinhas…';
    load(active);
  }
  return {open, close};
}
