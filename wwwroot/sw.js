// Apenas a navegação da tela inicial recebe uma resposta alternativa.
// Salas, mídias, APIs e mensagens continuam dependendo da conexão ao vivo.
self.addEventListener('fetch', event => {
  const request = event.request;
  if (request.mode !== 'navigate') return;
  const url = new URL(request.url);
  if (url.origin !== self.location.origin || !['/', '/index.html'].includes(url.pathname)) return;
  event.respondWith(fetch(request).catch(() => new Response(`<!doctype html>
    <html lang="pt-BR"><head><meta charset="utf-8">
    <meta name="viewport" content="width=device-width, initial-scale=1">
    <title>MiusicMaster · Sem conexão</title>
    <style>
      body { margin:0; min-height:100vh; display:grid; place-items:center; background:#10121c; color:white; font:16px system-ui }
      main { max-width:360px; padding:24px; text-align:center }
      p { color:#c6c5d8; line-height:1.5 }
      button { background:#6b48e8; color:white; font:inherit; padding:12px 18px; border:0; border-radius:10px; cursor:pointer }
    </style></head><body><main><h1>MiusicMaster</h1>
    <p>Não foi possível acessar a sala. Verifique sua conexão e se o servidor está ligado.</p>
    <button onclick="location.reload()">Tentar novamente</button></main></body></html>`,
    {headers: {'Content-Type': 'text/html; charset=utf-8'}})));
});
