// Only inspect network destinations. Never include a URL, header or token in failure output.
export function privateGuestRequest(input: string, origin: string) {
  try {
    const url = new URL(input)
    if (url.origin !== origin || url.username || url.password) return false
    const path = decodeURIComponent(url.pathname)
    const query = decodeURIComponent(url.search)
    // Vite asset hashes can contain "l_". Look for the full v1 credential shape
    // anywhere and reject even short fragments in API paths and parameters.
    if (/[lgwdtafjhvx]_[a-zA-Z0-9_-]{43}/.test(path + query)) return false
    if (path === '/guest') return !query
    if (!path.startsWith('/api/')) return !query.includes('l_')
    return !query && /^\/api\/v1\/(guest\/(access|session|handoff)|socket\/ticket|requests(\/[a-f0-9]{32}\/cancel)?)$/.test(path)
  } catch { return false }
}
