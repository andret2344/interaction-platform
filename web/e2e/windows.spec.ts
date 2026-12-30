import { test, expect } from '@playwright/test'
import { desktopCode } from './desktopOffer'
import { spawn } from 'node:child_process'
import { createInterface } from 'node:readline'
import { resolve } from 'node:path'
import { deviceNetwork } from './receiver'
import { api, assertRevoked, button, createLink, guestToken, id, openGuest, origin, register, revoke } from './support'

// Only a fresh hosted machine may run setup. The helper owns the process and cleans
// it up on EOF. Browser credentials, URLs and interaction text never enter argv.
function installReceiver(relay: string) {
  const script = resolve('../packaging/windows/verify-install.ps1')
  const annotations = test.info().annotations
  // The service launcher runs in PowerShell 7. A Node child otherwise passes its
  // module search path to Windows PowerShell 5.1, including incompatible cmdlets.
  const env = Object.fromEntries(Object.entries(process.env).filter(([key]) => key.toLowerCase() !== 'psmodulepath'))
  const runner = spawn('powershell.exe', ['-NoProfile', '-NonInteractive', '-File', script, '-Live'], {
    env: { ...env, YR_TEST_DESKTOP_ORIGIN: relay }, stdio: ['pipe', 'pipe', 'pipe'], windowsHide: true,
  })
  const steps: string[] = []
  const report = (description: string) => annotations.push({ type: 'receiver', description })
  // PowerShell may reject a script before the script's own error handler is installed.
  // Never forward the source statement, values or exception text from stderr.
  createInterface({ input: runner.stderr }).on('line', line => {
    const source = line.match(/(guest-delivery|verify-install)\.ps1:(\d+)\s+char:/)
    if (source) report('failed ' + source[1] + '.ps1:' + source[2])
    else if (/PSSecurityException|UnauthorizedAccess/.test(line)) report('policy-error')
  })
  const lines = createInterface({ input: runner.stdout })
  lines.on('line', line => {
    if (/^verified [a-z-]+$/.test(line)) steps.push(line.slice('verified '.length))
    if (/^failed (guest-delivery|verify-install)\.ps1:\d+$/.test(line) ||
        /^category-[a-z]+$/.test(line)) report(line)
  })
  let ended = false
  const exit = new Promise<number | null>(resolve => {
    runner.on('error', () => { report('launch-failed'); ended = true; resolve(null) })
    runner.on('close', status => { ended = true; resolve(status) })
  })
  runner.stdin.on('error', () => { ended = true })
  return {
    async step(name: string, ...inputs: string[]) {
      report('waiting-' + name)
      if (inputs.length) runner.stdin.write(inputs.join('\n') + '\n')
      await expect.poll(() => ended || steps.length > 0, {
        timeout: 35_000, message: 'Waiting for installed receiver at ' + name,
      }).toBe(true)
      expect(steps.shift(), 'Installed receiver at ' + name).toBe(name)
    },
    async close() {
      if (!runner.stdin.writableEnded) runner.stdin.end()
      return exit
    },
  }
}

