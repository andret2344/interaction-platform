import { kinds, type Kind } from './models'

export interface Preset {
  id: string
  label: string
  permissions: Kind[]
  revision: number
}

/** Applying a template never adds capabilities outside this device. */
export function presetScope(template: Preset, available: Kind[]): Kind[] {
  return template.permissions.filter(kind => kinds.includes(kind) && available.includes(kind))
}
