import { expect, test } from 'vitest'
import { desktopOffer } from './desktopLink'

test('only a short-lived launch code can enter the desktop scheme', () => {
  const code = 'h_' + 'Ab-_'.repeat(10) + '01a'
  const response = { code, expiresAt: 190, url: 'https://example.invalid/', command: '--startup' }
  expect(desktopOffer(response, 100)?.href === 'interaction-platform://invite/' + code).toBe(true)
  for (const prefix of ['l_', 'f_', 'j_', 'a_', 'd_', 'w_', 'x_', 'g_', 'v_', 't_'])
    expect(!!desktopOffer({ ...response, code: prefix + code.slice(2) }, 100)).toBe(false)
  for (const invalid of ['', code + '\n', code + '?', code + '#', code + '/', code.slice(0, -1), 'https://' + code])
    expect(!!desktopOffer({ ...response, code: invalid }, 100)).toBe(false)
  for (const expiresAt of [100, 40, 196, '140', null, NaN, 110.2])
    expect(!!desktopOffer({ ...response, expiresAt }, 100)).toBe(false)
})
