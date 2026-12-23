// Run before routing. Link credentials stay out of request targets, browser history and UI state.
let secret = ''
if (location.pathname === '/guest' && location.hash) {
  secret = location.hash.slice(1)
  history.replaceState(null, '', '/guest')
  sessionStorage.removeItem('ip.guest')
}
export function takeSecret() {
  const current = secret
  secret = ''
  return current
}