test('installed Windows receiver runs authorized browser interactions automatically in the tray, revokes, reconnects and stops', async ({ page, browser }) => {
  test.setTimeout(240_000)
  if (process.platform !== 'win32' || process.env.YR_WINDOWS_TRAY !== '1' || process.env.GITHUB_ACTIONS !== 'true' ||
      process.env.RUNNER_ENVIRONMENT !== 'github-hosted' || origin !== 'http://127.0.0.1:5173')
    throw new Error('Requires the disposable Windows package workflow')
  const user = await register(page)
  const network = await deviceNetwork()
  const receiver = installReceiver(network.origin)
  try {
    await receiver.step('ready')
    await receiver.step('enrolled', user.handle, user.password)
    await expect(page.getByText('1 / 1 online')).toBeVisible()
    const device = (await api(page, '/me')).devices[0]
    expect(device.permissions).toEqual([])
    await receiver.step('permitted', 'configure')
    await expect.poll(async () => (await api(page,'/me')).devices[0].permissions).toEqual(['message','reaction'])
    const first = await createLink(page)
    await receiver.step('hidden', 'hide')
    await receiver.step('links-off', 'disable')
    await expect.poll(async () => (await api(page, '/me')).linksSuspended).toBe(true)
    await receiver.step('links-on', 'enable')
    await expect.poll(async () => (await api(page, '/me')).linksSuspended).toBe(false)
    const visit = async (url: string, withReaction = false) => {
      const guest = await openGuest(browser, url)
      await expect(button(guest, 'Send request')).toBeEnabled()
      await expect(button(guest, 'Reaction')).toHaveCount(withReaction ? 1 : 0)
      const token = await guestToken(guest)
      return {
        guest,
        token,
        async deliver(step: string) {
          const message = id()
          await guest.getByLabel('Your message').fill(message)
          await guest.getByLabel('Duration in seconds').fill('90')
          await button(guest, 'Send request').click()
          await receiver.step(step, message)
          await expect(guest.getByText('In progress', { exact: true })).toBeVisible()
        },
        async checkClosed() {
          await assertRevoked(guest, token)
          await guest.context().close()
        },
      }
    }
    const original = await visit(first)
    await receiver.step('guest-opened', await desktopCode(original.guest))
    const visitStatus = () => api(original.guest, '/guest/session', undefined, 'GET', original.token)
    expect((await visitStatus()).requests).toHaveLength(0)
    await receiver.step('guest-sent', 'send')
    await expect(original.guest.getByText('In progress', { exact: true })).toBeVisible()
    const shared = (await visitStatus()).requests[0]
    await api(original.guest, '/requests/' + shared.id + '/cancel', {}, 'POST', original.token)
    await receiver.step('guest-cancelled', 'cancelled')
    await expect(original.guest.getByText('Cancelled', { exact: true })).toBeVisible()
    await original.deliver('displayed')
    await revoke(page)
    await receiver.step('revoked')
    await original.checkClosed()

    // Narrow an executing request without evicting the visitor or granting any new kind.
    const limited = await visit(await createLink(page, '', false, ['Message', 'Reaction']), true)
    await limited.deliver('before-cut')
    await button(page, 'Limit access').click()
    const dialog = page.getByRole('dialog')
    await dialog.locator('label.scope').filter({ hasText: 'Message' }).click()
    await button(page, 'Remove permissions').click()
    await expect(dialog).toHaveCount(0)
    await receiver.step('narrowed')
    await expect(limited.guest.getByText('Cancelled', { exact: true })).toBeVisible()
    await expect(button(limited.guest, 'Message')).toHaveCount(0)
    expect(await guestToken(limited.guest) === limited.token).toBe(true)
    const denied = await limited.guest.request.post(origin + '/api/v1/requests', {
      headers: { Authorization: 'Bearer ' + limited.token, 'X-Yours-Remotely-Client': '1' },
      data: { requestId: id(), kind: 'message', duration: 30, config: { text: id() } },
    })
    expect(denied.status()).toBe(403)
    expect((await denied.json()).error).toBe('permission_denied')
    await button(limited.guest, 'Reaction').click()
    await limited.guest.getByLabel('Duration in seconds').fill('15')
    await button(limited.guest, 'Send request').click()
    await expect(limited.guest.getByText('In progress', { exact: true })).toBeVisible()
    await receiver.step('dismissed', 'dismiss')
    await expect(limited.guest.getByText('Cancelled', { exact: true })).toHaveCount(2)
    await revoke(page)
    await limited.checkClosed()

    const resumed = await visit(await createLink(page))
    await resumed.deliver('before-loss')
    network.cut()
    await receiver.step('offline')
    await expect(resumed.guest.getByText('Desktop offline', { exact: true })).toBeVisible()
    await expect(button(resumed.guest, 'Send request')).toBeDisabled()
    network.restore()
    await expect(button(resumed.guest, 'Send request')).toBeEnabled({ timeout: 20_000 })
    await expect(resumed.guest.getByText('Cancelled', { exact: true })).toBeVisible()
    await receiver.step('no-replay', 'reconnected')
    await resumed.deliver('after-recovery')
    await receiver.step('stopped', 'stop')
    await resumed.checkClosed()
    await expect.poll(async () => (await api(page, '/me')).paused).toBe(true)
    expect((await api(page, '/me')).linksSuspended).toBe(true)
    const history = (await api(page, '/activity')).interactions
    expect(history.map((entry: { kind: string, status: string }) => entry.kind + '/' + entry.status).sort())
      .toEqual([...Array(5).fill('message/cancelled'), 'reaction/cancelled'])
    await receiver.step('restored', 'restore')
    await receiver.step('remembered', 'remember')
    await receiver.step('exited')
    await expect.poll(async () => (await api(page, '/me')).devices[0].online).toBe(false)

    // Account consent on the web cannot lift the personal veto saved with the Windows profile.
    const stopped = await api(page, '/me')
    const enabled = await api(page, '/safety', { action: 'resume', safetyRevision: stopped.safetyRevision })
    await api(page, '/safety', { action: 'enable_links', safetyRevision: enabled.safetyRevision })
    await receiver.step('remembered-restart', 'restart')
    const restored = await api(page, '/me')
    expect(restored).toMatchObject({ paused: false, linksSuspended: false })
    expect(restored.devices).toHaveLength(1)
    expect(restored.devices[0]).toMatchObject({ id: device.id, online: true })
    const fresh = await api(page, '/links', {
      delivery: 'automatic', safetyRevision: (await api(page,'/me')).safetyRevision,
      label: 'After restart', deviceId: device.id, permissions: ['message'], singleUse: false, expiresIn: 600,
    })
    const blocked = await openGuest(browser, fresh.url)
    await expect(button(blocked, 'Send request')).toBeDisabled()
    await expect(blocked.getByText('Desktop offline', { exact: true })).toBeVisible()
    const attempt = await blocked.request.post(origin + '/api/v1/requests', {
      headers: { Authorization: 'Bearer ' + await guestToken(blocked), 'X-Yours-Remotely-Client': '1' },
      data: { requestId: id(), kind: 'message', duration: 30, config: { text: id() } },
    })
    expect(attempt.status()).toBe(409)
    expect((await attempt.json()).error).toBe('device_unavailable')
    expect(restored.devices[0]).toMatchObject({ stopped: true, linksBlocked: true })
    await receiver.step('vetoed', 'blocked')
    await button(blocked, 'Leave session').click()
    await expect(blocked.getByText('You left the session.')).toBeVisible()
    await blocked.context().close()
    await api(page, '/devices/' + device.id, {}, 'DELETE')
    await receiver.step('forgotten', 'removed')
    const recipient = await browser.newPage({ baseURL: origin })
    const credentials = { handle: 'desktop_' + id().slice(0, 10), password: id() }
    let registered = false
    try {
      const friend = await api(page, '/invitations', { kind: 'friend', label: 'Meet', maxUses: 1 })
      await recipient.goto(friend.url)
      await receiver.step('friend-preview', await desktopCode(recipient), user.handle, credentials.handle, credentials.password)
      await api(recipient, '/auth/login', credentials)
      registered = true
      expect((await api(recipient, '/me')).devices[0].permissions).toEqual([])
      expect((await api(recipient, '/connections')).connections).toHaveLength(0)
      await receiver.step('friends', 'accept')
      expect((await api(recipient, '/connections')).connections[0].grants).toEqual([])
      const group = await api(page, '/shared-groups', { label: 'Study' })
      const invite = await api(page, '/invitations', { kind: 'group', groupId: group.id, label: 'Join' })
      await recipient.goto(invite.url)
      await receiver.step('group-preview', await desktopCode(recipient))
      expect((await api(recipient, '/shared-groups')).groups).toHaveLength(0)
      await receiver.step('group-joined', 'join')
      const joined = (await api(recipient, '/shared-groups')).groups[0]
      expect(joined.id).toBe(group.id)
      expect(joined.grants).toEqual([])
      expect((await api(recipient, '/me')).devices[0].permissions).toEqual([])
    } finally {
      if (registered) await api(recipient, '/me', { password: credentials.password }, 'DELETE')
      await recipient.context().close()
    }
    expect(await receiver.close()).toBe(0)
    expect((await api(page, '/me')).devices).toHaveLength(0)
  } finally {
    network.close()
    await receiver.close()
    await user.cleanup()
  }
})
