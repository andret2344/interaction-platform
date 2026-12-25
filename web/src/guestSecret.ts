import { ref } from 'vue'
import { tabStore } from './storage'

// Capture before router initialization, including a second link pasted into a running guest tab.
// Only the counter is reactive. Never expose the fragment to the router or the rendered document.
let secret = ''
// A second link in this document must be able to end the previous visit even with storage disabled.
// Read session storage only on the guest entry point. Never store the Open Link itself.
let bearer: string | undefined
export function guestSession() {
  return bearer ??= tabStore.get('ip.guest') ?? ''
}
export function keepGuestSession(token: string) {
  bearer = token
  tabStore.set('ip.guest', token || null)
}
export const guestRevision = ref(0)
function capture() {
  if (location.pathname !== '/guest' || !location.hash) return
  secret = location.hash.slice(1)
  history.replaceState(null, '', '/guest')
  guestRevision.value++
}
capture()
window.addEventListener('popstate', capture, { capture: true })
window.addEventListener('hashchange', capture, { capture: true })

export function takeSecret() {
  const current = secret
  secret = ''
  return current
}
