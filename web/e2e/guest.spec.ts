import { test, expect } from '@playwright/test'
import { accessible, api, assertRevoked, button, createLink, guestToken, id, openGuest, origin, register, revoke } from './support'

test('sign-in, language, accessible responsive controls and session revocation', async ({ page, browser }) => {
  const pageErrors: string[] = []
  page.on('pageerror', e => pageErrors.push(e.name))
  await page.goto('/')
  await expect(page.getByText('Welcome back')).toBeVisible()
  await accessible(page)
  await button(page, 'EN · Switch to Polish').click()
  await button(page, 'Ciemny motyw').click()
  await expect(page.getByText('Witaj ponownie')).toBeVisible()
  await page.setViewportSize({ width: 360, height: 800 })
  await accessible(page)
  await button(page, 'PL · Zmień na angielski').click()
  const user = await register(page)
  const other = await browser.newPage({ baseURL: origin })
  try {
    await accessible(page)
    await other.goto('/login')
    await other.getByLabel('Handle').fill(user.handle)
    await other.locator('#password').fill(user.password)
    await button(other, 'Sign in').click()
    await expect(other.getByText('Hello, Alex!')).toBeVisible()
    await button(page, 'Open menu').click()
    await page.getByRole('link', { name: 'Settings' }).click()
    await button(page, 'End session').click()
    await button(page, 'Confirm').click()
    await expect(other.getByText('Welcome back')).toBeVisible()
    await accessible(page)
    await page.goto('/safety')
    await button(page, 'Emergency stop').click()
    await expect(button(page,'Resume interactions')).toBeVisible()
    await button(page, 'Resume interactions').click()
    await expect(button(page,'Pause interactions')).toBeVisible()
    await button(page,'Enable links').click()
    await expect(button(page,'Suspend all links')).toBeVisible()
    await page.goto('/settings')
    await button(page, 'Ocean').click()
    await page.getByLabel('Display name').fill('Ala')
    await page.getByLabel('Language').selectOption('pl')
    await button(page, 'Save profile').click()
    await expect(page.getByText('Profil zapisany.')).toBeVisible()
    await page.reload()
    await expect(page.getByText('Ustawienia konta')).toBeVisible()
    await expect(page.locator('html')).toHaveAttribute('data-accent', 'ocean')
    await accessible(page)
    // A login in another tab replaces the shared cookie. This page must drop its stale session.
    await api(page, '/auth/login', { handle:user.handle, password:user.password })
    await page.evaluate(() => document.dispatchEvent(new Event('visibilitychange')))
    await expect(page.getByText('Witaj ponownie')).toBeVisible()
    expect(pageErrors).toEqual([])
  } finally { await other.close(); await user.cleanup() }
})

test('PIN and mobile guest, live device, modified payload, acceptance and revocation', async ({ page, browser }) => {
  const user = await register(page)
  let socket: WebSocket | undefined
  try {
    const desktop = await api(page, '/devices/enroll', {
      handle: user.handle, password: user.password, label: 'Workstation', permissions: ['message', 'reaction', 'task'],
    })
    await expect(page.getByText('0 / 1 online')).toBeVisible()
    const pin = '123456'
    const url = await createLink(page, pin)
    await accessible(page)
    const visitor = await openGuest(browser, url)
    await visitor.getByLabel('PIN', { exact: true }).fill('0000')
    await button(visitor, 'Open guest panel').click()
    await expect(visitor.getByText(/Incorrect PIN/)).toBeVisible()
    await visitor.getByLabel('PIN', { exact: true }).fill(pin)
    await button(visitor, 'Open guest panel').click()
    await expect(visitor.getByText('Desktop offline', { exact: true })).toBeVisible()
    await expect(button(visitor, 'Send request')).toBeDisabled()
    await expect(button(visitor, 'Reaction')).toHaveCount(0)
    await accessible(visitor)
    await visitor.reload()
    await expect(visitor.getByText('Guest panel', { exact: true })).toBeVisible()
    const guest = await guestToken(visitor)
    const { ticket } = await api(page, '/socket/ticket', {}, 'POST', desktop.token)
    socket = new WebSocket(origin.replace('http:', 'ws:') + '/ws')
    let generation = ''
    socket.onopen = () => socket!.send(JSON.stringify({ v: 1, type: 'auth', ticket }))
    socket.onmessage = event => {
      const frame = JSON.parse(event.data)
      if (frame.type !== 'state') return
      generation = frame.data.generation
      socket!.send(JSON.stringify({ v: 1, type: 'ack', seq: frame.seq }))
    }
    await expect(button(visitor, 'Send request')).toBeEnabled()
    const denied = await visitor.request.post(origin + '/api/v1/requests', {
      headers: { Authorization: 'Bearer ' + guest, 'X-Interaction-Client': '1' },
      data: { requestId: id(), kind: 'reaction', duration: 5, config: { symbol: 'heart' } },
    })
    expect(denied.status()).toBe(403)
    await visitor.getByLabel('Your message').fill('Hi from a guest')
    await button(visitor, 'Send request').click()
    await expect(visitor.getByText('Awaiting approval')).toBeVisible()
    await button(visitor, 'Cancel request').click()
    await expect(visitor.getByText('Cancelled', { exact: true })).toBeVisible()
    await button(visitor, 'Send request').click()
    await expect(visitor.getByText('Awaiting approval')).toBeVisible()
    const interaction = (await api(visitor, '/guest/session', undefined, 'GET', guest)).requests.find((r: {status:string}) => r.status === 'requested')
    for (const action of ['accept', 'start'])
      await api(page, '/requests/' + interaction.id + '/decision', { action, generation }, 'POST', desktop.token)
    await expect(visitor.getByText('In progress')).toBeVisible()
    await expect(page.getByText('1/3 guests')).toBeVisible()
    await button(page, '1/3 guests').click()
    await expect(page.getByText('2 requests')).toBeVisible()
    await button(page, 'Close').click()
    await revoke(page)
    await assertRevoked(visitor, guest)
    await visitor.context().close()
    await button(page, 'All links').click()
    await expect(page.getByText('Revoked', { exact: true })).toBeVisible()
  } finally { socket?.close(); await user.cleanup() }
})
