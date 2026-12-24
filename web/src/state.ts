import { computed, ref, shallowRef } from 'vue'
import { api, ApiError, bindSession, live, message } from './api'
import { language, t } from './localization'
import type { Profile } from './models'

export const member = shallowRef<Profile | null>(null)
export const onlineDevices = computed(() => member.value?.devices.filter(device => device.online) ?? [])
export const revision = ref(0)
export const toast = ref('')
export const toastError = ref(false)
export const safetyBusy = ref(false)
let toastTimer: number | undefined
let counter = 0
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
  safetyBusy.value = false
  stopLive()
  bindSession()
  member.value = null
  toast.value = ''
}

export async function session() {
  const current = ++counter
  const { member: profile } = await api<{ member: Profile | null }>('/auth/session')
  if (current !== counter) return
  bindSession(profile?.sessionId)
  member.value = profile
  if (profile) language.value = profile.locale
}

export async function refresh() {
  const current = ++counter
  const profile = await api<Profile>('/me')
  if (current === counter && member.value?.sessionId === profile.sessionId && profile.safetyRevision >= member.value.safetyRevision) {
    member.value = profile
    revision.value++
  }
}

export function startLive() {
  stopLive()
  let previous = ''
  stream = live<{ role: 'member', revision: string }>('member', data => {
    if (data.revision !== previous) {
      previous = data.revision
      void refresh().catch(e => notify(message(e), true))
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
  safetyBusy.value = true
  try {
    const payload = action === 'resume' || action === 'enable_links' ? { action, safetyRevision } : { action }
    const status = await api<Pick<Profile, 'paused' | 'linksSuspended' | 'safetyRevision'>>('/safety', 'POST', payload)
    if (current !== operation || member.value?.sessionId !== sessionId || status.safetyRevision < member.value.safetyRevision) return
    member.value = { ...member.value, ...status }
    revision.value++
    notify(action === 'emergency_stop'
      ? t('Stopped. Interactions are paused and links are off.', 'Zatrzymano. Interakcje wstrzymane, linki wyłączone.')
      : t('Safety settings updated.', 'Zaktualizowano ustawienia bezpieczeństwa.'))
  } catch (err) {
    if (current !== operation || member.value?.sessionId !== sessionId) return
    if (err instanceof ApiError && err.code === 'safety_changed') void refresh().catch(() => undefined)
    notify(action === 'emergency_stop'
      ? t('Stop is unconfirmed. Use Emergency stop on the receiving desktop now.', 'Brak potwierdzenia. Użyj przycisku Zatrzymaj wszystko na komputerze odbiorcy.')
      : message(err), true)
  } finally { if (current === operation) safetyBusy.value = false }
}
