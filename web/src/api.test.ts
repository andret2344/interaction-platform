import { afterEach, expect, it, vi } from 'vitest'
import { api } from './api'

vi.mock('./localization', () => ({ errorText: (key: string) => key }))
afterEach(() => { vi.unstubAllGlobals() })

it.each([
  [429, '1', 1], [429, '3600', 3600], [429, '3601', undefined], [429, '0', undefined],
  [429, '-10', undefined], [429, '1.2', undefined], [429, '3e2', undefined],
  [429, '', undefined], [403, '60', undefined],
] as const)('handles a bounded retry delay for %i and %s without repeating a POST', async (status, header, delay) => {
  const post = vi.fn(async () => Response.json({ error: 'rate_limited' }, {
    status, headers: header ? { 'Retry-After': header } : {},
  }))
  vi.stubGlobal('fetch', post)
  await expect(api('/guest/access', 'POST', {})).rejects.toMatchObject({ status, code: 'rate_limited', retryAfter: delay })
  expect(post).toHaveBeenCalledOnce()
})
