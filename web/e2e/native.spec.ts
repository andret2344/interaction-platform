import { test, expect } from '@playwright/test'
import { execFileSync, spawn, spawnSync } from 'node:child_process'
import { setTimeout as delay } from 'node:timers/promises'
import { deviceNetwork } from './receiver'
import { desktopCode } from './desktopOffer'
import { api, assertRevoked, button, createLink, guestToken, id, openGuest, register, revoke } from './support'

// This X11 driver is only for scripts/verify-tray. It never uses the operator's display or desktop profile.
const x = (...args: string[]) => execFileSync('xdotool', args, { encoding: 'utf8', timeout: 5000 }).trim()
const click = (left: number, top: number, mouse = 1) => x('mousemove', String(left), String(top), 'click', String(mouse))
const inside = (window: string, left: number, top: number) =>
  x('mousemove', '--window', window, String(left), String(top), 'click', '1')
function focus(window: string) {
  x('windowactivate', '--sync', window)
  expect(x('getactivewindow')).toBe(window)
}
const input = (value: string) => execFileSync('xdotool', ['type', '--delay', '12', '--file', '-'], { input: value })
// xdotool search uses exit 1 for an empty result. A popup may disappear between polls.
function windows(selector: '--name' | '--class', pattern: string, retries = 2): string[] {
  const found = spawnSync('xdotool', ['search', '--onlyvisible', selector, pattern], { encoding: 'utf8' })
  // X may destroy a popup between XQueryTree and XGetWindowAttributes. Get a fresh tree.
  if (found.status !== 0 && retries && found.stderr?.includes('BadWindow')) return windows(selector, pattern, retries - 1)
  if (found.status === 1 && !found.stderr && !found.stdout) return []
  if (found.status !== 0) throw new Error('Could not inspect native windows')
  return found.stdout.trim().split(/\s+/).filter(Boolean)
}
const visible = (title: string) => windows('--name', title).length !== 0
const main = () => visible('^Interaction Platform$')
const interaction = () => visible('^Interaction .+ Interaction Platform$')
const tray = () => execFileSync('gdbus', ['call', '--session', '--dest', 'org.kde.StatusNotifierWatcher',
  '--object-path', '/StatusNotifierWatcher', '--method', 'org.freedesktop.DBus.Properties.Get',
  'org.kde.StatusNotifierWatcher', 'RegisteredStatusNotifierItems'], { encoding: 'utf8' }).includes('StatusNotifierItem')
