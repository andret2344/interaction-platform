import { describe, expect, it } from 'vitest'
import events from '../../contracts/activity-events.v1.json'
import { eventLabel } from './activity'

describe('account activity', () => {
  it('covers both languages including invitation, group and security events', () => {
    for (const key of Object.keys(events)) {
      for (const locale of ['en', 'pl'] as const) {
        expect(eventLabel(key, locale).trim()).toBeTruthy()
        expect(eventLabel(key, locale)).not.toContain('_')
      }
    }
    expect(eventLabel('group_permission_received', 'en')).toBe('Group permission received')
    expect(eventLabel('invitation_link_used', 'pl')).toBe('Użyto linku z zaproszeniem')
    expect(eventLabel('signed_out_all', 'pl')).toContain('Wylogowano')
  })

  it('does not present internal or unknown event names to users', () => {
    for (const key of ['new_event', '__proto__', 'constructor', '']) {
      expect(eventLabel(key, 'en')).toBe('Account activity')
      expect(eventLabel(key, 'pl')).toBe('Aktywność na koncie')
    }
  })
})
