import { expect, type Browser, type Page } from '@playwright/test'
import { accessible, button, liveDevice, openGuest } from './support'

export async function checkEffects(page: Page, browser: Browser, owner: { handle: string, password: string }) {
  const effects = ['overlay', 'reaction', 'typing', 'sound', 'open_tab', 'image_overlay', 'keyboard_mess']
  const device = await liveDevice(page, owner, effects)
  let guest: Page | undefined
  try {
    await page.goto('/')
    await expect(page.getByText('Workstation')).toBeVisible()
    await page.getByRole('link', { name: 'New Open Link' }).click()
    const dialog = page.getByRole('dialog')
    await dialog.getByLabel('Link label').fill('Effects')
    await expect(dialog.getByRole('checkbox', { checked: true })).toHaveCount(0)
    await expect(dialog.locator('label.scope')).toHaveCount(effects.length)
    for (const choice of await dialog.locator('label.scope').all()) await choice.click()
    await expect(dialog.getByText(/may see your IP address/)).toBeVisible()
    await dialog.getByLabel('Total uses').fill('')
    await dialog.getByRole('button', { name: 'Create link' }).click()
    guest = await openGuest(browser, await dialog.getByLabel('Guest URL').inputValue())
    await button(page, 'Done').click()
    const form = guest.locator('.composer-fields')
    const duration = form.getByLabel('Duration in seconds')
    const send = button(guest, 'Send request')
    await expect(send).toBeEnabled()
    await expect(button(guest, 'Surprise')).toHaveCount(0)
    await expect(button(guest, 'Points')).toHaveCount(0)
    await button(guest, 'Sound').click()
    await expect(duration).toHaveCount(0)
    await button(guest, 'Typing challenge').click()
    await expect(duration).toHaveCount(0)
    const deadline = guest.getByLabel('Set a deadline')
    await deadline.check()
    await duration.fill('600')
    await expect(deadline).toBeChecked()
    await expect(duration).toHaveValue('599')
    await duration.fill('45')
    await deadline.uncheck()
    await expect(duration).toHaveCount(0)
    await button(guest, 'Overlay').click()
    const colors = await form.locator('.swatches.tone button').evaluateAll(nodes =>
      nodes.map(node => getComputedStyle(node).backgroundImage))
    expect(new Set(colors).size).toBe(4)
    await button(guest, 'Sunset').click()
    await button(guest, 'Bottom right').click()
    await expect(button(guest, 'Bottom right')).toHaveAttribute('aria-pressed', 'true')
    await accessible(guest)

    // The test receiver checks the actual wire config without launching a website or showing a remote file.
    async function deliver(kind: string) {
      await send.click()
      await expect.poll(() => device.requests().map(r => r.kind)).toEqual([kind])
      const request = device.requests()[0]!
      for (const action of ['claim', 'start', 'complete']) await device.decide(request.id, action)
      await expect.poll(() => device.requests().length).toBe(0)
      return request.config
    }
    expect(await deliver('overlay')).toMatchObject({ tone: 'sunset', position: 'bottom-right' })
    await button(guest, 'Reaction').click()
    await button(guest, 'Star').click()
    await button(guest, 'Top right').click()
    await button(guest, 'Avalanche').click()
    await expect(button(guest, 'Top right')).toHaveCount(0)
    expect(await deliver('reaction')).toEqual({ symbol: 'star', motion: 'avalanche' })

    await button(guest, 'Open tab').click()
    await expect(duration).toHaveCount(0)
    await expect(send).toBeDisabled()
    const url = form.locator('input[type=url]')
    await url.fill('http://127.0.0.1/')
    await expect(send).toBeDisabled()
    await url.fill('https://example.org/')
    expect(await deliver('open_tab')).toEqual({ url: 'https://example.org/' })

    await button(guest, 'Send overlay').click()
    await expect(send).toBeDisabled()
    const picker = form.locator('input[type=file]')
    await picker.setInputFiles({ name: 'not-an-image.png', mimeType: 'image/png', buffer: Buffer.from('invalid') })
    await expect(form.getByRole('alert')).toBeVisible()
    await expect(send).toBeDisabled()
    await picker.setInputFiles('public/icon-192.png')
    await expect(form.getByRole('img', { name: 'Watermark preview' })).toBeVisible()
    await form.getByLabel('Opacity').fill('42')
    await duration.fill('17')
    await expect(form.locator('canvas')).toHaveCSS('opacity', '0.42')
    const picture = await deliver('image_overlay')
    expect(picture.opacity).toBe(42)
    expect(typeof picture.image === 'string' && /^\d+x\d+:[A-Za-z0-9+/]+=*$/.test(picture.image)).toBe(true)
    expect(Object.keys(picture).sort()).toEqual(['image', 'opacity'])

    await button(guest, 'Keyboard mess').click()
    await expect(form.locator('input')).toHaveCount(1)
    await duration.fill('20')
    expect(await deliver('keyboard_mess')).toEqual({ scope: 'practice' })
    await expect(guest.getByText('Completed', { exact: true })).toHaveCount(5)
  } finally {
    device.close()
    await guest?.context().close()
  }
}