function windowPositions() {
  const ids = windows('--name', '^Interaction .+ Interaction Platform$')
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

function captureWindow(window: string, crop?: string) {
  const capture = spawnSync('magick', ['-version']).status === 0 ? ['magick', 'import'] : ['import']
  const area = crop ? ['-crop', crop, '+repage'] : []
  return execFileSync(capture[0], [...capture.slice(1), '-window', window, ...area, '-resize', '200%', 'png:-'],
    { maxBuffer: 8 * 1024 * 1024, timeout: 5000 })
}
function containsText(title: string, text: string, crop?: string) {
  const [window] = windows('--name', title)
  if (!window) return false
  const image = captureWindow(window, crop)
  const words = execFileSync('tesseract', ['stdin', 'stdout', '-l', 'eng'], { input: image, encoding: 'utf8', stdio: ['pipe', 'pipe', 'ignore'] })
  return words.toLowerCase().replace(/\s+/g, ' ').includes(text)
}
const displayed = () => containsText('^Interaction .+ Interaction Platform$', 'coffee together')
const unconfirmed = () => containsText('^Interaction Platform$', 'waiting for the service', '850x180+215+62')
function panelMenu() {
  // Select the actual Xfce popup window. An interaction behind it also has an Emergency stop button.
  const panels = windows('--class', '^(wrapper-.*|xfce4-panel)$')
  return panels.find(window => {
    const geometry = Object.fromEntries(x('getwindowgeometry', '--shell', window)
      .split('\n').map(line => line.split('=')))
    return +geometry.X > 850 && +geometry.WIDTH > 100 && +geometry.HEIGHT > 120
  })
}
async function stopFromTray() {
  test.info().annotations.push({ type: 'receiver', description: 'opening-tray-menu' })
  click(1346, 19, 3)
  const locate = () => {
    const window = panelMenu()
    if (!window) return null
    const input = captureWindow(window)
    const words = execFileSync('tesseract', ['stdin', 'stdout', '-l', 'eng', '--psm', '6', 'tsv'],
      { input, encoding: 'utf8', stdio: ['pipe', 'pipe', 'ignore'] })
    const rows = words.trim().split('\n').map(line => line.split('\t'))
    const match = rows.find((row, i) => row[11]?.toLowerCase() === 'emergency' &&
      rows[i + 1]?.[11]?.toLowerCase() === 'stop' && rows[i + 1]?.[4] === row[4])
    if (!match) return null
    return { window, left: Math.floor((+match[6] + +match[8] / 2) / 2), top: Math.floor((+match[7] + +match[9] / 2) / 2) }
  }
  let target: ReturnType<typeof locate> = null
  await expect.poll(() => target = locate(), { message: 'Visible tray Emergency stop label' }).not.toBeNull()
  const position = target as ReturnType<typeof locate>
  if (!position) throw new Error('Missing tray action')
  x('mousemove', '--window', position.window, String(position.left), String(position.top), 'click', '1')
  await expect.poll(panelMenu, { message: 'Tray action selected' }).toBeUndefined()
  test.info().annotations.push({ type: 'receiver', description: 'tray-stop-selected' })
}

test('tray delivery, revocation, reconnect, concurrent requests, Stop, restore and exit', async ({ page, browser }) => {
  test.setTimeout(165_000)
  test.skip(process.env.IP_ISOLATED_TRAY !== '1' || !process.env.IP_NATIVE || !process.env.HOME?.includes('/ip-tray-'))
  expect(x('getdisplaygeometry')).toBe('1366 850')
  expect(main()).toBe(false)
  const user = await register(page)
  const network = await deviceNetwork()
  const processUnderTest = spawn(process.env.IP_NATIVE!, [], {
    stdio: 'ignore', env: { ...process.env, IP_TEST_DESKTOP_ORIGIN: network.origin },
  })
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
    // Restoring a window can change its screen position. Exercise that case deliberately.
    x('windowmove', '--sync', dashboard, '30', '44')
    focus(dashboard)
    await expect.poll(() => containsText('^Interaction Platform$', 'welcome back', '410x64+630+100'),
      { message: 'Enrollment form ready before typing' }).toBe(true)
    inside(dashboard, 725, 188)
    input(user.handle)
    inside(dashboard, 926, 260)
    input(user.password)
    x('key', '--clearmodifiers', 'Return')
    await expect(page.getByText('1 / 1 online')).toBeVisible({ timeout: 15000 })
    await expect(page.getByText(/Open Permissions on your desktop/)).toBeVisible()
    await expect(page.getByText(/Your desktop is ready/)).toHaveCount(0)
    expect((await api(page, '/me')).devices[0].permissions).toEqual([])
    focus(dashboard)
    x('key', '--clearmodifiers', 'ctrl+p')
    await expect.poll(() => containsText('^Interaction Platform$', 'permissions', '405x75+210+0'),
      { message: 'Separate permission editor opened' }).toBe(true)
    // Check Message and Reaction using only the local permission panel's keyboard navigation.
    x('key', '--clearmodifiers', '--delay', '130', 'space', 'Tab', 'Tab', 'Tab', 'space', 'ctrl+s')
    await expect.poll(async () => (await api(page, '/me')).devices[0].permissions).toEqual(['message', 'reaction'])
    await expect(page.getByText(/Your desktop is ready/)).toBeVisible()
    const url = await createLink(page)
    focus(dashboard)
    x('key', '--clearmodifiers', 'alt+F4')
    await expect.poll(main).toBe(false)
    expect(tray()).toBe(true)
    const visitor = await openGuest(browser, url)
    await expect(button(visitor, 'Send request')).toBeEnabled()
    await expect(button(visitor, 'Reaction')).toHaveCount(0)
    const token = await guestToken(visitor)
    const launch = 'interaction-platform://invite/' + await desktopCode(visitor)
    const forwarded = spawnSync(process.env.IP_NATIVE!, ['--invite', launch], { stdio: 'ignore', timeout: 7000 })
    expect(forwarded.status).toBe(0)
    await expect.poll(() => containsText('^Interaction Platform$', 'guest panel', '820x62+216+80'),
      { message: 'Tray launch opened a guest view in the original window' }).toBe(true)
    expect(x('search', '--onlyvisible', '--name', '^Interaction Platform$')).toBe(dashboard)
    await expect.poll(() => containsText('^Interaction Platform$', 'desktop online', '520x80+236+132'),
      { message: 'Browser visit continued with the same target' }).toBe(true)
    expect((await api(visitor, '/guest/session', undefined, 'GET', token)).requests).toHaveLength(0)
    focus(dashboard)
    x('key', '--clearmodifiers', 'Escape', 'alt+F4')
    await expect.poll(main, { message: 'Guest view returned to the dashboard tray' }).toBe(false)
    await visitor.getByLabel('Your message').fill('Coffee together?')
    await visitor.getByLabel('Duration in seconds').fill('90')
    await button(visitor, 'Send request').click()
    await expect(visitor.getByText('In progress')).toBeVisible()
    await expect.poll(interaction).toBe(true)
    expect(main()).toBe(false)
    await expect.poll(displayed, { message: 'Message rendered inside the native window' }).toBe(true)
    await revoke(page)
    await assertRevoked(visitor, token)
    await expect.poll(interaction).toBe(false)
    expect((await api(page, '/activity')).interactions[0].status).toBe('cancelled')
    await visitor.context().close()

    const desktop = (await api(page, '/me')).devices[0]
    const extra = await api(page, '/links', {
      delivery: 'automatic', safetyRevision: (await api(page,'/me')).safetyRevision,
      deviceId: desktop.id, label: 'Break room', permissions: ['message', 'reaction'], singleUse: false,
      expiresIn: 600, maxGuests: 1, maxRequests: 6, maxConcurrent: 3,
    })
    const resumed = await openGuest(browser, extra.url)
    await expect(button(resumed, 'Send request')).toBeEnabled()
    const access = await guestToken(resumed)
    const draft = id()
    await resumed.getByLabel('Your message').fill(draft)
    await api(resumed, '/requests', {
      requestId: id(), kind: 'reaction', config: { symbol: 'heart' }, duration: 5,
    }, 'POST', access)
    await expect.poll(interaction).toBe(true)
    await api(page, '/links/' + extra.link.id, { removePermissions: ['reaction'] }, 'PATCH')
    await expect.poll(interaction, { message: 'Removing one permission closes the affected interaction' }).toBe(false)
    await expect(button(resumed, 'Reaction')).toHaveCount(0)
    await expect(resumed.getByLabel('Your message')).toHaveValue(draft)
    await expect(resumed.getByText('Cancelled', { exact: true })).toHaveCount(1)
    expect(await guestToken(resumed) === access).toBe(true)
    expect(main()).toBe(false)
    expect(tray()).toBe(true)
    const submit = () => api(resumed, '/requests', {
      requestId: id(), kind: 'message', config: { text: 'Coffee together?' }, duration: 90,
    }, 'POST', access)
    await submit()
    await expect.poll(interaction).toBe(true)
    network.cut()
    await expect.poll(interaction, { message: 'Disconnect closes the local interaction' }).toBe(false)
    await expect(resumed.getByText('Desktop offline', { exact: true })).toBeVisible()
    await expect(button(resumed, 'Send request')).toBeDisabled()
    expect(main()).toBe(false)
    expect(tray()).toBe(true)
    network.restore()
    await expect(button(resumed, 'Send request')).toBeEnabled({ timeout: 18000 })
    await expect(resumed.getByText('Cancelled', { exact: true })).toHaveCount(2)
    expect(interaction()).toBe(false)
    expect(main()).toBe(false)
    await submit()
    await expect.poll(interaction).toBe(true)
    await expect(resumed.getByText('In progress')).toBeVisible()
    await submit()
    await submit()
    await expect.poll(() => new Set(windowPositions()).size, { message: 'Three distinct on-screen windows' }).toBe(3)
    await stopFromTray()
    await expect.poll(interaction, { message: 'Tray Stop clears local activity' }).toBe(false)
    await expect.poll(async () => (await api(page, '/me')).paused).toBe(true)
    expect((await api(page, '/me')).linksSuspended).toBe(true)
    await assertRevoked(resumed, access)
    await expect.poll(async () => (await api(page, '/activity')).interactions
      .filter((entry: { status: string }) => entry.status === 'cancelled').length).toBe(6)
    expect(main()).toBe(false)
    expect(tray()).toBe(true)
    await resumed.context().close()

    // An account resume does not lift the local veto. A second stop must sync after the outage.
    const online = async () => (await api(page, '/me')).devices[0].online
    await expect.poll(online).toBe(true)
    network.cut()
    await expect.poll(online).toBe(false)
    const paused = await api(page, '/me')
    const enabled = await api(page, '/safety', { action: 'resume', safetyRevision: paused.safetyRevision })
    await api(page, '/safety', { action: 'enable_links', safetyRevision: enabled.safetyRevision })
    await stopFromTray()
    x('mousemove', '1346', '19', 'click', '--repeat', '2', '--delay', '85', '1')
    await expect.poll(main).toBe(true)
    await expect.poll(unconfirmed, { message: 'Local-only warning during outage' }).toBe(true)
    test.info().annotations.push({ type: 'receiver', description: 'offline-stop-indicated' })
    expect(await api(page, '/me')).toMatchObject({ paused: false, linksSuspended: false })
    network.restore()
    await expect.poll(online, { timeout: 20000 }).toBe(true)
    expect(await api(page, '/me')).toMatchObject({ paused: true, linksSuspended: true })
    await expect.poll(unconfirmed).toBe(false)
    test.info().annotations.push({ type: 'receiver', description: 'stop-synchronized' })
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
