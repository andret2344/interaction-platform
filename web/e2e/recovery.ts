import { expect, type Page } from '@playwright/test'
import { readdir, readFile } from 'node:fs/promises'
import { join } from 'node:path'
import { accessible, button, id } from './support'

// Activated only with the private test sink. Read the one synthetic recipient in memory.
export async function recoverAccount(page: Page, handle: string, password: string) {
  const box = process.env.YR_MAILBOX
  if (!box || process.env.APP_ENV !== 'test') throw new Error('Requires isolated mail delivery')
  const address = id() + '@example.invalid'
  const readCode = async (purpose: string) => {
    let code = ''
    await expect.poll(async () => {
      for (const file of await readdir(box)) {
        if (!/^[0-9a-f]{32}\.eml$/.test(file)) continue
        const mail = await readFile(join(box, file), 'utf8')
        if (mail.startsWith('To: ' + address + '\nSubject: Yours Remotely - ' + purpose)) {
          code = mail.match(/\n([0-9A-F]+)\n/)?.[1] ?? ''
          return code.length === (purpose === 'Password reset' ? 20 : 16)
        }
      }
      return false
    }, { message: 'Private mail delivery' }).toBe(true)
    return code
  }
  await button(page, 'Add email').click()
  await page.getByLabel('Email address').fill(address)
  await page.getByLabel('Current password').fill(password)
  await button(page, 'Send code').click()
  await page.getByLabel('Verification code').fill(await readCode('Email verification'))
  await button(page, 'Verify email').click()
  await expect(page.getByText('Email verified', { exact: true })).toBeVisible()
  await button(page, 'Sign out everywhere').click()
  await page.getByRole('dialog').getByLabel('Password').fill(password)
  await button(page, 'Confirm').click()
  await button(page, 'Forgot password?').click()
  await page.getByLabel('Email address').fill(address)
  await button(page, 'Send recovery code').click()
  await expect(page.getByText(/keeps the same code and expiry/)).toBeVisible()
  const first = await readCode('Password reset')
  await button(page, 'Start again').click()
  await button(page, 'Send recovery code').click()
  const next = id()
  await page.getByLabel('Recovery code').fill(first)
  await page.getByLabel('New password').fill(next)
  await accessible(page)
  await button(page, 'Reset password').click()
  await page.getByLabel('Handle').fill(handle)
  await page.locator('#password').fill(next)
  await button(page, 'Sign in').click()
  await expect(page.getByText('Hello, Alex R.!')).toBeVisible()
  await page.goto('/settings')
  return next
}
