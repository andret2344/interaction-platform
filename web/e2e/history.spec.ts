import { expect, test } from '@playwright/test'
import { accessible, api, assertRevoked, button, guestToken, liveDevice, openGuest, register } from './support'

// Run in a fresh exchange window. Let the real admission limit expire without replaying the POST.
test('a visit remains manageable from an older page of a reusable link', async ({ page, browser }) => {
  test.setTimeout(130_000)
  const user = await register(page)
  let receiver: Awaited<ReturnType<typeof liveDevice>> | undefined
  try {
    receiver = await liveDevice(page, user)
    const shared = await api(page, '/links', {
      delivery: 'automatic', safetyRevision: (await api(page,'/me')).safetyRevision,
      label: 'Game night', deviceId: receiver.id, permissions: ['message'], singleUse: false,
      expiresIn: 600, maxGuests: 3,
    })
    const guest = await openGuest(browser, shared.url)
    await expect(button(guest, 'Send request')).toBeEnabled()
    const token = await guestToken(guest)
    const link = new URL(shared.url).hash.slice(1)
    for (let i = 0; i < 29; i++) {
      const other = await api(guest, '/guest/access', { token: link })
      await api(guest, '/guest/session', {}, 'DELETE', other.token)
    }
    const waiting = await openGuest(browser, shared.url)
    const retry = button(waiting, 'Try again')
    await expect(retry).toBeDisabled()
    await expect(waiting.getByText(/^Too many attempts\. Try again at /)).toBeVisible()
    await button(waiting, 'EN · Switch to Polish').click()
    await expect(waiting.getByText(/^Zbyt wiele prób\. Spróbuj ponownie o /)).toBeVisible()
    await accessible(waiting)
    await button(waiting, 'PL · Zmień na angielski').click()
    let attempts = 0
    waiting.on('request', request => {
      if (new URL(request.url()).pathname === '/api/v1/guest/access') attempts++
    })
    await page.setViewportSize({ width: 360, height: 760 })
    await page.goto('/links')
    await button(page, 'All links').press('Enter')
    await expect(page.getByRole('heading', { name: 'Link history' })).toBeVisible()
    await button(page, '1/3 guests').press('Enter')
    const modal = page.getByRole('dialog', { name: 'Guest history' })
    const ended = modal.getByText('Ended', { exact: true })
    await expect(ended).toHaveCount(25)
    await expect(button(page, 'End session')).toHaveCount(1)
    await button(page, 'Older').press('Enter')
    const heading = modal.locator('.visit-heading')
    await expect(heading).toHaveText('Game night · Page 2')
    await expect(heading).toBeFocused()
    await expect(ended).toHaveCount(4)
    await expect(button(page, 'End session')).toHaveCount(1)
    await accessible(page)
    await button(guest, 'Send request').click()
    await expect(guest.getByText('Delivering')).toBeVisible()
    await button(page, '1 request').press('Enter')
    await expect(button(page, 'All visits')).toBeFocused()
    await expect(modal.getByText('Delivering', { exact: true })).toBeVisible()
    await button(page, 'All visits').press('Enter')
    await expect(button(page, '1 request')).toBeFocused()
    await expect(heading).toHaveText('Game night · Page 2')
    await button(page, 'End session').press('Enter')
    await assertRevoked(guest, token)
    await expect(button(page, 'End session')).toHaveCount(0)
    await expect.poll(() => receiver?.requests().length).toBe(0)
    await button(page, 'Newer').press('Enter')
    await expect(heading).toHaveText('Game night')
    await expect(heading).toBeFocused()
    await expect(ended).toHaveCount(25)
    await expect(button(page, 'End session')).toHaveCount(0)
    await guest.context().close()
    await expect(retry).toBeEnabled({ timeout: 67_000 })
    await expect(waiting.getByText('You can try again now.')).toBeVisible()
    expect(attempts).toBe(0)
    await retry.press('Enter')
    await expect(button(waiting, 'Send request')).toBeEnabled()
    expect(attempts).toBe(1)
    await button(waiting, 'Leave session').click()
    await expect(waiting.getByText('You left the session.')).toBeVisible()
    await waiting.context().close()
  } finally {
    receiver?.close()
    await user.cleanup()
  }
})
