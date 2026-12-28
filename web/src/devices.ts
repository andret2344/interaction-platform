import { selectable, type Device, type Profile } from './models'

type Safety = Pick<Profile, 'paused' | 'linksSuspended' | 'rewardsEnabled'>

// Presentation only. The server and receiver independently check the live grant.
export function guestReadiness(profile: Safety, device: Device | undefined, now: number) {
  if (!device || device.expiresAt <= now) return 'expired'
  if (profile.paused || device.stopped) return 'stopped'
  if (profile.linksSuspended || device.linksBlocked) return 'suspended'
  if (!device.online || device.availability === 'offline') return 'offline'
  if (device.availability === 'dnd') return 'dnd'
  if (!selectable(device.permissions, profile.rewardsEnabled).length) return 'permissions'
  return 'ready'
}

export function desktopHint(profile: Safety & Pick<Profile, 'devices'>, now: number) {
  if (profile.paused) return 'stopped'
  const states = profile.devices.map(d => guestReadiness(profile, d, now))
  // Prefer an actionable hint for a connected computer over an old or disconnected one.
  return (['ready', 'permissions', 'dnd', 'stopped', 'suspended', 'offline'] as const)
    .find(state => states.includes(state)) ?? 'connect'
}
