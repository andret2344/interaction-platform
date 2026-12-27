import { ref } from 'vue'
import type { Grant } from './connections'

export interface Preview {
  kind: 'friend' | 'group'
  label: string
  group: string | null
  handle: string
  displayName: string
  expiresAt: number | null
}
export interface Invitation extends Preview {
  id: string
  groupId: string | null
  state: 'active' | 'used' | 'expired' | 'revoked'
  uses: number
  maxUses: number | null
  createdAt: number
}
export type GroupRole = 'owner' | 'admin' | 'member'
export interface Participant {
  id: string
  handle: string
  displayName: string
  role: GroupRole
  self: boolean
  eligible: boolean
}
export interface SharedGroup {
  id: string
  label: string
  role: GroupRole
  members: Participant[]
  grants: (Grant & { memberId: string })[]
}
export interface SharedGroups { groups: SharedGroup[], safetyRevision: number }

// Only a counter is reactive. A secret may cross in-app sign-in in this document,
// never a router parameter, persisted store, link to another site or server log.
let secret = ''
export const invitationRevision = ref(0)
export function invitationToken() { return secret }
export function forgetInvitation() { secret = '' }
export function validInvitation(value: string) {
  return value.length === 45 && /^[fj]_[a-zA-Z0-9_-]{43}$/.test(value)
}
function capture() {
  if (location.pathname !== '/invite' || !location.hash) return
  const value = location.hash.slice(1)
  secret = validInvitation(value) ? value : ''
  history.replaceState(history.state, '', '/invite')
  invitationRevision.value++
}
export function captureInvitations() {
  capture()
  window.addEventListener('popstate', capture, { capture: true })
  window.addEventListener('hashchange', capture, { capture: true })
}
