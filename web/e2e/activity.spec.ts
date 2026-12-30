import { test, expect } from '@playwright/test'
import { accessible, api, button, register } from './support'
import { checkEffects } from './effects'

test('profile, paged security events and guest effects on a phone', async ({ page, browser }) => {
  test.setTimeout(120_000)
  const account = await register(page)
  try {
    await page.setViewportSize({ width: 360, height: 800 })
    await page.goto('/settings')
    await expect(page.getByRole('link',{ name: 'Rewards' })).toHaveCount(0)
    await expect(page.getByText('Participate in points and rewards')).toHaveCount(0)
    await page.getByLabel('Display name').fill('Alexandra')
    await button(page, 'Save profile').click()
    await expect(page.getByText('Profile saved.')).toBeVisible()
    const profile = await api(page, '/me')
    expect(profile.displayName).toBe('Alexandra')
    expect(profile).not.toHaveProperty('rewardsEnabled')
    // Cross a page boundary with pairs of events created within the same second.
    const invitations: string[] = []
    for (let i = 0; i < 13; i++) {
      const { invitation } = await api(page, '/invitations', { kind:'friend', label:'Example ' + i })
      invitations.push('#' + invitation.id.slice(-6))
      await api(page, '/invitations/' + invitation.id, {}, 'DELETE')
    }
    const { audit } = await api(page, '/activity')
    expect(audit.length).toBeGreaterThan(25)
    await page.goto('/activity')
    await button(page, 'Security log').click()
    const records = page.locator('.panel .record')
    const registrations = page.getByText('Account created', { exact: true })
    await expect(records).toHaveCount(25)
    // The registration can share its second with the next few events on fast workers.
    const created = await registrations.count()
    const refs = await records.locator('.record-title small').allTextContents()
    await button(page, 'Older').press('Enter')
    await expect(page.getByRole('heading', { name: 'Security log · Page 2' })).toBeFocused()
    await expect(records).toHaveCount(audit.length - 25)
    expect(created + await registrations.count()).toBe(1)
    refs.push(...await records.locator('.record-title small').allTextContents())
    const expected = audit.filter((event: { subjectId: string | null }) => event.subjectId)
      .map((event: { subjectId: string }) => '#' + event.subjectId.slice(-6))
    expect(refs.map(value => value.trim()).sort()).toEqual(expected.sort())
    expect(expected).toEqual(expect.arrayContaining(invitations))
    await expect(button(page, 'Older')).toHaveCount(0)
    await accessible(page)
    await button(page, 'Newer').press('Enter')
    await expect(page.getByRole('heading', { name: 'Security log', exact: true })).toBeFocused()
    await expect(records).toHaveCount(25)
    await button(page, 'Older').click()
    await expect(button(page, 'Newer')).toBeVisible()
    await button(page, 'All requests').click()
    await expect(page.locator('.panel .empty')).toContainText('No requests yet.')
    await button(page, 'Security log').click()
    await expect(button(page, 'Older')).toBeVisible()
    await expect(button(page, 'Newer')).toHaveCount(0)
    await checkEffects(page, browser, account)
  } finally { await account.cleanup() }
})
