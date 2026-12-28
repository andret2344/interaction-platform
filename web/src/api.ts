import { onScopeDispose, ref } from 'vue'
import { errorText } from './localization'

let expectedSession = ''
export function bindSession(id = '') { expectedSession = id }

export class ApiError extends Error {
  constructor(public readonly code: string, public readonly status = 0, public readonly field?: string,
    public readonly retryAfter?: number) {
    super(code)
  }
}

export const message = (error: unknown) => errorText(error instanceof ApiError ? error.code : 'unavailable')
export type Method = 'GET' | 'POST' | 'PATCH' | 'DELETE' | 'PUT'
export async function api<T>(path: string, method: Method = 'GET', body?: unknown, guest = ''): Promise<T> {
  const headers: Record<string, string> = { 'X-Yours-Remotely-Client': '1' }
  const bound = !guest && !['/auth/session','/auth/login','/auth/register'].includes(path) && !path.startsWith('/guest/')
    ? expectedSession : ''
  if (bound) headers['X-Yours-Remotely-Session'] = bound
  if (method !== 'GET') headers['Content-Type'] = 'application/json'
  if (guest) headers.Authorization = 'Bearer ' + guest
  let response: Response
  try {
    response = await fetch('/api/v1' + path, {
      method, headers, credentials: guest || path.startsWith('/guest/') ? 'omit' : 'same-origin',
      cache: 'no-store', redirect: 'error', signal: AbortSignal.timeout(10000),
      body: method === 'GET' ? undefined : JSON.stringify(body ?? {}),
    })
  } catch {
    throw new ApiError('offline')
  }
  const result = await response.json().catch(() => { throw new ApiError('unavailable', response.status) })
  if (!response.ok) {
    if (response.status === 401 && bound && expectedSession === bound)
      window.dispatchEvent(new Event('session-ended'))
    // The v1 service issues whole seconds, with a maximum window of one hour.
    const header = response.status === 429 ? response.headers.get('Retry-After') : null
    const delay = header && /^[1-9]\d{0,3}$/.test(header) && Number(header) <= 3600 ? Number(header) : undefined
    throw new ApiError(result.error ?? 'unavailable', response.status, result.field, delay)
  }
  return result
}

export function useTask() {
  const busy = ref(false)
  const error = ref('')
  async function run(work: () => Promise<void>) {
    if (busy.value) return
    busy.value = true
    error.value = ''
    try { await work() } catch (e) { error.value = message(e) }
    finally { busy.value = false }
  }
  return { busy, error, run }
}

/** An authenticated snapshot stream. Reconnect uses a new one-time ticket. Never replay a mutation. */
export function live<T extends { role: string }>(role: T['role'], receive: (snapshot: T) => void,
    guest: string, terminal: (error: string) => void) {
  let socket: WebSocket | undefined
  let ended = false
  let retryMs = 500
  let retryTimer: number | undefined
  let watchdog: number | undefined
  const connected = ref(false)
  let lastWall = 0
  let lastTick = 0
  const timeout = 6500

  function detach() {
    const ws = socket
    socket = undefined
    connected.value = false
    clearTimeout(watchdog)
    if (!ws) return
    // Drop callbacks and invalidate the snapshot before the network close handshake.
    ws.onopen = ws.onmessage = ws.onclose = ws.onerror = null
    ws.close()
  }

  function close() {
    ended = true
    clearTimeout(retryTimer)
    window.removeEventListener('offline', offline)
    window.removeEventListener('pageshow', current)
    document.removeEventListener('visibilitychange', current)
    detach()
  }

  function retry() {
    if (ended) return
    detach()
    clearTimeout(retryTimer)
    retryTimer = window.setTimeout(connect, retryMs + Math.random() * 200)
    retryMs = Math.min(15000, retryMs * 2)
  }

  function offline() {
    if (socket) retry()
  }

  // Timers can be suspended while the tab or machine sleeps. A buffered frame
  // cannot renew an expired connection, even if it runs before the timer.
  function expired() {
    const elapsed = Date.now() - lastWall
    return elapsed >= timeout || elapsed < -1000 || performance.now() - lastTick >= timeout
  }
  function current() {
    if (socket && expired()) retry()
    return connected.value
  }

  function fail(code: string) {
    if (['link_revoked', 'link_suspended', 'link_expired', 'unauthorized', 'invalid_link', 'session_changed'].includes(code)) {
      close()
      terminal(code)
      return true
    }
    return false
  }

  async function connect() {
    if (ended) return
    try {
      const { ticket, version } = await api<{ ticket: string, version: number }>('/socket/ticket', 'POST', {}, guest)
      if (ended) return
      if (version !== 1 || typeof ticket !== 'string' || !/^t_[a-zA-Z0-9_-]{43}$/.test(ticket)) throw new ApiError('bad_ticket')
      const ws = new WebSocket((location.protocol === 'https:' ? 'wss://' : 'ws://') + location.host + '/ws')
      socket = ws
      let seq = 0
      let serverTime = 0
      const lost = () => { if (socket === ws) retry() }
      const arm = () => {
        clearTimeout(watchdog)
        lastWall = Date.now()
        lastTick = performance.now()
        watchdog = window.setTimeout(lost, timeout)
      }
      arm()
      ws.onopen = () => {
        if (socket !== ws) return
        if (expired()) return lost()
        try { ws.send(JSON.stringify({ v: 1, type: 'auth', ticket })) } catch { lost() }
      }
      ws.onmessage = event => {
        if (ended || socket !== ws) return
        if (expired()) return lost()
        try {
          if (typeof event.data !== 'string' || event.data.length > 131072 ||
              new TextEncoder().encode(event.data).byteLength > 131072) throw new Error()
          const frame = JSON.parse(event.data)
          if (frame.v !== 1) throw new Error()
          if (frame.type === 'error') {
            if (!fail(frame.error)) lost()
            return
          }
          if (frame.type !== 'state' || frame.seq !== ++seq || frame.data?.role !== role ||
              !Number.isSafeInteger(frame.serverTime) || frame.serverTime <= 0 || frame.serverTime < serverTime) throw new Error()
          serverTime = frame.serverTime
          receive(frame.data)
          if (socket !== ws) return
          ws.send(JSON.stringify({ v: 1, type: 'ack', seq }))
          retryMs = 500
          connected.value = true
          arm()
        } catch { lost() }
      }
      ws.onclose = ws.onerror = lost
    } catch (e) {
      if (!ended && (!(e instanceof ApiError) || !fail(e.code))) retry()
    }
  }
  window.addEventListener('offline', offline)
  window.addEventListener('pageshow', current)
  document.addEventListener('visibilitychange', current)
  void connect()
  return { connected, current, close }
}

export function useClock(seconds = 1) {
  const now = ref(Math.floor(Date.now() / 1000))
  const timer = window.setInterval(() => { now.value = Math.floor(Date.now() / 1000) }, seconds * 1000)
  onScopeDispose(() => window.clearInterval(timer))
  return now
}
