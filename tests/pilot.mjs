import assert from 'node:assert/strict'
import { randomBytes } from 'node:crypto'
import { test } from 'node:test'
import { localClient, until } from './local-client.mjs'
import { verifyMultipleReceivers } from './multiple-receivers.mjs'

// A bounded, opt-in measurement on a disposable service. This does not claim production capacity.
const origin = process.env.YR_TEST_ORIGIN ?? 'http://127.0.0.1:5173'
assert.ok(['http://127.0.0.1:5173', 'https://127.0.0.1:5173'].includes(origin))
const { request, connect } = localClient(origin + '/api/v1', origin.replace(/^http/, 'ws') + '/ws')
const id = () => randomBytes(16).toString('hex')
const paths = ['/me', '/links?view=current', '/links?view=all', '/connections', '/activity', '/flows',
  '/activity/requests?filter=guests', '/activity/security']
const ms = n => n.toFixed(1) + ' ms'

test('loopback reads and emergency stop with a live receiver', { timeout: 90000 }, async t => {
  assert.ok(process.env.APP_ENV === 'test' && process.env.APP_ORIGIN === origin,
    'Use a disposable local APP_ENV=test stack. See docs/TESTING.md.')
  const account = { handle: 'pilot_' + id().slice(0, 10), password: id() }
  const { cookie } = await request('POST', '/auth/register', { ...account, displayName: 'Sample' }, null, 201)
  let desktop
  t.after(async () => {
    desktop?.socket.close()
    await request('DELETE', '/me', { password: account.password }, cookie)
  })
  const device = await request('POST', '/devices/enroll', { ...account, label: 'Sample' }, null, 201)
  assert.deepEqual(device.permissions, [])
  await request('PATCH', '/devices/' + device.id, { previousPermissions: [], permissions: ['message'] }, device.token)
  const shared = await request('POST', '/links', {
    delivery: 'automatic', safetyRevision: (await request('GET', '/me', null, cookie)).safetyRevision,
    label: 'Check', deviceId: device.id, expiresIn: 600, singleUse: false, permissions: ['message'],
  }, cookie, 201)
  const token = new URL(shared.url).hash.slice(1)
  let seen = null
  desktop = await connect(device.token, null, frame => {
    if (frame.paused && frame.linksSuspended && !frame.requests.length) seen ??= performance.now()
  })
  assert.equal(desktop.first.role, 'device')
  assert.equal(desktop.first.deviceId, device.id)
  const read = async index => {
    const start = performance.now()
    const result = await request('GET', paths[index % paths.length], undefined, cookie)
    assert.equal(result.code, 200)
    return performance.now() - start
  }
  const burst = (width, offset = 0) => Promise.all(Array.from({ length: width }, (_, index) => read(index + offset)))
  await burst(3)
  for (const width of [1, 3, 6, 9]) {
    const sample = []
    for (let i = 0; i < 20; i++) sample.push(...await burst(width, i))
    sample.sort((a, b) => a - b)
    const p = fraction => ms(sample[Math.ceil(fraction * sample.length) - 1])
    t.diagnostic('Reads at concurrency ' + width + ' (n=' + sample.length + ') p50 ' + p(.5) + ', p95 ' + p(.95) + ', max ' + p(1))
  }

  for (const width of [1, 6, 9, 'enroll']) {
    const guest = (await request('POST', '/guest/access', { token }, null, 201)).token
    const session = () => request('GET', '/guest/session', undefined, guest)
    await until(session, data => data.online, 'online presence')
    const message = () => ({ requestId: id(), kind: 'message', config: { text: 'Sample' }, duration: 30 })
    const sent = await request('POST', '/requests', message(), guest, 201)
    await desktop.wait(data => data.requests?.some(r => r.id === sent.id), 'new request')
    for (const action of ['claim', 'start'])
      await request('POST', '/requests/' + sent.id + '/decision', { action, generation: desktop.first.generation }, device.token)
    await desktop.wait(data => data.requests?.some(r => r.id === sent.id && r.status === 'executing'), 'active request')
    seen = null
    // Six legitimate enrollments occupy up to six normal PHP workers with password verification.
    // Including the four active receivers, this stays within the ten per-handle proofs.
    const traffic = width === 'enroll' ? Promise.all(Array.from({ length: 6 }, (_, index) =>
      request('POST', '/devices/enroll', { ...account, label: 'Idle ' + index }, null, 201)
    )) : burst(width)
    const label = width === 'enroll' ? 'six parallel enrollments' : width + ' overlapping reads'
    const start = performance.now()
    const [stopped] = await Promise.all([
      request('POST', '/safety', { action: 'emergency_stop' }, cookie).then(state => ({ ...state, at: performance.now() })),
      traffic,
      desktop.wait(data => data.paused && data.linksSuspended && !data.requests.length, 'receiver cut-off'),
    ])
    assert.ok(stopped.paused && stopped.linksSuspended && seen !== null)
    await request('POST', '/requests', message(), guest, 410)
    const history = await request('GET', '/activity', undefined, cookie)
    assert.equal(history.interactions.find(row => row.id === sent.id)?.status, 'cancelled')
    t.diagnostic('Stop with ' + label + ', HTTP ' + ms(stopped.at - start) + ', receiver snapshot ' + ms(seen - start))
    const resume = await request('POST', '/safety', { action: 'resume', safetyRevision: stopped.safetyRevision }, device.token)
    await request('POST', '/safety', { action: 'enable_links', safetyRevision: resume.safetyRevision }, device.token)
    await desktop.wait(data => !data.paused && !data.linksSuspended && !data.requests.length, 'empty resume')
    await request('GET', '/guest/session', undefined, guest, 410)
  }
  await verifyMultipleReceivers(t, { request, connect }, account, cookie)
})
