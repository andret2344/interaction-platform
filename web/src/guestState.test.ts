import { describe, expect, it } from 'vitest'
import { validGuestState } from './guestState'
import { kinds, type GuestPanel, type RequestSummary } from './models'

const request: RequestSummary = {
  id: '1'.repeat(32), kind: 'message', randomized: false, status: 'requested',
  reason: null, result: null, createdAt: 10, updatedAt: 10, deadline: 40,
}
const visit: GuestPanel = {
  sessionId: '2'.repeat(32), online: true, expiresAt: 300, singleUse: false, used: false, remainingUses: null,
  permissions: ['message', 'reaction', 'overlay'], maxRequests: 6, maxConcurrent: 2, requests: [request],
}

describe('guest HTTP and WebSocket snapshots', () => {
  it('accepts a reduced grant and retains the history of withdrawn types', () => {
    const past = { ...request, kind: 'reaction', status: 'cancelled', reason: 'link_narrowed', id: '3'.repeat(32) }
    const panel = { ...visit, role: 'guest', permissions: ['message'], requests: [request, past] }
    expect(validGuestState(visit)).toBe(true)
    expect(validGuestState(panel, visit)).toBe(true)
    expect(validGuestState({ ...panel, permissions: ['reaction'] }, visit)).toBe(false)
    expect(validGuestState({ ...panel, requests: [{ ...request, randomized: true }] }, visit)).toBe(false)
  })

  it('rejects identity, policy, lifetime and capability changes that imply more access', () => {
    for (const change of [
      { role: 'device' }, { sessionId: '3'.repeat(32) }, { permissions: kinds }, { expiresAt: visit.expiresAt + 1 },
      { maxRequests: 7 }, { maxConcurrent: 3 }, { permissions: ['wrong'] }, { permissions: ['message', 'random'] },
      { permissions: ['message', 'message'] }, { online: 'false' }, { used: true }, { owner: 'unexpected' },
    ]) expect(validGuestState({ ...visit, ...change }, visit)).toBe(false)
    const single = { ...visit, singleUse: true, maxRequests: 1, maxConcurrent: 1, used: true, remainingUses: 0 }
    expect(validGuestState(single)).toBe(true)
    expect(validGuestState({ ...single, used: false }, single)).toBe(false)
  })

  it('does not refill a limited link on reconnection', () => {
    const limited = { ...visit, remainingUses: 2 }
    expect(validGuestState({ ...limited, remainingUses: 1 }, limited)).toBe(true)
    expect(validGuestState({ ...limited, remainingUses: 0, used: true }, limited)).toBe(true)
    for (const remainingUses of [3, null, 0, 1.2, -1, '1']) {
      expect(validGuestState({ ...limited, remainingUses }, limited)).toBe(false)
    }
  })

  it('checks status, bounds and results before exposing a summary', () => {
    const valid = (...requests: unknown[]) => validGuestState({ ...visit, requests })
    expect(valid(request, request)).toBe(false)
    expect(valid(null)).toBe(false)
    expect(valid({ ...request, config: {} })).toBe(false)
    expect(valid({ ...request, status: 'unknown' })).toBe(false)
    expect(valid({ ...request, result: {} })).toBe(false)
    expect(valid({ ...request, status: 'completed', result: {} })).toBe(true)
    const done = { ...request, status: 'completed' }
    for (const [kind, result, invalid] of [
      ['quiz', { index: 0, correct: true }, { index: 0 }],
      ['choice', { index: 4 }, { index: 5 }],
      ['click', { count: 10 }, { count: 1 }],
      ['typing', {}, { text: '' }],
    ]) {
      expect(valid({ ...done, kind, result })).toBe(true)
      expect(valid({ ...done, kind, result: invalid })).toBe(false)
    }
    expect(valid({ ...done, randomized: true, result: { selected: 'message' } })).toBe(false)
    expect(valid({ ...done, kind: 'points', result: { awarded: 1 } })).toBe(false)
    expect(valid({ ...done, randomized: true, result: { selected: 'sound' } })).toBe(false)
  })
})
