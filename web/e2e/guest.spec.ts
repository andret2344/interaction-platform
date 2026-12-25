import { test, expect } from '@playwright/test'
import { accessible, api, assertRevoked, button, createLink, guestToken, id, openGuest, origin, register, revoke } from './support'

// Only these two cases deliberately intercept specific requests. In WebKit, an active
// service worker can consume the interception even when it lets the request through.
test.use({ serviceWorkers: 'block' })

test('sign-in, language, accessible responsive controls and session revocation', async ({ page, browser }) => {
  test.setTimeout(85_000)
  const pageErrors: string[] = []
  page.on('pageerror', e => pageErrors.push(e.name))
  await page.goto('/')
  await expect(page.getByText('Welcome back')).toBeVisible()
  await expect(page).toHaveTitle('Sign in · Interaction Platform')
  await page.getByRole('link', { name: 'Create an account' }).press('Enter')
  await expect(page.getByRole('heading', { name: 'Create an account' })).toBeFocused()
  await page.getByRole('link', { name: 'Sign in' }).press('Enter')
  await expect(page.getByRole('heading', { name: 'Welcome back' })).toBeFocused()
  await accessible(page)
  await button(page, 'EN · Switch to Polish').click()
  await button(page, 'Ciemny motyw').click()
  await expect(page.getByText('Witaj ponownie')).toBeVisible()
  await expect(page).toHaveTitle('Zaloguj się · Interaction Platform')
  await page.setViewportSize({ width: 360, height: 800 })
  await accessible(page)
  await button(page, 'PL · Zmień na angielski').click()
  const user = await register(page)
  let password = user.password
  const other = await browser.newPage({ baseURL: origin })
  try {
    await accessible(page)
    // Lose exactly one profile read, then rely on an unchanged heartbeat to recover.
    const presence = page.getByRole('link', { name: 'No desktop online' })
    await expect(presence).toBeInViewport()
    await page.setViewportSize({ width: 820, height: 900 })
    await expect(presence).toBeInViewport()
    await accessible(page)
    await page.setViewportSize({ width: 360, height: 800 })
    await page.route('**/api/v1/me', route => route.abort('failed'), { times: 1 })
    await api(page, '/me', { displayName: 'Alex R.', locale: 'en' }, 'PATCH')
    await expect(page.getByText('Check your internet connection and try again.')).toBeVisible()
    await expect(page.getByText('Hello, Alex R.!')).toBeVisible({ timeout: 8000 })
    await other.goto('/login')
    await other.getByLabel('Handle').fill(user.handle)
    await other.locator('#password').fill(user.password)
    await button(other, 'Sign in').click()
    await expect(other.getByText('Hello, Alex R.!')).toBeVisible()
    const opener = button(page, 'Open menu')
    await opener.press('Enter')
    const menu = page.getByRole('dialog', { name: 'Menu' })
    await expect(button(page, 'Close menu')).toBeFocused()
    await page.keyboard.press('Escape')
    await expect(opener).toBeFocused()
    await page.keyboard.press('Enter')
    const menuStop = menu.getByRole('button', { name: 'Emergency stop' })
    await expect(menuStop).toBeInViewport()
    await expect(menuStop).not.toBeFocused()
    // A failed attempt must stay visible inside and outside the inert page.
    await page.route('**/api/v1/safety', route => route.abort('failed'), { times: 1 })
    await menuStop.press('Enter')
    await expect(menu.getByRole('alert')).toContainText('Stop is unconfirmed')
    await page.getByRole('link', { name: 'Settings' }).press('Enter')
    await expect(page.getByRole('main', { name: 'Settings' })).toBeFocused()
    await expect(page).toHaveTitle('Settings · Interaction Platform')
    await expect(page.locator('.member-header').getByRole('alert')).toContainText('Stop is unconfirmed')
    await button(page, 'End session').click()
    await button(page, 'Confirm').click()
    await expect(other.getByText('Welcome back')).toBeVisible()
    await accessible(page)
    await other.getByLabel('Handle').fill(user.handle)
    await other.locator('#password').fill(password)
    await button(other, 'Sign in').click()
    await expect(other.getByText('Hello, Alex R.!')).toBeVisible()
    await button(page, 'Change password').click()
    const modal = page.getByRole('dialog')
    const stop = modal.getByRole('button', { name: 'Emergency stop' })
    await expect(stop).not.toBeFocused()
    await expect(modal.getByRole('alert')).toContainText('Stop is unconfirmed')
    await stop.click()
    await expect(modal.getByText('Interactions paused. Open Links are off.')).toBeVisible()
    await expect(page.locator('.stop-failed')).toHaveCount(0)
    await accessible(page)
    const replacement = id()
    await modal.locator('[name=current-password]').fill(id())
    await modal.locator('[name=new-password]').fill(replacement)
    await modal.locator('[name=confirm-password]').fill(id())
    await button(page, 'Change and sign out').click()
    await expect(modal.getByText('The new passwords do not match.')).toBeVisible()
    await modal.locator('[name=confirm-password]').fill(replacement)
    await button(page, 'Change and sign out').click()
    await expect(modal.getByText('The current password is incorrect.')).toBeVisible()
    await modal.locator('[name=current-password]').fill(password)
    await button(page, 'Change and sign out').click()
    await expect(page.getByText('Welcome back')).toBeVisible()
    await expect(other.getByText('Welcome back')).toBeVisible()
    password = replacement
    await page.getByLabel('Handle').fill(user.handle)
    await page.locator('#password').fill(password)
    await button(page, 'Sign in').click()
    await expect(page.getByText('Hello, Alex R.!')).toBeVisible()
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
    await api(page, '/auth/login', { handle:user.handle, password })
    await page.evaluate(() => document.dispatchEvent(new Event('visibilitychange')))
    await expect(page.getByText('Witaj ponownie')).toBeVisible()
    expect(pageErrors).toEqual([])
  } finally { await other.close(); await user.cleanup(password) }
})

