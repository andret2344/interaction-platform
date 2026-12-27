<script setup lang="ts">
import { computed, onMounted, onBeforeUnmount, ref, shallowRef, watch } from 'vue'
import { Clock, Link2, LockKeyhole, LogOut, MonitorOff, ShieldCheck, ShieldOff } from '@lucide/vue'
import { api, ApiError, live, useClock, useTask } from '../api'
import { count, t, errorText, usePageTitle } from '../localization'
import { isLive, newId, type GuestPanel, type Interaction } from '../models'
import { guestSession, keepGuestSession, takeSecret } from '../guestSecret'
import { validGuestState } from '../guestState'
import Preferences from '../components/Preferences.vue'
import DesktopOffer from '../components/DesktopOffer.vue'
import Brand from '../components/Brand.vue'
import RequestComposer from '../components/RequestComposer.vue'
import RequestList from '../components/RequestList.vue'

type Stage = 'loading' | 'pin' | 'session' | 'closed' | 'retry'
const stage = ref<Stage>('loading')
const heading = ref<HTMLHeadingElement>()
const pinField = ref<HTMLInputElement>()
const title = computed(() => ({
  loading: t('Open Link', 'Otwarty link'),
  pin: t('Enter the link PIN', 'Wpisz PIN do linku'),
  session: t('Guest panel', 'Panel gościa'),
  closed: t('Session closed', 'Sesja zamknięta'),
  retry: t('Access unavailable', 'Brak dostępu'),
})[stage.value])
usePageTitle(() => title.value)
watch(stage, () => {
  // Restore a reading position when the previous form or panel disappeared.
  if (document.activeElement === document.body) heading.value?.focus()
}, { flush: 'post' })
const panel = shallowRef<GuestPanel>()
const reasonCode = ref('')
const now = useClock()
const retryAt = ref(0)
const waiting = computed(() => now.value < retryAt.value)
watch(reasonCode, reason => {
  if (reason === 'invalid_pin') pinField.value?.focus()
}, { flush: 'post' })
const statusText = computed(() => {
  switch (reasonCode.value) {
    case '': return ''
    case 'left': return t('You left the session.', 'Sesja zakończona.')
    case 'unconfirmed': return t('You left locally. Server confirmation is unavailable.', 'Sesję zakończono lokalnie. Brak potwierdzenia serwera.')
    case 'rate_limited': {
      if (!retryAt.value) return errorText(reasonCode.value)
      if (!waiting.value) return t('You can try again now.', 'Możesz już spróbować ponownie.')
      const time = new Date(retryAt.value * 1000).toLocaleTimeString(t('en', 'pl'))
      return t(`Too many attempts. Try again at ${time}.`, `Zbyt wiele prób. Spróbuj ponownie o ${time}.`)
    }
    default: return errorText(reasonCode.value)
  }
})
const pin = ref('')
const busy = ref(false)
const task = useTask()
const { busy: sending, error } = task
const socket = shallowRef<ReturnType<typeof live>>()
const connected = computed(() => socket.value?.connected.value ?? false)
const sent = ref('')
const awaiting = computed(() => panel.value?.requests.some(r => r.id === sent.value && r.status === 'requested'))
let secret = takeSecret()
let previous = guestSession()
let guest = secret ? '' : previous
const prepareDesktop = () => api('/guest/handoff', 'POST', {}, guest)
if (secret) keepGuestSession('')
let generation = 0
let readVersion = 0
let noticeTimer: number
const active = computed(() => panel.value?.requests.filter(isLive).length ?? 0)
const remaining = computed(() => Math.max(0, (panel.value?.expiresAt ?? now.value) - now.value))
const canSend = computed(() => !!panel.value && connected.value && panel.value.online && !panel.value.used &&
  remaining.value > 0 && active.value < panel.value.maxConcurrent)

