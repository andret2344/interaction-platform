<script setup lang="ts">
import { computed, ref, watch } from 'vue'
import { Ban, Clock, Eye, KeyRound, Link2, Link2Off, Monitor, Plus, UsersRound } from '@lucide/vue'
import { api, ApiError, useTask, useClock } from '../api'
import { date, t } from '../localization'
import { selectable, validScope, type Kind, type OpenLink, type Visit } from '../models'
import { member, notify, revision, safety } from '../state'
import { useResource } from '../resources'
import Modal from '../components/Modal.vue'
import PermissionPicker from '../components/PermissionPicker.vue'
import CopyValue from '../components/CopyValue.vue'
import ScopeSummary from '../components/ScopeSummary.vue'
import DeviceGuide from '../components/DeviceGuide.vue'
import ExpiryField from '../components/ExpiryField.vue'
import LoadState from '../components/LoadState.vue'

const now = useClock(5)
const { data, failure, reload } = useResource<{ links: OpenLink[], safetyRevision: number }>('/links')
const { busy, error, run } = useTask()
const devices = computed(() => member.value?.devices.filter(d => d.expiresAt > now.value) ?? [])
const device = (id: string) => member.value?.devices.find(d => d.id === id)
const dialog = ref<'new' | 'copy' | 'guide' | 'revoke' | 'visits' | ''>('')
const target = ref<OpenLink>()
const visits = ref<Visit[]>([])
const url = ref('')
const fresh = () => ({
  label: '', deviceId: devices.value.find(d => d.online)?.id ?? devices.value[0]?.id ?? '',
  permissions: [] as Kind[], expiresIn: 3600, singleUse: true, pin: '',
  maxRequests: 5, maxGuests: 3, maxConcurrent: 1,
})
const form = ref(fresh())
const allowed = computed(() => selectable(device(form.value.deviceId)?.permissions ?? [], !!member.value?.rewardsEnabled))
watch(() => form.value.deviceId, () => { form.value.permissions = [] })
watch(allowed, kinds => { form.value.permissions = form.value.permissions.filter(k => kinds.includes(k)) })
const filter = ref<'current' | 'all'>('current')
const current = (link: OpenLink) => link.expiresAt > now.value && !['revoked', 'expired'].includes(link.state) && (link.state !== 'used' || link.activeGuests)
const links = computed(() => data.value?.links.filter(link => filter.value === 'all' || current(link)) ?? [])
const state = (link: OpenLink) => ({
  active: t('Active', 'Aktywny'), used: t('Used', 'Użyty'), expired: t('Expired', 'Wygasł'),
  disabled: t('Disabled', 'Wyłączony'), revoked: t('Revoked', 'Cofnięto'),
})[link.expiresAt <= now.value && link.state !== 'revoked' ? 'expired' : link.state]
function open() {
  form.value = fresh()
  error.value = ''
  dialog.value = devices.value.length ? 'new' : 'guide'
}
function close() {
  if (busy.value) return
  dialog.value = ''
  url.value = ''
  form.value.pin = ''
  error.value = ''
  target.value = undefined
}
function create() {
  void run(async () => {
    const { pin, ...fields } = form.value
    const result = await api<{ url: string }>('/links', 'POST', { ...fields, ...(pin ? { pin } : {}) })
    url.value = result.url
    form.value = fresh()
    dialog.value = 'copy'
    filter.value = 'current'
    await reload()
  })
}
function update(link: OpenLink, revoke = false) {
  void run(async () => {
    if (revoke) await api('/links/' + link.id, 'DELETE')
    else {
      const settings = link.state === 'disabled' ? { enabled: true, safetyRevision: data.value?.safetyRevision } : { enabled: false }
      try {
        await api('/links/' + link.id, 'PATCH', settings)
      } catch (e) {
        if (e instanceof ApiError && e.code === 'safety_changed') await reload()
        throw e
      }
    }
    dialog.value = ''
    notify(revoke ? t('Link revoked and sessions closed.', 'Dostęp cofnięty, sesje zamknięte.') :
      link.state === 'disabled' ? t('Link enabled.', 'Link włączony.') : t('Link disabled and sessions closed.', 'Link wyłączony, sesje zamknięte.'))
    await reload()
  })
}
async function refreshVisits(link: OpenLink) {
  const result = await api<{ visits: Visit[] }>('/links/' + link.id + '/visits')
  if (target.value?.id === link.id) visits.value = result.visits
}
function viewVisits(link: OpenLink) {
  target.value = link
  visits.value = []
  dialog.value = 'visits'
  void run(() => refreshVisits(link))
}
function removeVisit(visit: Visit) {
  const link = target.value
  if (!link) return
  void run(async () => {
    await api('/guest-sessions/' + visit.id, 'DELETE')
    await Promise.all([refreshVisits(link), reload()])
  })
}
watch(revision, () => {
  const link = target.value
  if (dialog.value === 'visits' && link) void run(() => refreshVisits(link))
})
</script>

