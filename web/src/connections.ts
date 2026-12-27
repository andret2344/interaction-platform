import { computed } from 'vue'
import { useResource } from './resources'
import { useClock } from './api'
import { kinds, selectable, type Kind, type Availability } from './models'

export interface Grant {
  id: string
  direction: 'send' | 'receive'
  deviceId: string
  label: string
  permissions: Kind[]
  allowed: Kind[]
  available: boolean
  availability: Availability
  allowFlows: boolean
  expiresAt: number
}
export interface Contact {
  id: string
  handle: string
  displayName: string
  status: 'friends' | 'sent' | 'received'
  online: boolean
  createdAt: number
  grants: Grant[]
}
export interface Group { id: string, label: string, connectionIds: string[] }
export interface Contacts {
  safetyRevision: number
  blocked: { id: string, handle: string }[]
  connections: Contact[]
  groups: Group[]
}
export interface Target extends Grant { contact: Contact }
export function intersection(targets: Grant[]) {
  if (!targets.length) return []
  return selectable(kinds.filter(kind => targets.every(target => target.allowed.includes(kind))), true)
}
export function useContacts() {
  const resource = useResource<Contacts>('/connections')
  const now = useClock()
  const contacts = computed(() => resource.data.value?.connections ?? [])
  const friends = computed(() => contacts.value.filter(c => c.status === 'friends'))
  const targets = computed<Target[]>(() => friends.value.flatMap(contact =>
    contact.grants.filter(g => g.direction === 'send' && g.expiresAt > now.value)
      .map(grant => ({ ...grant, contact }))))
  return { ...resource, contacts, friends, targets, now }
}