function close(reason: string) {
  ++generation
  socket.value?.close()
  socket.value = undefined
  keepGuestSession('')
  secret = guest = pin.value = ''
  panel.value = undefined
  stage.value = 'closed'
  reasonCode.value = reason
}
function failure(e: unknown) {
  const code = e instanceof ApiError ? e.code : 'unavailable'
  pin.value = ''
  retryAt.value = e instanceof ApiError && code === 'rate_limited' && e.retryAfter
    ? Math.ceil(Date.now() / 1000) + e.retryAfter : 0
  if (code === 'pin_required' || code === 'invalid_pin') {
    stage.value = 'pin'
    reasonCode.value = code === 'invalid_pin' ? code : ''
  } else if (['link_revoked', 'invalid_link', 'link_expired', 'link_used', 'unauthorized', 'invalid_input'].includes(code)) {
    close(code === 'unauthorized' ? 'link_expired' : code === 'invalid_input' ? 'invalid_link' : code)
  } else {
    stage.value = 'retry'
    reasonCode.value = code
    socket.value?.close()
  }
}
function updatePanel(data: unknown) {
  if (!validGuestState(data, panel.value)) throw new ApiError('invalid_snapshot')
  panel.value = data
}
async function reload() {
  // A later read or authenticated snapshot wins, even when the earlier HTTP response arrives last.
  const current = generation
  const version = ++readVersion
  const fresh = () => current === generation && version === readVersion && stage.value === 'session'
  try {
    const data = await api<unknown>('/guest/session', 'GET', undefined, guest)
    if (fresh()) updatePanel(data)
  } catch (e) {
    if (fresh()) failure(e)
  }
}
async function join() {
  if (busy.value || waiting.value) return
  const current = ++generation
  busy.value = true
  reasonCode.value = ''
  try {
    if (!guest) {
      if (!/^l_[A-Za-z0-9_-]{43}$/.test(secret)) throw new ApiError('invalid_link')
      const result = await api<{ token: string }>('/guest/access', 'POST',
        { token: secret, ...(pin.value ? { pin: pin.value } : {}) })
      if (current !== generation) {
        await release(result.token)
        return
      }
      guest = result.token
      keepGuestSession(guest)
      secret = pin.value = ''
    }
    const data = await api<unknown>('/guest/session', 'GET', undefined, guest)
    if (current !== generation) return
    updatePanel(data)
    stage.value = 'session'
    socket.value = live<GuestPanel & { role: 'guest' }>('guest', snapshot => {
      if (current !== generation) return
      ++readVersion
      updatePanel(snapshot)
    }, guest, code => { if (current === generation) close(code === 'unauthorized' ? 'link_expired' : code) })
  } catch (e) {
    if (current === generation) failure(e)
  } finally { busy.value = false }
}
function send(data: Interaction) {
  if (!socket.value?.current() || !canSend.value || !panel.value || panel.value.expiresAt * 1000 <= Date.now()) return
  const current = generation
  void task.run(async () => {
    try {
      const result = await api<{ id: string }>('/requests', 'POST', { ...data, requestId: newId() }, guest)
      if (current !== generation) return
      sent.value = result.id
      window.clearTimeout(noticeTimer)
      noticeTimer = window.setTimeout(() => { sent.value = '' }, 3000)
      await reload()
    } catch (e) {
      if (current !== generation) return
      if (e instanceof ApiError && [401,410].includes(e.status)) failure(e)
      else { await reload(); throw e }
    }
  })
}
async function leave() {
  const token = guest
  close('left')
  try { await api('/guest/session', 'DELETE', {}, token) }
  catch { reasonCode.value = 'unconfirmed' }
}
watch([remaining, stage], ([seconds, phase]) => {
  if (phase === 'session' && seconds <= 0) close('link_expired')
})
async function release(token: string) {
  try { await api('/guest/session', 'DELETE', {}, token) }
  catch { /* An unreachable old session remains bounded by its expiry. */ }
}
onMounted(async () => {
  // A new capability replaces this tab's prior session. Wait for its slot before exchanging.
  if (secret && previous) await release(previous)
  previous = ''
  if (generation === 0) await join()
})
onBeforeUnmount(() => {
  ++generation
  window.clearTimeout(noticeTimer)
  socket.value?.close()
  secret = guest = ''
})
</script>

