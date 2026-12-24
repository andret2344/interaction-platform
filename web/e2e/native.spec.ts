import { test, expect } from '@playwright/test'
import { execFileSync, spawn, spawnSync } from 'node:child_process'
import { setTimeout as delay } from 'node:timers/promises'
import { connect, createServer, type Socket } from 'node:net'
import { once } from 'node:events'
import { api, assertRevoked, button, createLink, guestToken, id, openGuest, register, revoke } from './support'

// An opaque loopback relay lets the test cut only the real receiver's network, without changing the backend.
async function deviceNetwork() {
  const clients = new Set<Socket>()
  let offline = false
  const server = createServer(client => {
    if (offline) { client.destroy(); return }
    const backend = connect(5173, '127.0.0.1')
    clients.add(client)
    client.on('close', () => { clients.delete(client); backend.destroy() })
    client.on('error', () => client.destroy())
    backend.on('error', () => backend.destroy())
    backend.on('close', () => client.destroy())
    client.pipe(backend).pipe(client)
  })
  server.listen(0, '127.0.0.1')
  await once(server, 'listening')
  const address = server.address()
  if (!address || typeof address === 'string') throw new Error('Loopback relay unavailable')
  const cut = () => {
    offline = true
    for (const client of clients) client.destroy()
  }
  return {
    origin: 'http://127.0.0.1:' + address.port,
    cut, restore: () => { offline = false },
    close: () => { cut(); server.close() },
  }
}

// This X11 driver is only for scripts/verify-tray. It never uses the operator's display or desktop profile.
const x = (...args: string[]) => execFileSync('xdotool', args, { encoding: 'utf8' }).trim()
const click = (left: number, top: number, mouse = 1) => x('mousemove', String(left), String(top), 'click', String(mouse))
const input = (value: string) => execFileSync('xdotool', ['type', '--delay', '12', '--file', '-'], { input: value })
const visible = (title: string) => spawnSync('xdotool', ['search', '--onlyvisible', '--name', title]).status === 0
const main = () => visible('^Interaction Platform$')
const invitation = () => visible('^Invitation.*Interaction Platform$')
const tray = () => execFileSync('gdbus', ['call', '--session', '--dest', 'org.kde.StatusNotifierWatcher',
  '--object-path', '/StatusNotifierWatcher', '--method', 'org.freedesktop.DBus.Properties.Get',
  'org.kde.StatusNotifierWatcher', 'RegisteredStatusNotifierItems'], { encoding: 'utf8' }).includes('StatusNotifierItem')
function windowPositions() {
  if (!invitation()) return []
  const ids = x('search', '--onlyvisible', '--name', '^Invitation.*Interaction Platform$').split(/\s+/)
  return ids.map(window => {
    const details = x('getwindowgeometry', '--shell', window)
    const value = (key: string) => Number(details.split('\n').find(line => line.startsWith(key + '='))?.split('=')[1])
    const left = value('X'), top = value('Y')
    expect(left).toBeGreaterThanOrEqual(0)
    expect(top).toBeGreaterThanOrEqual(0)
    expect(left + value('WIDTH')).toBeLessThanOrEqual(1366)
    expect(top + value('HEIGHT')).toBeLessThanOrEqual(850)
    return left + ',' + top
  })
}

function displayed() {
  const window = x('search', '--onlyvisible', '--name', '^Invitation.*Interaction Platform$')
  const capture = spawnSync('magick', ['-version']).status === 0 ? ['magick', 'import'] : ['import']
  const image = execFileSync(capture[0], [...capture.slice(1), '-window', window, '-resize', '200%', 'png:-'])
  const words = execFileSync('tesseract', ['stdin', 'stdout', '-l', 'eng'], { input: image, encoding: 'utf8', stdio: ['pipe', 'pipe', 'ignore'] })
  return words.toLowerCase().includes('coffee together')
}

