import { validScope, type Kind } from './models'

export interface Preset {
  id: string
  label: string
  permissions: Kind[]
  revision: number
}

/** Copy only available capabilities. An unavailable pool member can also invalidate Surprise. */
export function presetScope(template: Preset, available: Kind[]): Kind[] {
  const result = template.permissions.filter(kind => available.includes(kind))
  return validScope(result) ? result : result.filter(kind => kind !== 'random')
}
