import { computed, ref, shallowRef } from 'vue'
import { api, ApiError, bindSession, live, message } from './api'
import { language, t } from './localization'
import { latestRead } from './reads'
import type { Profile } from './models'

export const member = shallowRef<Profile | null>(null)
export const onlineDevices = computed(() => member.value?.devices.filter(device => device.online) ?? [])
export const revision = ref(0)
export const toast = ref('')
export const toastError = ref(false)
export const safetyBusy = ref(false)
// An unconfirmed Stop must outlive a toast and stay visible inside the active dialog.
export const stopFeedback = ref<'pending' | 'unconfirmed' | ''>('')
let toastTimer: number | undefined
let counter = 0
let initialRevision = ''
let readProfile: (() => Promise<void>) | undefined
let stream: ReturnType<typeof live> | undefined

export function notify(text: string, error = false) {
  toast.value = text
  toastError.value = error
  window.clearTimeout(toastTimer)
  toastTimer = window.setTimeout(() => { toast.value = '' }, error ? 8500 : 4000)
}

export function reset() {
  counter++
  operation++
  initialRevision = ''
  readProfile = undefined
  safetyBusy.value = false
  stopFeedback.value = ''
  stopLive()
  bindSession()
  member.value = null
  toast.value = ''
}

export async function session() {
  const current = ++counter
  const { member: profile, revision: first } = await api<{ member: Profile | null, revision?: string }>('/auth/session')
  if (current !== counter) return
  bindSession(profile?.sessionId)
  initialRevision = first ?? ''
  const id = profile?.sessionId
  readProfile = profile ? latestRead(() => api<Profile>('/me'), data => {
    if (data.sessionId !== id || !member.value || data.safetyRevision < member.value.safetyRevision) return
    member.value = data
    revision.value++
  }, () => current === counter && member.value?.sessionId === id) : undefined
  member.value = profile
  if (profile) language.value = profile.locale
}

export async function refresh() {
  await readProfile?.()
}

export function startLive() {
  stopLive()
  let previous = initialRevision
  initialRevision = ''
  const current = counter
  type Snapshot = Pick<Profile, 'paused' | 'linksSuspended' | 'safetyRevision'> & { role: 'member', revision: string }
  stream = live<Snapshot>('member', data => {
    if (current !== counter || !member.value) return
    const { revision: next, paused, linksSuspended, safetyRevision } = data
    if (!/^[0-9a-f]{64}$/.test(next) || !Number.isSafeInteger(safetyRevision) || safetyRevision < 0 ||
        typeof paused !== 'boolean' || typeof linksSuspended !== 'boolean') throw new ApiError('invalid_snapshot')
    if (safetyRevision > member.value.safetyRevision) {
      member.value = { ...member.value, paused, linksSuspended, safetyRevision }
    }
    if (next !== previous) {
      previous = next
      void refresh().catch(e => {
        if (current !== counter || next !== previous) return
        previous = '' // Retry the read on the next heartbeat, even if the server revision stays constant.
        notify(message(e), true)
      })
    }
  }, '', () => window.dispatchEvent(new Event('session-ended')))
  return stream.connected
}

export function stopLive() {
  stream?.close()
  stream = undefined
}

let operation = 0
export async function safety(action: 'pause' | 'resume' | 'enable_links' | 'suspend_links' | 'emergency_stop') {
  if (!member.value || (safetyBusy.value && action !== 'emergency_stop')) return
  const { sessionId, safetyRevision } = member.value
  const current = ++operation
  const stop = action === 'emergency_stop'
  if (stop) stopFeedback.value = 'pending'
  safetyBusy.value = true
  try {
    const payload = action === 'resume' || action === 'enable_links' ? { action, safetyRevision } : { action }
    const status = await api<Pick<Profile, 'paused' | 'linksSuspended' | 'safetyRevision'>>('/safety', 'POST', payload)
    if (current !== operation || member.value?.sessionId !== sessionId) return
    if (stop && (!Number.isSafeInteger(status.safetyRevision) || status.safetyRevision <= safetyRevision ||
        status.paused !== true || status.linksSuspended !== true)) throw new ApiError('invalid_snapshot')
    if (status.safetyRevision < member.value.safetyRevision) {
      if (stop) stopFeedback.value = member.value.paused && member.value.linksSuspended ? '' : 'unconfirmed'
      return
    }
    if (stop || (status.paused && status.linksSuspended)) stopFeedback.value = ''
    member.value = { ...member.value, ...status }
    revision.value++
    notify(action === 'emergency_stop'
      ? t('Stopped. Interactions are paused and links are off.', 'Zatrzymano. Interakcje wstrzymane, linki wyłączone.')
      : t('Safety settings updated.', 'Zaktualizowano ustawienia bezpieczeństwa.'))
  } catch (err) {
    if (current !== operation || member.value?.sessionId !== sessionId) return
    if (err instanceof ApiError && err.code === 'safety_changed') void refresh().catch(() => undefined)
    if (stop) stopFeedback.value = 'unconfirmed'
    else notify(message(err), true)
  } finally { if (current === operation) safetyBusy.value = false }
}
