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
  expect(paths.every(p => p.startsWith('/assets/') || /^\/(?:index\.html|third-party-notices\.txt|icon-\d+\.png|manifest\.webmanifest|moments\.svg|mark\.svg)$/.test(p))).toBe(true)
  expect(paths).toContain('/third-party-notices.txt')
  await context.setOffline(true)
  const manifest = await page.evaluate(async () => {
    const url = document.querySelector<HTMLLinkElement>('link[rel="manifest"]')?.href
    return url ? (await fetch(url)).json() : null
  })
  expect(manifest).toMatchObject({ name: 'Yours Remotely', short_name: 'Yours Remotely', start_url: '/' })
  // Exercise all bundled writing systems, including the smallest font subset.
  const subsets = await page.evaluate(async () => {
    const faces = Array.from(document.fonts).filter(face => face.family.includes('Manrope'))
    await Promise.all(faces.map(face => face.load()))
    return faces.length
  })
  expect(subsets).toBeGreaterThan(0)
  expect(paths.filter(path => path.endsWith('.woff2')).length).toBeGreaterThanOrEqual(subsets)
  const notices = await page.evaluate(async () => {
    const response = await fetch('/third-party-notices.txt')
    return response.ok && (await response.text())
  })
  for (const component of ['@fontsource-variable/manrope', 'SIL Open Font License', '@lucide/vue',
    '@vue/runtime-core', '@xyflow/vue', 'vue-router']) expect(notices).toContain(component)
  await page.goto(origin + '/settings')
  await expect(page.getByText('Can’t reach the service')).toBeVisible()
  await expect(button(page, 'Save profile')).toHaveCount(0)
  await context.setOffline(false)
  await button(page, 'Retry').click()
  await expect(page.getByText('Welcome back')).toBeVisible()
})
