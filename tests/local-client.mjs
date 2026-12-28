import assert from 'node:assert/strict'
import { setTimeout as delay } from 'node:timers/promises'

export async function until(get, predicate, description) {
  const deadline = Date.now() + 8500
  do {
    const current = await get()
    if (current && predicate(current)) return current
    await delay(50)
  } while (Date.now() < deadline)
  throw new Error('Timed out waiting for ' + description)
}

// Test credentials travel only over a local service connection. No redirects or ambient cookies.
export function localClient(http, ws) {
  const local = (url, protocol) => {
    const target = new URL(url)
    return target.protocol === protocol && ['127.0.0.1', 'localhost', '[::1]'].includes(target.hostname) &&
      !target.username && !target.password && !target.search && !target.hash
  }
  const plain = local(http, 'http:') && local(ws, 'ws:')
  const secure = local(http, 'https:') && local(ws, 'wss:') && new URL(http).host === new URL(ws).host
  if (!plain && !secure) throw new Error('Tests require loopback HTTP + WS or same-host HTTPS + WSS')
  async function request(method, path, body, token, expected = 200) {
    const headers = { 'X-Yours-Remotely-Client': '1', 'Content-Type': 'application/json' }
    if (token?.startsWith('yr_session=')) headers.Cookie = token
    else if (token) headers.Authorization = 'Bearer ' + token
    const res = await fetch(http + path, {
      method, headers, redirect: 'error', body: body && JSON.stringify(body), signal: AbortSignal.timeout(6000),
    })
    const json = await res.json()
    if (expected !== null) assert.equal(res.status, expected, method + ' ' + path + ' ' + (json.error ?? ''))
    return { ...json, code: res.status, cookie: res.headers.get('set-cookie')?.split(';')[0] }
  }

  async function connect(token, rawTicket = null, observe = () => {}) {
    const ticket = rawTicket ?? (await request('POST', '/socket/ticket', token.startsWith('d_') ? { protocol: 2 } : {}, token)).ticket
    const socket = new WebSocket(ws)
    let current
    let seq = 0
    socket.onopen = () => socket.send(JSON.stringify({ v: 1, type: 'auth', ticket }))
    socket.onmessage = ({ data }) => {
      const frame = JSON.parse(data)
      assert.equal(frame.v, 1)
      if (frame.type === 'error') {
        current = frame
      } else {
        assert.equal(frame.type, 'state')
        assert.equal(frame.seq, ++seq)
        current = frame.data
        observe(current)
        if (socket.readyState === WebSocket.OPEN) socket.send(JSON.stringify({ v: 1, type: 'ack', seq }))
      }
    }
    const wait = (predicate, description) => until(() => current, predicate, description)
    const first = await wait(() => true, 'first socket frame')
    return { first, wait, ticket, socket }
  }

  return { request, connect }
}
