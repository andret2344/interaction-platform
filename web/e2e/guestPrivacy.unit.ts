import { expect, it } from 'vitest'
import { privateGuestRequest } from './guestPrivacy'

const origin = 'http://127.0.0.1:5173'
const allowed = (path: string) => privateGuestRequest(origin + path, origin)

it('allows guest resources even if a short asset hash includes the link prefix', () => {
  for (const resource of ['/guest', '/assets/link-horizontal-p16l_Ucs.js', '/api/v1/guest/access',
    '/api/v1/guest/handoff', '/api/v1/guest/session', '/api/v1/socket/ticket', '/api/v1/requests', '/api/v1/requests/' + 'a'.repeat(32) + '/cancel'])
    expect(allowed(resource)).toBe(true)
})

it('rejects external destinations, member endpoints, secrets and guest parameters', () => {
  expect(privateGuestRequest('https://example.invalid/guest', origin)).toBe(false)
  for (const path of ['/api/v1/auth/session', '/api/v1/me', '/api/v1/activity', '/guest?a=1',
    '/api/v1/requests?x=y', '/api/v1/guest/session?l_', '/api/v1/guest/l_', '/assets/%'])
    expect(allowed(path)).toBe(false)
  for (const prefix of ['l_', 'g_', 't_', 'w_', 'd_', 'a_', 'h_', 'v_', 'x_', 'f_', 'j_', '%6c%5f']) {
    const value = prefix + 'A'.repeat(43)
    expect(allowed('/assets/' + value + '.js')).toBe(false)
    expect(allowed('/test?secret=' + value)).toBe(false)
  }
})
