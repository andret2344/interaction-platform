import { ref } from 'vue'

// Capture before router initialization, including a second link pasted into a running guest tab.
// Only the counter is reactive. Never expose the fragment to the router or the rendered document.
let secret = ''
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
