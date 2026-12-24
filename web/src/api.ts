import { onScopeDispose, ref } from 'vue'
import { errorText } from './localization'

let expectedSession = ''
export function bindSession(id = '') { expectedSession = id }

export class ApiError extends Error {
  constructor(public readonly code: string, public readonly status = 0, public readonly field?: string) {
    super(code)
  }
}

export const message = (error: unknown) => errorText(error instanceof ApiError ? error.code : 'unavailable')
export type Method = 'GET' | 'POST' | 'PATCH' | 'DELETE' | 'PUT'
export async function api<T>(path: string, method: Method = 'GET', body?: unknown, guest = ''): Promise<T> {
  const headers: Record<string, string> = { 'X-Interaction-Client': '1' }
  const bound = !guest && !['/auth/session','/auth/login','/auth/register'].includes(path) && !path.startsWith('/guest/')
    ? expectedSession : ''
  if (bound) headers['X-Interaction-Session'] = bound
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
    throw new ApiError(result.error ?? 'unavailable', response.status, result.field)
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

  function close() {
    ended = true
    connected.value = false
    clearTimeout(watchdog)
    clearTimeout(retryTimer)
    socket?.close()
  }

  function retry() {
    clearTimeout(watchdog)
    if (ended) return
    connected.value = false
    retryTimer = window.setTimeout(connect, retryMs + Math.random() * 200)
    retryMs = Math.min(15000, retryMs * 2)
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
      const { ticket } = await api<{ ticket: string }>('/socket/ticket', 'POST', {}, guest)
      if (ended) return
      const ws = new WebSocket((location.protocol === 'https:' ? 'wss://' : 'ws://') + location.host + '/ws')
      socket = ws
      let seq = 0
      const arm = () => {
        clearTimeout(watchdog)
        watchdog = window.setTimeout(() => ws.close(), 6500)
      }
      arm()
      ws.onopen = () => ws.send(JSON.stringify({ v: 1, type: 'auth', ticket }))
      ws.onmessage = event => {
        if (ended || socket !== ws) return
        try {
          if (typeof event.data !== 'string' || event.data.length > 131072) throw new Error()
          const frame = JSON.parse(event.data)
          if (frame.v !== 1) throw new Error()
          if (frame.type === 'error') {
            if (!fail(frame.error)) ws.close()
            return
          }
          if (frame.type !== 'state' || frame.seq !== ++seq || frame.data?.role !== role) throw new Error()
          receive(frame.data)
          ws.send(JSON.stringify({ v: 1, type: 'ack', seq }))
          retryMs = 500
          connected.value = true
          arm()
        } catch { ws.close() }
      }
      ws.onclose = retry
      ws.onerror = () => ws.close()
    } catch (e) {
      if (!ended && (!(e instanceof ApiError) || !fail(e.code))) retry()
    }
  }
  void connect()
  return { connected, close }
}

export function useClock(seconds = 1) {
  const now = ref(Math.floor(Date.now() / 1000))
  const timer = window.setInterval(() => { now.value = Math.floor(Date.now() / 1000) }, seconds * 1000)
  onScopeDispose(() => window.clearInterval(timer))
  return now
}
