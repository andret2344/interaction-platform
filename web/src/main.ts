import { guestRevision } from './guestSecret'
import { captureInvitations } from './invitations'
import '@fontsource-variable/manrope'
import './styles/base.css'
import './styles/shell.css'
import './styles/panels.css'
import { createApp, h } from 'vue'

async function mount() {
  if (location.pathname === '/guest') {
    // This entry point never starts member routing, session discovery or profile synchronization.
    const { default: Guest } = await import('./views/GuestView.vue')
    createApp({ render: () => h(Guest, { key: guestRevision.value }) }).mount('#app')
    return
  }
  const [{ default: App }, { router }, { reset }] = await Promise.all([import('./App.vue'), import('./router'), import('./state')])
  window.addEventListener('session-ended', () => {
    reset()
    void router.replace('/login')
  })
  createApp(App).use(router).mount('#app')
}
captureInvitations()
void mount().catch(() => {
  const root = document.getElementById('app')!
  root.setAttribute('role','alert')
  root.className = 'centered-page'
  root.textContent = navigator.language.startsWith('pl') ? 'Nie udało się uruchomić aplikacji. Odśwież stronę.' :
    'The app couldn’t start. Reload the page to try again.'
})
if (import.meta.env.PROD && 'serviceWorker' in navigator) {
  void navigator.serviceWorker.register('/sw.js').catch(() => {
    document.documentElement.dataset.offlineCache = 'unavailable'
  })
}
