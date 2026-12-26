import { expect, test } from '@playwright/test'
import { accessible, api, assertRevoked, button, guestToken, liveDevice, openGuest, register } from './support'

// Keep this opt-in so the 27 exchanges fit in a normal fresh, isolated rate window.
test('a visit remains manageable from an older page of a reusable link', async ({ page, browser }) => {
  test.setTimeout(90_000)
  const user = await register(page)
  let receiver: Awaited<ReturnType<typeof liveDevice>> | undefined
  try {
    receiver = await liveDevice(page, user)
    const shared = await api(page, '/links', {
      label: 'Game night', deviceId: receiver.id, permissions: ['message'], singleUse: false,
      expiresIn: 600, maxGuests: 3,
    })
    const guest = await openGuest(browser, shared.url)
    await expect(button(guest, 'Send request')).toBeEnabled()
    const token = await guestToken(guest)
    const link = new URL(shared.url).hash.slice(1)
    for (let i = 0; i < 26; i++) {
      const other = await api(guest, '/guest/access', { token: link })
      await api(guest, '/guest/session', {}, 'DELETE', other.token)
    }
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
    await expect(ended).toHaveCount(1)
    await expect(button(page, 'End session')).toHaveCount(1)
    await accessible(page)
    await button(guest, 'Send request').click()
    await expect(guest.getByText('Awaiting approval')).toBeVisible()
    await button(page, '1 request').press('Enter')
    await expect(button(page, 'All visits')).toBeFocused()
    await expect(modal.getByText('Awaiting approval', { exact: true })).toBeVisible()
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
  } finally {
    receiver?.close()
    await user.cleanup()
  }
})
