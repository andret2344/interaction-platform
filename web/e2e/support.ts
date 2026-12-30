import { randomBytes } from 'node:crypto'
import { expect, type Page, type Browser } from '@playwright/test'
import { AxeBuilder } from '@axe-core/playwright'
import { origin, socketUrl } from './origin'
import { privateGuestRequest } from './guestPrivacy'

export { origin, socketUrl }
export const id = () => randomBytes(16).toString('hex')
export const button = (page: Page, name: string) => page.getByRole('button', { name, exact: true })
export const api = async (page: Page, path: string, data?: unknown, method = data ? 'POST' : 'GET', token?: string) => {
  const response = await page.request.fetch(origin + '/api/v1' + path, {
    method, data, maxRedirects: 0, headers: { 'X-Yours-Remotely-Client': '1', ...(token && { Authorization: 'Bearer ' + token }) },
  })
  const json = await response.json()
  if (!response.ok()) throw new Error(method + ' ' + path + ' failed with ' + response.status() + ' ' + json.error)
  return json
}
export async function liveDevice(page: Page, user: {handle: string, password: string}, permissions = ['message']) {
  const desktop = await api(page, '/devices/enroll', { handle: user.handle, password: user.password, label: 'Workstation' })
  expect(desktop.permissions).toEqual([])
  await api(page, '/devices/' + desktop.id, { previousPermissions: [], permissions }, 'PATCH', desktop.token)
  const { ticket } = await api(page, '/socket/ticket', { protocol: 2 }, 'POST', desktop.token)
  const socket = new WebSocket(socketUrl)
  let generation = ''
  let requests: {id:string, kind:string, status:string, config:Record<string, unknown>}[] = []
  socket.onopen = () => socket.send(JSON.stringify({ v: 1, type: 'auth', ticket }))
  socket.onmessage = event => {
    const frame = JSON.parse(event.data)
    if (frame.type !== 'state') return
    generation = frame.data.generation
    requests = frame.data.requests
    if (socket.readyState === WebSocket.OPEN) socket.send(JSON.stringify({ v: 1, type: 'ack', seq: frame.seq }))
  }
  await expect.poll(() => !!generation).toBe(true)
  await expect.poll(async () => (await api(page, '/me')).devices[0].online).toBe(true)
  return {
    id: desktop.id as string, close: () => socket.close(), requests: () => requests,
    decide: (id: string, action: string, result = {}) => api(page, '/requests/' + id + '/decision',
      { generation, action, ...(action === 'complete' && { result }) }, 'POST', desktop.token),
  }
}

export async function register(page: Page) {
  const handle = 'browser_' + id().slice(0, 10)
  const password = id()
  await page.goto('/register')
  await page.getByLabel('Display name').fill('Alex')
  await page.getByLabel('Handle').fill(handle)
  await page.locator('#password').fill(password)
  await button(page, 'Create account').click()
  await expect(page.getByText('Hello, Alex!')).toBeVisible()
  return { handle, password, cleanup: (current = password) => api(page, '/me', { password: current }, 'DELETE') }
}
export async function accessible(page: Page) {
  await page.evaluate(() => document.fonts.ready)
  const scan = await new AxeBuilder({ page }).withTags(['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa']).analyze()
  const issues = scan.violations.map(v => ({ rule: v.id, nodes: v.nodes.map(node => node.target) }))
  expect(issues).toEqual([])
  expect(await page.evaluate(() => document.documentElement.scrollWidth <= window.innerWidth)).toBe(true)
}
export async function createLink(page: Page, pin = '', single = false, permissions = ['Message']) {
  await page.getByRole('navigation').getByRole('link', { name: 'Open Links' }).click()
  await button(page, 'Create link').click()
  const dialog = page.getByRole('dialog')
  await dialog.getByLabel('Link label').fill('Coffee break')
  await expect(dialog.getByRole('button', { name: 'Create link' })).toBeDisabled()
  for (const name of permissions) await dialog.locator('label.scope').filter({ hasText: name }).click()
  if (!single) {
    await dialog.getByLabel('Total uses').fill('')
    await dialog.getByLabel('Expires after').selectOption({ label: 'Never' })
  }
  if (pin) await dialog.getByLabel('PIN (optional)').fill(pin)
  await dialog.getByRole('button', { name: 'Create link' }).click()
  const value = await dialog.getByLabel('Guest URL').inputValue()
  expect(value.startsWith(origin + '/guest#l_')).toBe(true)
  await button(page, 'Done').click()
  await expect(dialog).toHaveCount(0)
  return value
}
export async function openGuest(browser: Browser, url: string, serviceWorkers: 'allow' | 'block' = 'allow') {
  const context = await browser.newContext({ baseURL: origin, serviceWorkers, viewport: { width: 390, height: 844 } })
  const page = await context.newPage()
  page.on('request', request => {
    // Continue checking after the page scrubs its fragment, including later submissions.
    if (!privateGuestRequest(request.url(), origin)) expect.soft(false, 'Unexpected guest destination').toBe(true)
  })
  // Keep the capability out of the test name, trace and failure diagnostics.
  await page.evaluate(link => location.replace(link), url)
  await page.waitForURL(origin + '/guest')
  await expect.poll(() => page.evaluate(() => location.hash.length)).toBe(0)
  expect(await context.cookies()).toHaveLength(0)
  return page
}
export async function revoke(page: Page) {
  await button(page, 'Revoke').click()
  await button(page, 'Revoke link').click()
  await expect(page.getByText('Link revoked and sessions closed.')).toBeVisible()
}
export async function assertRevoked(page: Page, token: string) {
  await expect(page.getByText('Session closed')).toBeVisible()
  await expect(button(page, 'Send request')).toHaveCount(0)
  const response = await page.request.post(origin + '/api/v1/requests', {
    headers: { Authorization: 'Bearer ' + token, 'X-Yours-Remotely-Client': '1' },
    data: { requestId: id(), kind: 'message', duration: 30, config: { text: 'No replay' } },
  })
  expect(response.status()).toBe(410)
}
export async function guestToken(page: Page) {
  const token = await page.evaluate(() => sessionStorage.getItem('yr.guest'))
  if (!token) throw new Error('Missing guest credential')
  return token
}
