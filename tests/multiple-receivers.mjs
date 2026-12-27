import assert from 'node:assert/strict'
import { randomBytes } from 'node:crypto'
import { until } from './local-client.mjs'

const message = () => ({
  requestId: randomBytes(16).toString('hex'), kind: 'message', config: { text: 'Sample' }, duration: 30,
})
const stopped = state => state.paused && state.linksSuspended && !state.requests.length && !state.grants.length

// Use the caller's disposable account and leave its original receiver connected throughout.
export async function verifyMultipleReceivers(t, { request, connect }, account, cookie) {
  const open = async (token, observe) => {
    const stream = await connect(token, null, observe)
    t.after(() => stream.socket.close())
    return stream
  }
  const targets = []
  for (let i = 1; i <= 3; i++) {
    const label = 'Receiver ' + i
    const permissions = ['message']
    const device = await request('POST', '/devices/enroll', { ...account, label }, null, 201)
    assert.deepEqual(device.permissions, [])
    await request('PATCH', '/devices/' + device.id, { previousPermissions: [], permissions }, device.token)
    const shared = await request('POST', '/links', {
      delivery: 'automatic', safetyRevision: (await request('GET', '/me', null, cookie)).safetyRevision,
      label, deviceId: device.id, expiresIn: 600, singleUse: false, permissions,
      maxGuests: 3, maxConcurrent: 1, maxRequests: 5,
    }, cookie, 201)
    const target = { device, link: shared.link.id, token: new URL(shared.url).hash.slice(1) }
    target.stream = await open(device.token, state => {
      if (stopped(state)) target.stoppedAt ??= performance.now()
    })
    assert.equal(target.stream.first.role, 'device')
    assert.ok(target.stream.first.deviceId === device.id)
    targets.push(target)
  }
  await until(() => request('GET', '/me', null, cookie),
    profile => targets.every(({ device }) => profile.devices.some(d => d.id === device.id && d.online)),
    'three acknowledged device sessions')

  const visit = async (token, idle) => {
    const guest = await request('POST', '/guest/access', { token }, null, 201)
    const stream = await open(guest.token, state => {
      if (idle) assert.equal(state.requests.length, 0, 'Another guest received a private request')
    })
    assert.equal(stream.first.role, 'guest')
    assert.equal(stream.first.online, true)
    return { token: guest.token, stream }
  }
  await Promise.all(targets.map(async target => {
    target.guests = await Promise.all([false, true, true].map(idle => visit(target.token, idle)))
  }))
  const guests = targets.flatMap(target => target.guests)
  const idle = targets.flatMap(target => target.guests.slice(1))
  assert.equal(new Set(guests.map(g => g.stream.first.sessionId)).size, 9)

  const decide = (target, action, result, status) => request('POST', '/requests/' + target.id + '/decision',
    { generation: target.stream.first.generation, action, result }, target.device.token, status)
  await Promise.all(targets.map(async target => {
    const sender = target.guests[0]
    target.id = (await request('POST', '/requests', message(), sender.token, 201)).id
    const onlyOurs = status => state => state.requests?.length === 1 &&
      state.requests[0].id === target.id && state.requests[0].status === status
    const received = await target.stream.wait(onlyOurs('requested'), 'isolated delivery')
    assert.ok(received.grants.length === 1 && received.grants[0].id === target.link)
    await decide(target, 'claim')
    await decide(target, 'start')
    await target.stream.wait(onlyOurs('executing'), 'executing on the designated device')
    await sender.stream.wait(onlyOurs('executing'), 'executing in the sending visit')
  }))
  for (const guest of idle) {
    assert.equal((await request('GET', '/guest/session', null, guest.token)).requests.length, 0)
  }
  assert.equal((await request('POST', '/requests', message(), idle[0].token, 409)).error, 'busy')

  // Overlap fresh submissions with account-wide withdrawal from just one enrolled device.
  const start = performance.now()
  const attempts = idle.map(guest => request('POST', '/requests', message(), guest.token, null))
  const [cut, responses] = await Promise.all([
    request('POST', '/safety', { action: 'emergency_stop' }, targets[0].device.token),
    Promise.all(attempts),
    ...targets.map(target => target.stream.wait(stopped, 'account-wide Stop')),
    ...guests.map(guest => guest.stream.wait(s => s.error === 'link_revoked', 'all visits ended')),
  ])
  for (const result of responses) {
    assert.ok((result.code === 409 && result.error === 'busy') || (result.code === 410 && result.error === 'link_revoked'))
  }
  const elapsed = Math.max(...targets.map(target => target.stoppedAt)) - start
  assert.ok(Number.isFinite(elapsed) && elapsed >= 0)
  t.diagnostic('Three active receivers, nine visits, six competing submissions. Last stopped snapshot ' + elapsed.toFixed(1) + ' ms')
  await Promise.all(targets.map(async target => {
    await decide(target, 'complete', {}, 409)
    const detail = await request('GET', '/activity/' + target.id, null, cookie)
    assert.deepEqual(detail.timeline.map(row => row.status), ['requested', 'accepted', 'executing', 'cancelled'])
  }))
  const stale = await request('POST', '/safety',
    { action: 'resume', safetyRevision: cut.safetyRevision - 1 }, targets[1].device.token, 409)
  assert.equal(stale.error, 'safety_changed')
  const resume = await request('POST', '/safety', { action: 'resume', safetyRevision: cut.safetyRevision }, cookie)
  let current = await request('POST', '/safety', { action: 'enable_links', safetyRevision: resume.safetyRevision }, cookie)
  await Promise.all(guests.map(guest => request('GET', '/guest/session', null, guest.token, 410)))
  for (const target of targets) {
    await target.stream.wait(s => s.paused && s.linksSuspended && !s.requests.length &&
      s.safetyRevision === current.safetyRevision, 'web resume leaves the device stopped')
    for (const action of ['resume', 'enable_links'])
      current = await request('POST', '/safety', { action, safetyRevision: current.safetyRevision }, target.device.token)
    await target.stream.wait(s => !s.paused && !s.linksSuspended && !s.requests.length && s.grants.length === 1, 'no replay')
    await request('DELETE', '/devices/' + target.device.id, {}, cookie)
    current = await request('GET', '/me', null, cookie)
    await target.stream.wait(s => s.error === 'unauthorized', 'individual device retired')
  }
}
