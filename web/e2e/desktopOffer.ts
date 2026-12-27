import { expect, type Page } from '@playwright/test'
import { button } from './support'

export async function dismissDesktopOffer(page: Page) {
  const scheme = page.getByRole('link', { name: 'Open Interaction Platform' })
  const before = page.url()
  await expect(scheme).toHaveCount(0)
  await button(page, 'Use desktop app').click()
  await expect(scheme).toBeVisible()
  expect(await scheme.evaluate(anchor => {
    const href = anchor.getAttribute('href') ?? ''
    if (!/^interaction-platform:\/\/invite\/h_[A-Za-z0-9_-]{43}$/.test(href)) return false
    const code = href.slice(-45)
    // Simulate a missing handler without launching a local application from a CI browser.
    anchor.addEventListener('click', event => event.preventDefault(), { once: true })
    return !JSON.stringify([localStorage, sessionStorage]).includes(code) && anchor.getAttribute('referrerpolicy') === 'no-referrer'
  })).toBe(true)
  await scheme.click()
  await expect(page.getByText('Didn’t open? Continue here or try again.')).toBeVisible()
  await expect(scheme).toHaveCount(0)
  await button(page, 'Stay in browser').click()
  await expect(button(page, 'Use desktop app')).toHaveCount(0)
  expect(page.url() === before).toBe(true)
}
