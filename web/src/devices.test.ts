import { describe, expect, it } from 'vitest'
import type { Device } from './models'
import { desktopHint, guestReadiness } from './devices'

const profile = { paused: false, linksSuspended: false }
const desktop: Device = {
  id: 'one', label: 'Studio', online: true, stopped: false, linksBlocked: false, availability: 'online',
  permissions: ['message'], lastSeen: 95, createdAt: 50, expiresAt: 120,
}

describe('desktop guidance', () => {
  it('distinguishes signing in from allowing interactions', () => {
    expect(desktopHint({ ...profile, devices: [] }, 100)).toBe('connect')
    expect(desktopHint({ ...profile, devices: [{ ...desktop, permissions: [] }] }, 100)).toBe('permissions')
    expect(guestReadiness(profile, { ...desktop, permissions: ['unknown'] as unknown as Device['permissions'] }, 100)).toBe('permissions')
    expect(guestReadiness(profile, desktop, 100)).toBe('ready')
    expect(guestReadiness(profile, { ...desktop, availability: 'away' }, 100)).toBe('ready')
    expect(guestReadiness(profile, desktop, 120)).toBe('expired')
    expect(guestReadiness(profile, undefined, 120)).toBe('expired')
  })

  it('does not present a stopped, suspended, offline or quiet computer as ready', () => {
    expect(guestReadiness(profile, { ...desktop, stopped: true }, 100)).toBe('stopped')
    expect(guestReadiness(profile, { ...desktop, online: false }, 100)).toBe('offline')
    expect(guestReadiness(profile, { ...desktop, linksBlocked: true }, 100)).toBe('suspended')
    expect(guestReadiness(profile, { ...desktop, availability: 'dnd' }, 100)).toBe('dnd')
    expect(guestReadiness(profile, { ...desktop, availability: 'offline' }, 100)).toBe('offline')
    expect(guestReadiness({ ...profile, linksSuspended: true }, desktop, 100)).toBe('suspended')
  })

  it('chooses a usable computer and respects account Stop across devices', () => {
    const devices = [{ ...desktop, permissions: [] }, { ...desktop, online: false }, desktop]
    expect(desktopHint({ ...profile, devices }, 100)).toBe('ready')
    expect(desktopHint({ ...profile, devices, paused: true }, 100)).toBe('stopped')
    expect(desktopHint({ ...profile, devices }, 120)).toBe('connect')
  })
})
