<script setup lang="ts">
import { computed, onMounted, onUnmounted, ref, shallowRef } from 'vue'
import { Clock, Link2, LockKeyhole, LogOut, MonitorOff, ShieldCheck, ShieldOff } from '@lucide/vue'
import { api, ApiError, live, message, useClock, useTask } from '../api'
import { t, errorText } from '../localization'
import { isLive, newId, type GuestPanel, type Interaction } from '../models'
import { takeSecret } from '../guestSecret'
import { tabStore } from '../storage'
import Preferences from '../components/Preferences.vue'
import Brand from '../components/Brand.vue'
import RequestComposer from '../components/RequestComposer.vue'
import RequestList from '../components/RequestList.vue'

type Stage = 'loading' | 'pin' | 'session' | 'closed' | 'retry'
const stage = ref<Stage>('loading')
const panel = shallowRef<GuestPanel>()
const statusText = ref('')
const pin = ref('')
const busy = ref(false)
const task = useTask()
const { busy: sending, error } = task
const now = useClock()
const connected = ref(false)
const sent = ref('')
const sessionKey = 'ip.guest'
let secret = takeSecret()
const previous = tabStore.get(sessionKey) ?? ''
let guest = secret ? '' : previous
if (secret) tabStore.set(sessionKey, null)
let socket: ReturnType<typeof live> | undefined
let generation = 0
let noticeTimer: number
const active = computed(() => panel.value?.requests.filter(isLive).length ?? 0)
const remaining = computed(() => Math.max(0, (panel.value?.expiresAt ?? now.value) - now.value))
const canSend = computed(() => !!panel.value && connected.value && panel.value.online && !panel.value.used &&
  remaining.value > 0 && active.value < panel.value.maxConcurrent)

