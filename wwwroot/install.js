(() => {
  const buttons = document.querySelectorAll('.install-app');
  const standalone = matchMedia('(display-mode: standalone)');
  let promptEvent;
  let installed = standalone.matches;
  function refresh() {
    for (const button of buttons) button.hidden = installed || standalone.matches;
  }
  window.addEventListener('beforeinstallprompt', event => {
    event.preventDefault();
    promptEvent = event;
    refresh();
  });
  window.addEventListener('appinstalled', () => {
    installed = true;
    promptEvent = null;
    refresh();
  });
  standalone.addEventListener('change', refresh);
  for (const button of buttons) {
    button.onclick = async () => {
      if (promptEvent) {
        const event = promptEvent;
        promptEvent = null;
        try {
          await event.prompt();
          return;
        } catch { /* O navegador também oferece instalação pelo menu. */ }
      }
      document.querySelector('#install-help').showModal();
    };
  }
  refresh();
  if (window.isSecureContext && 'serviceWorker' in navigator) {
    navigator.serviceWorker.register('/sw.js').catch(err => console.warn('Falha no registro da PWA', err));
  }
})();