<template>
  <header class="guest-head"><Brand /><Preferences /></header>
  <main v-if="stage !== 'session' || !panel" class="guest-gate">
    <section v-if="stage === 'loading'" class="panel gate-card" role="status"><span class="spinner"></span>{{ t('Checking access…', 'Sprawdzanie dostępu…') }}</section>
    <form v-else-if="stage === 'pin'" class="panel gate-card form-stack" @submit.prevent="join">
      <span class="tile-icon"><LockKeyhole /></span>
      <h1>{{ title }}</h1>
      <p>{{ t('Use the PIN provided by the person who shared this link. You don’t need an account.', 'Użyj PIN-u od osoby, która udostępniła link. Nie potrzebujesz konta.') }}</p>
      <label class="field">PIN
        <input ref="pinField" v-model="pin" type="password" inputmode="numeric"
          :aria-invalid="!!statusText" :aria-describedby="statusText ? 'pin-error' : undefined" pattern="[0-9]{4,10}" minlength="4" maxlength="10" autocomplete="one-time-code" autofocus required />
      </label>
      <p v-if="statusText" id="pin-error" class="error" role="alert">{{ statusText }}</p>
      <button class="primary large" :disabled="busy">{{ t('Open guest panel', 'Otwórz panel gościa') }}</button>
    </form>
    <section v-else class="panel gate-card form-stack" role="status">
      <span class="tile-icon"><ShieldOff /></span>
      <h1 ref="heading" tabindex="-1" aria-describedby="guest-reason">{{ title }}</h1>
      <p id="guest-reason">{{ statusText }}</p>
      <button v-if="stage === 'retry'" class="primary" :disabled="busy || waiting" @click="join">{{ t('Try again', 'Spróbuj ponownie') }}</button>
    </section>
  </main>
  <main v-else class="guest-content">
    <div class="section-top">
      <div>
        <div class="eyebrow"><Link2 />{{ t('Open Link', 'Otwarty link') }}</div>
        <h1 ref="heading" tabindex="-1">{{ title }}</h1>
      </div>
      <button class="outline" @click="leave"><LogOut />{{ t('Leave session', 'Opuść sesję') }}</button>
    </div>
    <div class="guest-status panel">
      <span class="badge" role="status" :class="{ ok: connected && panel.online }">
        <span class="dot"></span>
        {{ !connected ? t('Connecting…', 'Łączenie…') : panel.online ? t('Desktop online', 'Komputer online') : t('Desktop offline', 'Komputer offline') }}
      </span>
      <span class="inline"><Clock />{{ t('Expires in', 'Wygasa za') }} {{ Math.ceil(remaining / 60) }} min</span>
      <span class="inline"><ShieldCheck />{{ panel.singleUse ? t('Single use', 'Jednorazowy') : count(panel.maxRequests, 'request') + ' / min' }}</span>
      <span class="session-ref">{{ t('Session', 'Sesja') }} #{{ panel.sessionId.slice(-6) }}</span>
    </div>
    <p v-if="!connected || !panel.online" role="status" class="warning inline">
      <MonitorOff />
      {{ connected ? t('The receiving desktop is offline. Requests will be available when it reconnects.', 'Komputer odbiorcy jest offline. Wysyłanie będzie możliwe po ponownym połączeniu.') :
        t('Waiting for a secure connection. Sending is disabled.', 'Oczekiwanie na bezpieczne połączenie. Wysyłanie wyłączone.') }}
    </p>
    <p v-if="panel.remainingUses !== null && !panel.singleUse" class="small">{{ t('Uses left', 'Pozostałe użycia') }} {{ panel.remainingUses }}</p>
    <p v-if="panel.used" class="notice" role="status">{{ t('This link has been used. You can still follow the request below.', 'Link został użyty. Poniżej możesz sprawdzić stan prośby.') }}</p>
    <p v-else-if="active >= panel.maxConcurrent" class="notice" role="status">{{ t('Wait for a request to finish or cancel it below.', 'Poczekaj na zakończenie prośby lub anuluj ją poniżej.') }}</p>
    <p v-if="awaiting" class="notice" role="status">{{ t('Request sent. Connecting to the desktop.', 'Wysłano. Łączenie z komputerem.') }}</p>
    <RequestComposer v-if="!panel.used" :allowed="panel.permissions" :busy="sending" :error="error" :disabled="!canSend" @submit="send" />
    <DesktopOffer :key="panel.sessionId" :prepare="prepareDesktop" />
    <section class="panel">
      <h2>{{ t('Your requests', 'Twoje prośby') }}</h2>
      <RequestList :items="panel.requests" :guest="guest" @changed="reload" />
    </section>
  </main>
</template>
