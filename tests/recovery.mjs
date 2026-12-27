import assert from 'node:assert/strict'
import { randomBytes } from 'node:crypto'
import { localClient, until } from './local-client.mjs'

const { request, connect } = localClient('http://127.0.0.1:5173/api/v1', 'ws://127.0.0.1:5173/ws')
const id = () => randomBytes(16).toString('hex')
const message = () => ({ requestId: id(), kind: 'message', config: { text: 'Sample' }, duration: 30 })
const panel = guest => request('GET', '/guest/session', undefined, guest)

// The harness owns a disposable cache and gateway. The clients see only the live public API.
export async function verifyRecovery(t, { stopCache, startCache, restartGateway }) {
  const account = { handle: 'recovery_' + id().slice(0, 10), password: id() }
  const { cookie } = await request('POST', '/auth/register', { ...account, displayName: 'Sample' }, null, 201)
  let desktop, visitor
  t.after(async () => {
    desktop?.socket.close()
    visitor?.socket.close()
    await request('DELETE', '/me', { password: account.password }, cookie)
  })
  const device = await request('POST', '/devices/enroll', {
    ...account, label: 'Sample',
  }, null, 201)
  assert.deepEqual(device.permissions, [])
  await request('PATCH', '/devices/' + device.id, { previousPermissions: [], permissions: ['message'] }, device.token)
  const share = async () => {
    const { link, url } = await request('POST', '/links', {
      delivery: 'automatic', safetyRevision: (await request('GET', '/me', null, cookie)).safetyRevision,
      label: 'Test', maxConcurrent: 2, deviceId: device.id,
      permissions: ['message'], singleUse: false, expiresIn: 600,
    }, cookie, 201)
    const token = new URL(url).hash.slice(1)
    const { token: guest } = await request('POST', '/guest/access', { token }, null, 201)
    return { id: link.id, token, guest }
  }
  const send = async guest => {
    await until(() => panel(guest), data => data.online, 'receiver online')
    const { id } = await request('POST', '/requests', message(), guest, 201)
    await desktop.wait(s => s.requests?.some(r => r.id === id), 'pending delivery')
    return id
  }
  const execute = async guest => {
    const id = await send(guest)
    for (const action of ['claim', 'start'])
      await request('POST', '/requests/' + id + '/decision', { action, generation: desktop.first.generation }, device.token)
    await desktop.wait(s => s.requests?.some(r => r.id === id && r.status === 'executing'), 'active delivery')
    return id
  }
  const rejectLateResult = id => request('POST', '/requests/' + id + '/decision', {
    generation: desktop.first.generation, action: 'complete', result: {},
  }, device.token, 409)

  const a = await share()
  const b = await share()
  let observed
  desktop = await connect(device.token, null, frame => {
    if (frame.paused && frame.linksSuspended && !frame.requests.length) observed ??= performance.now()
  })
  visitor = await connect(b.guest)
  await send(a.guest)
  const active = await execute(b.guest)
  const { ticket } = await request('POST', '/socket/ticket', {}, cookie)

  try {
    await stopCache()
    const outage = performance.now()
    // Operations requiring Redis must fail closed. Existing credentials still permit withdrawal.
    await request('GET', '/health', undefined, null, 503)
    await request('POST', '/socket/ticket', {}, cookie, 503)
    await request('POST', '/guest/access', { token: b.token }, null, 503)
    await request('POST', '/requests', message(), b.guest, 503)
    t.diagnostic('Four unavailable operations took ' + (performance.now() - outage).toFixed(1) + ' ms')
    await request('DELETE', '/links/' + a.id, {}, cookie)
    await request('GET', '/guest/session', undefined, a.guest, 410)
    await desktop.wait(s => {
      assert.equal(desktop.socket.readyState, WebSocket.OPEN, 'Device connection ended before withdrawal')
      return s.requests?.length === 1 && s.requests[0].id === active
    }, 'withdraw just one link')

    const start = performance.now()
    const stop = await request('POST', '/safety', { action: 'emergency_stop' }, device.token)
    const response = performance.now()
    await desktop.wait(s => s.paused && s.linksSuspended && !s.requests.length &&
      s.safetyRevision === stop.safetyRevision, 'periodic safety snapshot')
    await visitor.wait(s => s.error === 'link_revoked', 'guest session ended')
    const { interactions } = await request('GET', '/activity', undefined, cookie)
    assert.equal(interactions.length, 2)
    assert.ok(interactions.every(row => row.status === 'cancelled'))
    await rejectLateResult(active)
    t.diagnostic('Stop without Redis, HTTP ' + (response - start).toFixed(1) +
      ' ms, receiver snapshot ' + (observed - start).toFixed(1) + ' ms')
  } finally {
    await startCache()
  }
  await until(() => request('GET', '/health', undefined, null, null), r => r.status === 'ready', 'cache recovery')
  const lost = await connect(null, ticket)
  lost.socket.close()
  assert.equal(lost.first.error, 'bad_ticket')
  const current = await request('GET', '/me', undefined, cookie)
  assert.ok(current.paused && current.linksSuspended)
  const resume = await request('POST', '/safety', { action: 'resume', safetyRevision: current.safetyRevision }, device.token)
  await request('POST', '/safety', { action: 'enable_links', safetyRevision: resume.safetyRevision }, device.token)
  await desktop.wait(s => !s.paused && !s.linksSuspended && !s.requests.length, 'empty resume')
  await request('GET', '/guest/session', undefined, b.guest, 410)
  await request('POST', '/guest/access', { token: a.token }, null, 410)

  // A new visit through the unrevoked link is allowed. Its running action must die with the worker.
  const { token: fresh } = await request('POST', '/guest/access', { token: b.token }, null, 201)
  const running = await execute(fresh)
  const generation = desktop.first.generation
  await restartGateway()
  await until(() => panel(fresh), data => !data.online &&
    data.requests.some(r => r.id === running && r.status === 'cancelled'), 'retirement of the prior generation')
  await rejectLateResult(running)
  await until(() => desktop.socket.readyState, state => state === WebSocket.CLOSED, 'previous socket closed')
  desktop = await connect(device.token)
  assert.ok(desktop.first.generation !== generation && desktop.first.requests.length === 0)
  const next = await send(fresh)
  await request('POST', '/requests/' + next + '/cancel', {}, fresh)
  await desktop.wait(s => s.requests?.length === 0, 'cancellation after recovery')
}
