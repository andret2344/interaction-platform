import assert from 'node:assert/strict'
import { randomBytes } from 'node:crypto'
import { test } from 'node:test'
import { setTimeout as delay } from 'node:timers/promises'

const http = process.env.TEST_API ?? 'http://127.0.0.1:8789/api/v1'
const ws = process.env.TEST_WS ?? 'ws://127.0.0.1:8790/ws'
const id = () => randomBytes(16).toString('hex')
const password = id()
const handle = 'live_' + id().slice(0, 12)
const message = () => ({
  requestId: id(), kind: 'message', config: { text: 'Hello from a guest' }, duration: 20,
})

async function request(method, path, body, token, expected = 200) {
  const headers = { 'X-Interaction-Client': '1', 'Content-Type': 'application/json' }
  if (token?.startsWith('ip_session=')) headers.Cookie = token
  else if (token) headers.Authorization = 'Bearer ' + token
  const res = await fetch(http + path, {
    method, headers, body: body && JSON.stringify(body), signal: AbortSignal.timeout(6000),
  })
  const json = await res.json()
  if (expected !== null) assert.equal(res.status, expected, method + ' ' + path + ' ' + (json.error ?? ''))
  return { ...json, code: res.status, cookie: res.headers.get('set-cookie')?.split(';')[0] }
}

async function until(get, predicate, description) {
  const deadline = Date.now() + 8500
  do {
    const current = await get()
    if (current && predicate(current)) return current
    await delay(50)
  } while (Date.now() < deadline)
  throw new Error('Timed out waiting for ' + description)
}

async function connect(token, rawTicket = null) {
  const ticket = rawTicket ?? (await request('POST', '/socket/ticket', {}, token)).ticket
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
      if (socket.readyState === WebSocket.OPEN) socket.send(JSON.stringify({ v: 1, type: 'ack', seq }))
    }
  }
  const wait = (predicate, description) => until(() => current, predicate, description)
  const first = await wait(() => true, 'first socket frame')
  return { first, wait, ticket, socket }
}

test('live HTTP and WebSocket lifecycle, concurrency, revocation, disconnect and stop', { timeout: 50000 }, async t => {
  const { cookie } = await request('POST', '/auth/register', { handle, password, displayName: 'Example' }, null, 201)
  t.after(() => request('DELETE', '/me', { password }, cookie))
  const device = await request('POST', '/devices/enroll', { handle, password, label: 'Integration', permissions: ['message'] }, null, 201)
  const newLink = async singleUse => {
    const result = await request('POST', '/links', {
      label: 'Test share', deviceId: device.id, expiresIn: 3600, singleUse, permissions: ['message'],
    }, cookie, 201)
    const token = new URL(result.url).hash.slice(1)
    const guest = await request('POST', '/guest/access', { token }, null, 201)
    return { link: result.link.id, guest: guest.token, token }
  }

  const { link, guest } = await newLink(false)
  const info = () => request('GET', '/guest/session', null, guest)
  assert.equal((await info()).online, false)
  assert.equal((await request('POST', '/requests', message(), guest, 409)).error, 'device_unavailable')
  const desktop = await connect(device.token)
  t.after(() => desktop.socket.close())
  assert.equal(desktop.first.role, 'device')
  assert.equal(desktop.first.deviceId, device.id)
  assert.deepEqual(desktop.first.grants[0].permissions, ['message'])
  const replay = await connect(null, desktop.ticket)
  assert.equal(replay.first.error, 'bad_ticket')
  await until(info, s => s.online, 'online presence')
  const panel = await connect(guest)
  t.after(() => panel.socket.close())
  assert.equal(panel.first.role, 'guest')
  const member = await connect(cookie)
  t.after(() => member.socket.close())
  assert.equal(member.first.role, 'member')
  const forbidden = { requestId: id(), kind: 'reaction', config: { symbol: 'heart' }, duration: 5 }
  await request('POST', '/requests', forbidden, guest, 403)
  const body = message()
  const sent = await request('POST', '/requests', body, guest, 201)
  const decision = (action, data = {}, status = 200) => request('POST', '/requests/' + sent.id + '/decision',
    { generation: desktop.first.generation, action, ...data }, device.token, status)
  assert.equal((await request('POST', '/requests', body, guest, 409)).error, 'duplicate_request')
  const live = await desktop.wait(s => s.requests?.some(r => r.id === sent.id), 'arrival')
  assert.equal(live.requests[0].config.text, body.config.text)
  await decision('start', {}, 409)
  await decision('accept', { generation: id() }, 409)
  await decision('accept')
  await decision('start')
  await panel.wait(s => s.requests?.some(r => r.status === 'executing'), 'running')
  await request('DELETE', '/links/' + link, {}, cookie)
  await desktop.wait(s => s.requests?.length === 0 && !s.grants.some(g => g.id === link), 'active cancellation')
  await panel.wait(s => s.error === 'link_revoked', 'guest revocation')
  await decision('complete', { result: {} }, 409)
  await request('POST', '/requests', message(), guest, 410)
  assert.equal((await request('GET', '/activity', null, cookie)).interactions[0].status, 'cancelled')

  const once = await newLink(true)
  const concurrent = await Promise.all([1, 2, 3].map(() => request('POST', '/requests', message(), once.guest, null)))
  assert.deepEqual(concurrent.map(r => r.code).sort(), [201, 410, 410])
  await request('POST', '/guest/access', { token: once.token }, null, 410)
  await desktop.wait(s => s.requests?.length === 1, 'one-use delivery')
  desktop.socket.close()
  await until(infoFor(once.guest), s => !s.online && s.requests[0]?.status === 'cancelled', 'disconnect')
  const restored = await connect(device.token)
  t.after(() => restored.socket.close())
  assert.notEqual(restored.first.generation, desktop.first.generation)
  assert.deepEqual(restored.first.requests, [])
  const last = await newLink(false)
  await until(infoFor(last.guest), s => s.online, 'reconnect')
  await request('POST', '/requests', message(), last.guest, 201)
  await restored.wait(s => s.requests?.length === 1, 'last delivery')
  const stop = await request('POST', '/safety', { action: 'emergency_stop' }, device.token)
  await restored.wait(s => s.paused && s.linksSuspended && !s.requests.length, 'emergency stop')
  await request('POST', '/requests', message(), last.guest, 410)
  await request('POST', '/safety', { action: 'resume', safetyRevision: stop.safetyRevision - 1 }, device.token, 409)
  const resume = await request('POST', '/safety', { action: 'resume', safetyRevision: stop.safetyRevision }, device.token)
  await request('POST', '/guest/access', { token: last.token }, null, 403)
  await request('POST', '/safety', { action: 'enable_links', safetyRevision: resume.safetyRevision }, device.token)
  await request('POST', '/requests', message(), last.guest, 410)
  await restored.wait(s => !s.paused && !s.linksSuspended && !s.requests.length, 'empty resume')
})

function infoFor(token) {
  return () => request('GET', '/guest/session', null, token)
}