test('tray delivery, revocation, reconnect, concurrent requests, Stop, restore and exit', async ({ page, browser }) => {
  test.setTimeout(100_000)
  test.skip(process.env.IP_ISOLATED_TRAY !== '1' || !process.env.IP_NATIVE || !process.env.HOME?.includes('/ip-tray-'))
  expect(x('getdisplaygeometry')).toBe('1366 850')
  expect(main()).toBe(false)
  const user = await register(page)
  const network = await deviceNetwork()
  const processUnderTest = spawn(process.env.IP_NATIVE!, [], { stdio: 'ignore' })
  try {
    await expect.poll(main, { message: 'Native dashboard visible' }).toBe(true)
    await expect.poll(tray, { message: 'System tray registration' }).toBe(true)
    await delay(500)
    const dashboard = x('search', '--onlyvisible', '--name', '^Interaction Platform$')
    x('windowminimize', dashboard)
    await expect.poll(main, { message: 'Minimize hides dashboard' }).toBe(false)
    expect(tray()).toBe(true)
    const second = spawnSync(process.env.IP_NATIVE!, [], { stdio: 'ignore', timeout: 7000 })
    expect(second.status).toBe(0)
    await expect.poll(main, { message: 'Second launch restores first process' }).toBe(true)
    expect(x('search', '--onlyvisible', '--name', '^Interaction Platform$')).toBe(dashboard)
    await delay(350)
    click(878, 363)
    x('key', '--delay', '80', 'shift+Tab', 'ctrl+a')
    input(network.origin)
    click(878, 363)
    input(user.handle)
    click(1079, 366)
    input(user.password)
    click(796, 505)
    click(903, 507)
    click(974, 580)
    await expect(page.getByText('1 / 1 online')).toBeVisible()
    const url = await createLink(page)
    click(1217, 93)
    await expect.poll(main).toBe(false)
    expect(tray()).toBe(true)
    const visitor = await openGuest(browser, url)
    await expect(button(visitor, 'Send request')).toBeEnabled()
    await expect(button(visitor, 'Reaction')).toHaveCount(0)
    const token = await guestToken(visitor)
    await visitor.getByLabel('Your message').fill('Coffee together?')
    await visitor.getByLabel('Duration in seconds').fill('90')
    await button(visitor, 'Send request').click()
    await expect(visitor.getByText('Awaiting approval')).toBeVisible()
    await expect.poll(invitation).toBe(true)
    expect(main()).toBe(false)
    await delay(800)
    click(515, 482)
    await expect(visitor.getByText('In progress')).toBeVisible()
    await expect.poll(displayed, { message: 'Message rendered inside the native window' }).toBe(true)
    await revoke(page)
    await assertRevoked(visitor, token)
    await expect.poll(invitation).toBe(false)
    expect((await api(page, '/activity')).interactions[0].status).toBe('cancelled')
    await visitor.context().close()

    const desktop = (await api(page, '/me')).devices[0]
    const extra = await api(page, '/links', {
      deviceId: desktop.id, label: 'Break room', permissions: ['message'], singleUse: false,
      expiresIn: 600, maxGuests: 1, maxRequests: 6, maxConcurrent: 3,
    })
    const resumed = await openGuest(browser, extra.url)
    await expect(button(resumed, 'Send request')).toBeEnabled()
    const access = await guestToken(resumed)
    const submit = () => api(resumed, '/requests', {
      requestId: id(), kind: 'message', config: { text: 'Coffee together?' }, duration: 90,
    }, 'POST', access)
    await submit()
    await expect.poll(invitation).toBe(true)
    network.cut()
    await expect.poll(invitation, { message: 'Disconnect closes the local invitation' }).toBe(false)
    await expect(resumed.getByText('Desktop offline', { exact: true })).toBeVisible()
    await expect(button(resumed, 'Send request')).toBeDisabled()
    expect(main()).toBe(false)
    expect(tray()).toBe(true)
    network.restore()
    await expect(button(resumed, 'Send request')).toBeEnabled({ timeout: 18000 })
    await expect(resumed.getByText('Cancelled', { exact: true })).toBeVisible()
    expect(invitation()).toBe(false)
    expect(main()).toBe(false)
    await submit()
    await expect.poll(invitation).toBe(true)
    await delay(800)
    click(515, 482)
    await expect(resumed.getByText('In progress')).toBeVisible()
    await submit()
    await submit()
    await expect.poll(() => new Set(windowPositions()).size, { message: 'Three distinct on-screen windows' }).toBe(3)
    click(1346, 19, 3)
    await delay(350)
    x('key', '--delay', '120', 'End', 'Up', 'Up', 'Return')
    await expect.poll(invitation, { message: 'Tray Stop clears local activity' }).toBe(false)
    await expect.poll(async () => (await api(page, '/me')).paused).toBe(true)
    expect((await api(page, '/me')).linksSuspended).toBe(true)
    await assertRevoked(resumed, access)
    await expect.poll(async () => (await api(page, '/activity')).interactions
      .filter((entry: { status: string }) => entry.status === 'cancelled').length).toBe(5)
    expect(main()).toBe(false)
    expect(tray()).toBe(true)
    await resumed.context().close()
    x('mousemove', '1346', '19', 'click', '--repeat', '2', '--delay', '85', '1')
    await expect.poll(main).toBe(true)
    await delay(300)
    click(1346, 19, 3)
    await delay(300)
    // The final menu item's y coordinate depends on the panel theme and font metrics.
    x('key', '--delay', '120', 'End', 'Return')
    await expect.poll(() => processUnderTest.exitCode, { message: 'Exit terminates the process' }).toBe(0)
    await expect.poll(tray).toBe(false)
    await expect.poll(async () => (await api(page, '/me')).devices[0].online).toBe(false)
  } finally {
    network.close()
    if (processUnderTest.exitCode === null) processUnderTest.kill('SIGTERM')
    await user.cleanup()
  }
})