<template>
  <template v-if="member">
    <div class="section-top">
      <div class="stack">
        <h1>{{ t('Invite a guest', 'Zaproś gościa') }}</h1>
        <p>{{ t('Share specific interactions with anyone. No account needed.', 'Udostępnij wybrane interakcje dowolnej osobie. Konto nie jest wymagane.') }}</p>
      </div>
      <button class="primary" :disabled="busy" @click="open"><Plus />{{ devices.length ? t('Create link', 'Utwórz link') : t('Connect desktop', 'Połącz komputer') }}</button>
    </div>
    <div class="split toolbar">
      <div class="segments">
        <button :aria-pressed="filter === 'current'" @click="filter = 'current'">{{ t('Current', 'Bieżące') }}</button>
        <button :aria-pressed="filter === 'all'" @click="filter = 'all'">{{ t('All links', 'Wszystkie linki') }}</button>
      </div>
      <button class="outline compact" @click="safety(member.linksSuspended ? 'enable_links' : 'suspend_links')">
        <Link2 v-if="member.linksSuspended" /><Link2Off v-else />
        {{ member.linksSuspended ? t('Enable links', 'Włącz linki') : t('Suspend all links', 'Wstrzymaj wszystkie linki') }}
      </button>
    </div>
    <LoadState :loaded="!!data" :failure="failure" @retry="reload" />
    <p v-if="error && !dialog" class="error" role="alert">{{ error }}</p>
    <section v-if="data && !links.length" class="panel empty hero-empty">
      <span class="tile-icon"><Link2 /></span>
      <h2>{{ t('No links here yet', 'Brak linków') }}</h2>
      <p>{{ devices.length ? t('Start with a short, single-use link. Every request still needs your approval on the desktop.', 'Zacznij od krótkiego linku jednorazowego. Każda prośba nadal wymaga potwierdzenia na komputerze.') :
        t('Connect your desktop and choose what guests can request. You can end access at any time.', 'Połącz komputer i wybierz, o co mogą prosić goście. Dostęp możesz cofnąć w każdej chwili.') }}</p>
    </section>
    <div v-else class="card-grid">
      <article v-for="link in links" :key="link.id" class="panel link-card">
        <header class="split">
          <div class="inline"><span class="tile-icon"><Link2 /></span><h2>{{ link.label }}</h2></div>
          <span class="badge" :class="{ ok: link.state === 'active' && !member.linksSuspended && !member.paused && current(link) }">
            {{ link.state === 'active' && current(link) && (member.linksSuspended || member.paused) ? t('Suspended', 'Wstrzymano') : state(link) }}
          </span>
        </header>
        <div class="meta-line">
          <span><Monitor />{{ device(link.deviceId)?.label }} · {{ device(link.deviceId)?.online ? t('Online', 'Online') : t('Offline', 'Offline') }}</span>
          <span><Clock />{{ date(link.expiresAt) }}</span>
          <span v-if="link.pinProtected"><KeyRound />PIN</span>
        </div>
        <ScopeSummary :permissions="link.permissions" />
        <p class="small">{{ link.singleUse ? t('Single use', 'Jednorazowy') : link.maxRequests + ' ' + t('requests / min', 'próśb / min') + ' · ' + link.maxConcurrent + ' ' + t('at once', 'jednocześnie') }}</p>
        <footer class="split">
          <button class="text-button" :disabled="busy" @click="viewVisits(link)"><UsersRound />{{ link.activeGuests }}/{{ link.maxGuests }} {{ t('guests', 'gości') }}<Eye /></button>
          <div v-if="current(link)" class="actions">
            <button v-if="link.state !== 'used'" class="compact outline" :disabled="busy" @click="update(link)">
              {{ link.state === 'disabled' ? t('Enable', 'Włącz') : t('Disable', 'Wyłącz') }}
            </button>
            <button class="compact danger" :disabled="busy" @click="target = link; dialog = 'revoke'; error = ''"><Ban />{{ t('Revoke', 'Cofnij') }}</button>
          </div>
        </footer>
      </article>
    </div>
    <Modal v-if="dialog === 'guide'" :title="t('Connect a desktop', 'Połącz komputer')" @close="close"><DeviceGuide /></Modal>
    <Modal v-if="dialog === 'new'" wide :title="t('Create Open Link', 'Utwórz otwarty link')" @close="close">
      <form class="form-stack" @submit.prevent="create">
        <div class="field-row">
          <label class="field">{{ t('Link label', 'Nazwa linku') }}
            <input v-model.trim="form.label" maxlength="60" required :placeholder="t('Friday game night', 'Piątkowe gry')" autofocus />
          </label>
          <label class="field">{{ t('Desktop', 'Komputer') }}
            <select v-model="form.deviceId" required>
              <option v-for="d in devices" :key="d.id" :value="d.id">{{ d.label }} · {{ d.online ? 'Online' : 'Offline' }}</option>
            </select>
          </label>
        </div>
        <PermissionPicker v-model="form.permissions" :available="allowed" />
        <div class="field-row">
          <ExpiryField v-model="form.expiresIn" />
          <label class="field">{{ t('PIN (optional)', 'PIN (opcjonalnie)') }}
            <input v-model="form.pin" type="password" inputmode="numeric" pattern="[0-9]{4,10}" minlength="4" maxlength="10" autocomplete="new-password" :placeholder="t('4–10 digits', '4–10 cyfr')" />
          </label>
        </div>
        <label class="checkbox"><input v-model="form.singleUse" type="checkbox" />{{ t('Single use · one guest, one request', 'Jednorazowy · jeden gość i jedna prośba') }}</label>
        <div v-if="!form.singleUse" class="field-row">
          <label class="field">{{ t('Guests at once', 'Liczba gości') }}<input v-model.number="form.maxGuests" required type="number" min="1" max="30" /></label>
          <label class="field">{{ t('Requests per minute', 'Prośby na minutę') }}<input v-model.number="form.maxRequests" required type="number" min="1" max="20" /></label>
          <label class="field">{{ t('Requests at once', 'Jednoczesne prośby') }}<input v-model.number="form.maxConcurrent" required type="number" min="1" max="3" /></label>
        </div>
        <small>{{ t('Anyone with the URL and PIN can ask. You decide on each request. Guest sessions last up to 30 minutes.', 'Każdy z linkiem i PIN-em może wysłać prośbę. Za każdym razem decydujesz. Sesje gości trwają do 30 minut.') }}</small>
        <p v-if="error" class="error" role="alert">{{ error }}</p>
        <div class="modal-actions">
          <button type="button" class="ghost" :disabled="busy" @click="close">{{ t('Cancel', 'Anuluj') }}</button>
          <button class="primary" :disabled="busy || !form.permissions.length || !validScope(form.permissions)"><Link2 />{{ t('Create link', 'Utwórz link') }}</button>
        </div>
      </form>
    </Modal>
    <Modal v-if="dialog === 'copy'" :title="t('Your link is ready', 'Twój link jest gotowy')" @close="close">
      <div class="form-stack">
        <p>{{ t('Copy it now. For privacy, this URL is shown only once. Send the PIN separately if you set one.', 'Skopiuj teraz. Ze względów prywatności ten adres pojawi się tylko raz. Jeśli masz PIN, przekaż go osobno.') }}</p>
        <CopyValue :value="url" :label="t('Guest URL', 'Adres dla gościa')" />
        <button class="primary" :disabled="busy" @click="close">{{ t('Done', 'Gotowe') }}</button>
      </div>
    </Modal>
    <Modal v-if="dialog === 'revoke' && target" :title="t('Revoke link?', 'Cofnąć dostęp?')" @close="close">
      <div class="form-stack">
        <p><strong>{{ target.label }}</strong> · {{ t('All guests will lose access and current requests will stop. This cannot be undone.', 'Goście utracą dostęp, a trwające prośby zostaną zatrzymane. Tej operacji nie można cofnąć.') }}</p>
        <p v-if="error" class="error" role="alert">{{ error }}</p>
        <button class="danger-fill" :disabled="busy" @click="update(target, true)">{{ t('Revoke link', 'Cofnij dostęp') }}</button>
      </div>
    </Modal>
    <Modal v-if="dialog === 'visits' && target" :title="t('Guest history', 'Historia gości')" @close="close">
      <strong>{{ target.label }}</strong>
      <p>{{ t('Ending one session stops its requests. Anyone with a reusable link can join again until you revoke it.', 'Zakończenie sesji zatrzymuje jej prośby. Do cofnięcia dostępu link wielorazowy pozwala wrócić.') }}</p>
      <p v-if="busy && !visits.length" class="empty" role="status">{{ t('Loading…', 'Wczytywanie…') }}</p>
      <p v-else-if="error" class="error" role="alert">{{ error }}</p>
      <p v-else-if="!visits.length" class="empty">{{ t('No guest visits.', 'Brak odwiedzin.') }}</p>
      <ul v-else class="item-list">
        <li v-for="visit in visits" :key="visit.id" class="record">
          <div class="record-title"><strong>#{{ visit.id.slice(-6) }}</strong><small>{{ date(visit.createdAt) }}</small></div>
          <small>{{ visit.requestCount }} {{ t('requests', 'próśb') }}</small>
          <span v-if="visit.revokedAt || visit.expiresAt <= now" class="badge">{{ t('Ended','Zakończono') }}</span>
          <button v-else class="danger compact" :disabled="busy" @click="removeVisit(visit)">{{ t('End session', 'Zakończ sesję') }}</button>
        </li>
      </ul>
    </Modal>
  </template>
</template>