test('PIN and mobile guest, live device, modified payload, acceptance and revocation', async ({ page, browser }) => {
  test.setTimeout(90_000)
  const user = await register(page)
  let socket: WebSocket | undefined
  try {
    const desktop = await api(page, '/devices/enroll', {
      handle: user.handle, password: user.password, label: 'Workstation', permissions: ['message', 'reaction', 'task'],
    })
    await expect(page.getByText('0 / 1 online')).toBeVisible()
    await page.goto('/safety')
    await expect(page.getByText('1 browser session · 1 desktop', { exact:true })).toBeVisible()
    const pin = '123456'
    const url = await createLink(page, pin)
    await accessible(page)
    const visitor = await openGuest(browser, url, 'block')
    const pinField = visitor.getByLabel('PIN', { exact: true })
    await pinField.fill('0000')
    await button(visitor, 'Open guest panel').click()
    await expect(visitor.getByText(/Incorrect PIN/)).toBeVisible()
    await expect(pinField).toBeFocused()
    await expect(pinField).toHaveAccessibleDescription(/Incorrect PIN/)
    await button(visitor, 'EN · Switch to Polish').click()
    await expect(visitor.getByText(/Nieprawidłowy PIN/)).toBeVisible()
    await button(visitor, 'PL · Zmień na angielski').click()
    await pinField.fill(pin)
    await pinField.press('Enter')
    await expect(visitor.getByRole('heading', { name: 'Guest panel' })).toBeFocused()
    await expect(visitor).toHaveTitle('Guest panel · Interaction Platform')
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
    // Hold a real response until the newer cancellation has arrived over the socket.
    let captured = false, release!: () => void
    const barrier = new Promise<void>(resolve => { release = resolve })
    await visitor.route('**/api/v1/guest/session', async route => {
      const response = await route.fetch()
      captured = true
      await barrier
      await route.fulfill({ response })
    }, { times: 1 })
    try {
      await button(visitor, 'Send request').click()
      await expect.poll(() => captured).toBe(true)
      await expect(visitor.getByText('Awaiting approval')).toBeVisible()
      const cancel = button(visitor, 'Cancel request')
      await expect(cancel).toHaveAccessibleDescription(/Message.*Awaiting approval/)
      await cancel.press('Enter')
      await expect(visitor.getByText('Cancelled', { exact: true })).toBeVisible()
      // Count even a transient reappearance before the next heartbeat could mask it.
      await visitor.evaluate(() => {
        const observer = new MutationObserver(() => {
          if (document.querySelector('.item-list')?.textContent?.includes('Awaiting approval'))
            document.body.dataset.staleRequest = 'true'
        })
        observer.observe(document.body, { childList: true, subtree: true, characterData: true })
        document.addEventListener('done-observing', () => observer.disconnect(), { once: true })
      })
    } finally { release() }
    await expect(button(visitor, 'Send request')).toBeEnabled()
    const stale = await visitor.evaluate(() => {
      document.dispatchEvent(new Event('done-observing'))
      return document.body.dataset.staleRequest === 'true'
    })
    expect(stale).toBe(false)
    await expect(visitor.getByText(/Waiting for the receiver/)).toHaveCount(0)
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
    await button(page, 'All links').click()
    await expect(page.getByText('Revoked', { exact: true })).toBeVisible()

    const linkFor = async (label: string, permissions: string[]) => (await api(page,'/links',{
      label, deviceId:desktop.id, permissions, expiresIn:600, singleUse:false, maxGuests:3,
    })).url as string
    const first = await linkFor('Notes', ['message'])
    const second = await linkFor('Confetti', ['reaction'])
    // Navigations between fragments on /guest use the same mounted document.
    await visitor.evaluate(url => location.assign(url), first)
    await expect(visitor.getByLabel('Your message')).toBeVisible()
    const old = await guestToken(visitor)
    await visitor.evaluate(url => location.assign(url), second)
    await expect(button(visitor,'Reaction')).toBeVisible()
    await expect(visitor.getByLabel('Your message')).toHaveCount(0)
    expect(await visitor.evaluate(() => location.hash.length)).toBe(0)
    const closed = await visitor.request.get(origin + '/api/v1/guest/session', { headers:{ Authorization:'Bearer ' + old } })
    expect(closed.status()).toBe(410)
    const current = await guestToken(visitor)
    const entry = page.locator('.link-card').filter({ hasText:'Confetti' })
    await entry.getByRole('button',{ name:'1/3 guests' }).click()
    await button(page,'End session').click()
    await assertRevoked(visitor,current)
    await expect(page.getByText('Ended',{ exact:true })).toBeVisible()
    await button(page,'Close').click()
    await entry.getByRole('button', { name: 'Disable', exact: true }).click()
    await entry.getByRole('button', { name: 'Enable', exact: true }).click()
    await expect(entry.getByText('Active', { exact: true })).toBeVisible()
    const blocked = await visitor.context().newPage()
    await blocked.addInitScript(() => {
      for (const key of ['localStorage','sessionStorage']) Object.defineProperty(window,key,{
        get: () => { throw new DOMException('Denied','SecurityError') },
      })
    })
    await blocked.goto('/guest')
    await expect(blocked.getByText('Session closed')).toBeVisible()
    await blocked.evaluate(url => location.replace(url), first)
    await expect(blocked.getByLabel('Your message')).toBeVisible()
    await blocked.evaluate(url => location.replace(url), second)
    await expect(button(blocked,'Reaction')).toBeVisible()
    await expect(button(blocked,'Send request')).toBeEnabled()
    const visits = (await api(page,'/links')).links as {label: string, activeGuests: number}[]
    expect(visits.find(link => link.label === 'Notes')?.activeGuests).toBe(0)
    expect(visits.find(link => link.label === 'Confetti')?.activeGuests).toBe(1)
    await button(blocked,'Leave session').click()
    await expect(blocked.getByText('Session closed')).toBeVisible()
    // Keep an older guest-history read pending while stopping a real request.
    await visitor.evaluate(url => location.replace(url), first)
    await expect(button(visitor,'Send request')).toBeEnabled()
    await button(visitor,'Send request').click()
    await expect(visitor.getByText('Awaiting approval')).toBeVisible()
    const pendingToken = await guestToken(visitor)
    let reading = false, unblock!: () => void
    const releaseRead = new Promise<void>(resolve => { unblock = resolve })
    await page.route('**/api/v1/links/*/visits', async route => {
      const response = await route.fetch()
      reading = true
      await releaseRead
      await route.fulfill({ response })
    }, { times:1 })
    const history = page.getByRole('dialog', { name:'Guest history' })
    try {
      await page.locator('.link-card').filter({ hasText:'Notes' }).getByRole('button', { name:'1/3 guests' }).click()
      await expect.poll(() => reading).toBe(true)
      await expect(history.getByText('Loading…')).toBeVisible()
      await history.getByRole('button', { name:'Emergency stop' }).click()
      await expect(history.getByText('Interactions paused. Open Links are off.')).toBeVisible()
      await assertRevoked(visitor, pendingToken)
      // An old response must not even briefly restore an active session control.
      await history.evaluate(dialog => {
        const observer = new MutationObserver(() => {
          if (dialog.querySelector('.record button')) dialog.setAttribute('data-stale-visit', 'true')
        })
        observer.observe(dialog, { childList: true, subtree: true })
        dialog.addEventListener('done-observing', () => observer.disconnect(), { once:true })
      })
    } finally { unblock() }
    await expect(history.getByText('Ended', { exact:true }).first()).toBeVisible()
    await expect(history.getByRole('button', { name:'End session' })).toHaveCount(0)
    await history.evaluate(dialog => dialog.dispatchEvent(new Event('done-observing')))
    expect(await history.getAttribute('data-stale-visit')).toBeNull()
    await button(page,'Close').click()
    await visitor.context().close()
    await page.goto('/settings')
    await button(page,'Edit').click()
    const editor = page.getByRole('dialog')
    await expect(editor.locator('label.scope')).toHaveCount(3)
    await editor.locator('label.scope').filter({ hasText:'Reaction' }).click()
    await button(page,'Save desktop').click()
    await expect(page.getByRole('dialog')).toHaveCount(0)
    await expect.poll(async () => (await api(page,'/links')).links.find((l:{label:string}) => l.label === 'Confetti')?.state).toBe('revoked')
  } finally { socket?.close(); await user.cleanup() }
})
