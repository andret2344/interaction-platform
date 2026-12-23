import './guestSecret'
import '@fontsource-variable/manrope'
import './styles/base.css'
import './styles/shell.css'
import './styles/panels.css'
import { createApp } from 'vue'
import App from './App.vue'
import { router } from './router'
import { reset } from './state'

window.addEventListener('session-ended', () => {
  reset()
  if (location.pathname !== '/guest') void router.replace('/login')
})

createApp(App).use(router).mount('#app')
if (import.meta.env.PROD && 'serviceWorker' in navigator) {
  void navigator.serviceWorker.register('/sw.js').catch(() => {
    document.documentElement.dataset.offlineCache = 'unavailable'
  })
}
