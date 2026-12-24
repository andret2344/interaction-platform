import { test, expect } from '@playwright/test'
import { execFileSync, spawn, spawnSync } from 'node:child_process'
import { setTimeout as delay } from 'node:timers/promises'
import { api, assertRevoked, button, createLink, guestToken, openGuest, register, revoke } from './support'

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
function displayed() {
  const window = x('search', '--onlyvisible', '--name', '^Invitation.*Interaction Platform$')
  const capture = spawnSync('magick', ['-version']).status === 0 ? ['magick', 'import'] : ['import']
  const image = execFileSync(capture[0], [...capture.slice(1), '-window', window, '-resize', '200%', 'png:-'])
  const words = execFileSync('tesseract', ['stdin', 'stdout', '-l', 'eng'], { input: image, encoding: 'utf8', stdio: ['pipe', 'pipe', 'ignore'] })
  return words.toLowerCase().includes('coffee together')
}

test('real desktop receives in tray, revocation stops display, restore and exit', async ({ page, browser }) => {
  test.skip(process.env.IP_ISOLATED_TRAY !== '1' || !process.env.IP_NATIVE || !process.env.HOME?.includes('/ip-tray-'))
  expect(x('getdisplaygeometry')).toBe('1366 850')
  expect(main()).toBe(false)
  const user = await register(page)
  const processUnderTest = spawn(process.env.IP_NATIVE!, [], { stdio: 'ignore' })
  try {
    await expect.poll(main, { message: 'Native dashboard visible' }).toBe(true)
    await expect.poll(tray, { message: 'System tray registration' }).toBe(true)
    await delay(500)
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
    await delay(250)
    click(515, 482)
    await expect(visitor.getByText('In progress')).toBeVisible()
    await expect.poll(displayed, { message: 'Message rendered inside the native window' }).toBe(true)
    await revoke(page)
    await assertRevoked(visitor, token)
    await expect.poll(invitation).toBe(false)
    expect((await api(page, '/activity')).interactions[0].status).toBe('cancelled')
    await visitor.context().close()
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
    if (processUnderTest.exitCode === null) processUnderTest.kill('SIGTERM')
    await user.cleanup()
  }
})