function close(reason: string) {
  ++generation
  socket?.close()
  tabStore.set(sessionKey, null)
  secret = guest = pin.value = ''
  panel.value = undefined
  stage.value = 'closed'
  statusText.value = reason
}
function failure(e: unknown) {
  const code = e instanceof ApiError ? e.code : 'unavailable'
  if (code === 'pin_required' || code === 'invalid_pin') {
    stage.value = 'pin'
    statusText.value = code === 'invalid_pin' ? errorText(code) : ''
    pin.value = ''
  } else if (['link_revoked', 'invalid_link', 'link_expired', 'link_used', 'unauthorized', 'invalid_input'].includes(code)) {
    close(code === 'unauthorized' ? errorText('link_expired') : errorText(code === 'invalid_input' ? 'invalid_link' : code))
  } else {
    stage.value = 'retry'
    statusText.value = message(e)
    socket?.close()
  }
}
async function reload() {
  const current = generation
  try {
    const data = await api<GuestPanel>('/guest/session', 'GET', undefined, guest)
    if (current === generation) panel.value = data
  } catch (e) {
    if (current === generation) failure(e)
  }
}
async function join() {
  if (busy.value) return
  const current = ++generation
  busy.value = true
  statusText.value = ''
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
      tabStore.set(sessionKey, guest)
      secret = pin.value = ''
    }
    const data = await api<GuestPanel>('/guest/session', 'GET', undefined, guest)
    if (current !== generation) return
    panel.value = data
    stage.value = 'session'
    connected.value = false
    socket = live<GuestPanel & { role: 'guest' }>('guest', snapshot => {
      if (current !== generation) return
      panel.value = snapshot
      connected.value = true
    }, guest, code => { if (current === generation) close(errorText(code === 'unauthorized' ? 'link_expired' : code)) })
  } catch (e) {
    if (current === generation) failure(e)
  } finally { busy.value = false }
}
function send(data: Interaction) {
  if (!canSend.value) return
  const current = generation
  void task.run(async () => {
    try {
      await api('/requests', 'POST', { ...data, requestId: newId() }, guest)
      if (current !== generation) return
      sent.value = t('Request sent. Waiting for the receiver.', 'Prośba wysłana. Poczekaj na odbiorcę.')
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
  close(t('You left the session.', 'Sesja zakończona.'))
  try { await api('/guest/session', 'DELETE', {}, token) }
  catch { statusText.value = t('You left locally. Server confirmation is unavailable.', 'Sesję zakończono lokalnie. Brak potwierdzenia serwera.') }
}
const watchConnection = window.setInterval(() => {
  if (stage.value !== 'session') return
  if (remaining.value <= 0) close(errorText('link_expired'))
  else if (!socket?.connected.value) connected.value = false
}, 500)
async function release(token: string) {
  try { await api('/guest/session', 'DELETE', {}, token) }
  catch { /* An unreachable old session remains bounded by its expiry. */ }
}
onMounted(async () => {
  // A new capability replaces this tab's prior session. Wait for its slot before exchanging.
  if (secret && previous) await release(previous)
  if (generation === 0) await join()
})
onUnmounted(() => {
  ++generation
  window.clearInterval(watchConnection)
  window.clearTimeout(noticeTimer)
  socket?.close()
  secret = guest = ''
})
</script>

<template>
  <header class="guest-head"><Brand /><Preferences /></header>
  <main v-if="stage !== 'session' || !panel" class="guest-gate">
    <section v-if="stage === 'loading'" class="panel gate-card" role="status"><span class="spinner"></span>{{ t('Checking access…', 'Sprawdzanie dostępu…') }}</section>
    <form v-else-if="stage === 'pin'" class="panel gate-card form-stack" @submit.prevent="join">
      <span class="tile-icon"><LockKeyhole /></span>
      <h1>{{ t('Enter the link PIN', 'Wpisz PIN do linku') }}</h1>
      <p>{{ t('Use the PIN provided by the person who shared this link. You don’t need an account.', 'Użyj PIN-u od osoby, która udostępniła link. Nie potrzebujesz konta.') }}</p>
      <label class="field">PIN
        <input v-model="pin" type="password" inputmode="numeric" pattern="[0-9]{4,10}" minlength="4" maxlength="10" autocomplete="one-time-code" autofocus required />
      </label>
      <p v-if="statusText" class="error" role="alert">{{ statusText }}</p>
      <button class="primary large" :disabled="busy">{{ t('Open guest panel', 'Otwórz panel gościa') }}</button>
    </form>
    <section v-else class="panel gate-card form-stack" role="status">
      <span class="tile-icon"><ShieldOff /></span>
      <h1>{{ stage === 'closed' ? t('Session closed', 'Sesja zamknięta') : t('Access unavailable', 'Brak dostępu') }}</h1>
      <p>{{ statusText }}</p>
      <button v-if="stage === 'retry'" class="primary" :disabled="busy" @click="join">{{ t('Try again', 'Spróbuj ponownie') }}</button>
    </section>
  </main>
  <main v-else class="guest-content">
    <div class="section-top">
      <div>
        <div class="eyebrow"><Link2 />{{ t('Open Link', 'Otwarty link') }}</div>
        <h1>{{ t('Guest panel', 'Panel gościa') }}</h1>
      </div>
      <button class="outline" @click="leave"><LogOut />{{ t('Leave session', 'Opuść sesję') }}</button>
    </div>
    <div class="guest-status panel">
      <span class="badge" :class="{ ok: connected && panel.online }">
        <span class="dot"></span>
        {{ !connected ? t('Connecting…', 'Łączenie…') : panel.online ? t('Desktop online', 'Komputer online') : t('Desktop offline', 'Komputer offline') }}
      </span>
      <span class="inline"><Clock />{{ t('Expires in', 'Wygasa za') }} {{ Math.ceil(remaining / 60) }} min</span>
      <span class="inline"><ShieldCheck />{{ panel.singleUse ? t('Single use', 'Jednorazowy') : panel.maxRequests + ' ' + t('requests / min', 'próśb / min') }}</span>
      <span class="session-ref">{{ t('Session', 'Sesja') }} #{{ panel.sessionId.slice(-6) }}</span>
    </div>
    <p v-if="!connected || !panel.online" role="status" class="warning inline">
      <MonitorOff />
      {{ connected ? t('The receiving desktop is offline. Requests will be available when it reconnects.', 'Komputer odbiorcy jest offline. Wysyłanie będzie możliwe po ponownym połączeniu.') :
        t('Waiting for a secure connection. Sending is disabled.', 'Oczekiwanie na bezpieczne połączenie. Wysyłanie wyłączone.') }}
    </p>
    <p v-if="panel.used" class="notice" role="status">{{ t('This single-use link has been used. You can still follow the request below.', 'Link został użyty. Poniżej możesz sprawdzić stan prośby.') }}</p>
    <p v-else-if="active >= panel.maxConcurrent" class="notice" role="status">{{ t('Wait for a request to finish or cancel it below.', 'Poczekaj na zakończenie prośby lub anuluj ją poniżej.') }}</p>
    <p v-if="sent" class="notice" role="status">{{ sent }}</p>
    <RequestComposer v-if="!panel.used" :allowed="panel.permissions" :busy="sending" :error="error" :disabled="!canSend" @submit="send" />
    <section class="panel">
      <h2>{{ t('Your requests', 'Twoje prośby') }}</h2>
      <RequestList :items="panel.requests" :guest="guest" @changed="reload" />
    </section>
  </main>
</template>
