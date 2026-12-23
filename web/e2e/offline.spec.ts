import { test, expect } from '@playwright/test'
import { origin, button } from './support'

test('production PWA caches a public shell only and never queues private work', async ({ context, page }) => {
  await page.goto('/login')
  await expect(page.getByText('Welcome back')).toBeVisible()
  await page.evaluate(async () => { await navigator.serviceWorker.ready })
  await page.reload()
  const paths = await page.evaluate(async () => {
    const keys = await caches.keys()
    return (await Promise.all(keys.map(async k => (await (await caches.open(k)).keys())
      .map(req => new URL(req.url).pathname)))).flat()
  })
  expect(paths).toContain('/index.html')
  expect(paths.every(p => p.startsWith('/assets/') || /^\/(?:index.html|icon-\d+.png|manifest.webmanifest|moments.svg|mark.svg)$/.test(p))).toBe(true)
  await context.setOffline(true)
  await page.goto(origin + '/settings')
  await expect(page.getByText('Can’t reach the service')).toBeVisible()
  await expect(button(page, 'Save profile')).toHaveCount(0)
  await context.setOffline(false)
  await button(page, 'Retry').click()
  await expect(page.getByText('Welcome back')).toBeVisible()
})
