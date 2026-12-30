<script setup lang="ts">
import { computed, ref, watch } from 'vue'
import { useRoute, useRouter } from 'vue-router'
import { Ban, Clock, Eye, KeyRound, Link2, Link2Off, Monitor, Plus, UsersRound } from '@lucide/vue'
import { api, ApiError, useTask, useClock } from '../api'
import { availability, count, date, t } from '../localization'
import { selectable, validScope, type Kind, type OpenLink } from '../models'
import { member, notify, safety } from '../state'
import { guestReadiness } from '../devices'
import { usePages } from '../resources'
import Modal from '../components/Modal.vue'
import ApplyPreset from '../components/ApplyPreset.vue'
import PermissionPicker from '../components/PermissionPicker.vue'
import CopyValue from '../components/CopyValue.vue'
import ScopeSummary from '../components/ScopeSummary.vue'
import DeviceGuide from '../components/DeviceGuide.vue'
import GuestHistory from '../components/GuestHistory.vue'
import HistoryPaging from '../components/HistoryPaging.vue'
import LinkPermissions from '../components/LinkPermissions.vue'
import LinkLifetime from '../components/LinkLifetime.vue'
import LoadState from '../components/LoadState.vue'

const now = useClock(5)
const filter = ref<'current' | 'all'>('current')
const { data, failure, reload, heading, page, move } =
  usePages<{ links: OpenLink[], safetyRevision: number }>(() => '/links?view=' + filter.value)
const { busy, error, run } = useTask()
const devices = computed(() => member.value?.devices.filter(d => d.expiresAt > now.value) ?? [])
const device = (id: string) => member.value?.devices.find(d => d.id === id)
const dialog = ref<'new' | 'copy' | 'guide' | 'revoke' | 'visits' | 'permissions' | 'move' | ''>('')
const target = ref<OpenLink>()
const replacement = ref('')
const replacements = computed(() => devices.value.filter(d => {
  const allowed = selectable(d.permissions)
  return target.value?.permissions.every(kind => allowed.includes(kind))
}))
let moveRevision = 0
function chooseComputer(link: OpenLink) {
  if (!data.value) return
  target.value = link
  moveRevision = data.value.safetyRevision
  replacement.value = ''
  error.value = ''
  dialog.value = 'move'
}
function moveLink() {
  const link = target.value
  const deviceId = replacement.value
  if (!link || dialog.value !== 'move' || !replacements.value.some(d => d.id === deviceId)) return
  void run(async () => {
    try {
      await api('/links/' + link.id, 'PATCH', {
        previousDeviceId: link.deviceId, deviceId, permissions: link.permissions,
        delivery: 'automatic', safetyRevision: moveRevision,
      })
      dialog.value = ''
      notify(t('Computer changed. Guests can reopen the same link.', 'Zmieniono komputer. Goście mogą ponownie otworzyć ten sam link.'))
    } finally { await reload() }
  })
}
const url = ref('')
const fresh = () => ({
  delivery: 'automatic', safetyRevision: data.value?.safetyRevision,
  label: '', deviceId: devices.value.length === 1 ? devices.value[0]!.id : '',
  permissions: [] as Kind[], expiresIn: 3600 as number | null, maxUses: 1 as number | null, pin: '',
  maxRequests: 5, maxGuests: 3, maxConcurrent: 1,
})
const form = ref(fresh())
const allowed = computed(() => selectable(device(form.value.deviceId)?.permissions ?? []))
watch(() => form.value.deviceId, () => { form.value.permissions = [] })
watch(allowed, kinds => { form.value.permissions = form.value.permissions.filter(k => kinds.includes(k)) })
const current = (link: OpenLink) => (link.expiresAt === null || link.expiresAt > now.value) && !['revoked', 'expired'].includes(link.state) && (link.state !== 'used' || link.activeGuests)
const links = computed(() => data.value?.links.filter(link => filter.value === 'all' || current(link)) ?? [])
const editing = computed(() => dialog.value === 'permissions'
  ? data.value?.links.find(link => link.id === target.value?.id && current(link) && link.state !== 'used') : undefined)
watch(editing, (next, was) => {
  if (was && !next && dialog.value === 'permissions') {
    close()
    notify(t('This link is no longer available for changes.', 'Tego linku nie można już zmienić.'))
  }
})
const readiness = (id: string) => member.value && guestReadiness(member.value, device(id), now.value)
function state(link: OpenLink) {
  if (link.state === 'revoked') return t('Revoked', 'Cofnięto')
  if (link.state === 'expired' || (link.expiresAt !== null && link.expiresAt <= now.value)) return t('Expired', 'Wygasł')
  if (link.state === 'used') return t('Used', 'Użyty')
  if (link.state === 'disabled') return t('Disabled', 'Wyłączony')
  switch (readiness(link.deviceId)) {
    case 'expired': return t('Choose a computer', 'Wybierz komputer')
    case 'offline': return t('Computer offline', 'Komputer offline')
    case 'dnd': return availability('dnd')
    case 'ready': return t('Active', 'Aktywny')
    default: return t('Suspended', 'Wstrzymano')
  }
}
// The dashboard shortcut opens an empty form once, after the current safety revision arrives.
const route = useRoute()
const router = useRouter()
if (route.query.create === '1') {
  watch(data, () => {
    void router.replace('/links')
    if (!dialog.value) open()
  }, { once: true })
}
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
    const prefix = location.origin + '/guest#'
    if (typeof result.url !== 'string' || !result.url.startsWith(prefix) ||
      !/^l_[A-Za-z0-9_-]{43}$/.test(result.url.slice(prefix.length))) throw new ApiError('invalid_link')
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
function viewVisits(link: OpenLink) {
  target.value = link
  error.value = ''
  dialog.value = 'visits'
}
</script>

<template>
  <template v-if="member">
    <div class="section-top">
      <div class="stack">
        <h1>{{ t('Invite a guest', 'Zaproś gościa') }}</h1>
        <p>{{ t('Share specific interactions with anyone. No account needed.', 'Udostępnij wybrane interakcje dowolnej osobie. Konto nie jest wymagane.') }}</p>
      </div>
      <button class="primary" :disabled="busy || !data" @click="open"><Plus />{{ devices.length ? t('Create link', 'Utwórz link') : t('Connect desktop', 'Połącz komputer') }}</button>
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
    <h2 v-if="filter === 'all'" ref="heading" class="link-history" tabindex="-1">
      {{ t('Link history', 'Historia linków') }}<template v-if="page > 1"> · {{ t('Page', 'Strona') }} {{ page }}</template>
    </h2>
    <LoadState :loaded="!!data" :failure="failure" @retry="reload" />
    <p v-if="error && !dialog" class="error" role="alert">{{ error }}</p>
    <p v-if="data && !links.length && page > 1" class="panel empty">{{ t('No older links remain.', 'Nie ma już starszych linków.') }}</p>
    <section v-else-if="data && !links.length" class="panel empty hero-empty">
      <span class="tile-icon"><Link2 /></span>
      <h2>{{ t('No links here yet', 'Brak linków') }}</h2>
      <p>{{ devices.length ? t('Start with one use. You can end a visit or revoke a link at any time.', 'Zacznij od jednego użycia. Zawsze możesz zakończyć sesję lub unieważnić link.') :
        t('Connect your desktop and choose what guests can request. You can end access at any time.', 'Połącz komputer i wybierz, o co mogą prosić goście. Dostęp możesz cofnąć w każdej chwili.') }}</p>
    </section>
    <div v-else class="card-grid">
      <article v-for="link in links" :key="link.id" class="panel link-card">
        <header class="split">
          <div class="inline"><span class="tile-icon"><Link2 /></span><h2 :id="'link-' + link.id">{{ link.label }}</h2></div>
          <span class="badge" :class="{ ok: link.state === 'active' && current(link) && readiness(link.deviceId) === 'ready' }">
            {{ state(link) }}
          </span>
        </header>
        <div class="meta-line">
          <span><Monitor />{{ device(link.deviceId)?.label }} · {{ availability(device(link.deviceId)?.availability ?? 'offline') }}</span>
          <span><Clock />{{ link.expiresAt === null ? t('No expiry', 'Bezterminowy') : date(link.expiresAt) }}</span>
          <span v-if="link.pinProtected"><KeyRound />PIN</span>
        </div>
        <div v-if="current(link) && link.state !== 'used' && (device(link.deviceId)?.expiresAt ?? Infinity) <= now" class="stack">
          <p class="warning">{{ t('This computer’s sign-in expired. The link still works once you choose another computer.',
            'Sesja komputera wygasła. Wybierz inny komputer, aby nadal korzystać z tego linku.') }}</p>
          <button class="outline compact" :disabled="busy" @click="chooseComputer(link)">{{ t('Choose computer', 'Wybierz komputer') }}</button>
        </div>
        <div class="link-scope">
          <ScopeSummary :permissions="link.permissions" />
          <button v-if="current(link) && link.state !== 'used' && link.permissions.length > 1"
            class="text-button compact" :disabled="busy" :aria-describedby="'link-' + link.id"
            @click="target = link; dialog = 'permissions'">{{ t('Limit access', 'Ogranicz dostęp') }}</button>
        </div>
        <p class="small">{{ t('Uses', 'Użycia') }} {{ link.uses }} / {{ link.maxUses ?? '∞' }} · {{ link.singleUse ? t('Single use', 'Jednorazowy') : count(link.maxRequests, 'request') + ' / min · ' + link.maxConcurrent + ' ' + t('at once', 'jednocześnie') }}</p>
        <footer class="split">
          <button class="text-button" :disabled="busy" :aria-describedby="'link-' + link.id"
            :title="t('Guest history', 'Historia gości')" @click="viewVisits(link)">
            <UsersRound />{{ link.activeGuests }}/{{ count(link.maxGuests, 'guest') }}<Eye />
          </button>
          <div v-if="current(link)" class="actions">
            <button v-if="link.state !== 'used'" class="compact outline" :disabled="busy" @click="update(link)">
              {{ link.state === 'disabled' ? t('Enable', 'Włącz') : t('Disable', 'Wyłącz') }}
            </button>
            <button class="compact danger" :disabled="busy" @click="target = link; dialog = 'revoke'; error = ''"><Ban />{{ t('Revoke', 'Cofnij') }}</button>
          </div>
        </footer>
      </article>
    </div>
    <HistoryPaging :page="page" :next="data?.next" @move="move" />
    <Modal v-if="dialog === 'guide'" :title="t('Connect a desktop', 'Połącz komputer')" @close="close"><DeviceGuide /></Modal>
    <Modal v-if="dialog === 'new'" wide :title="t('Create Open Link', 'Utwórz otwarty link')" @close="close">
      <form class="form-stack" @submit.prevent="create">
        <div class="field-row">
          <label class="field">{{ t('Link label', 'Nazwa linku') }}
            <input v-model.trim="form.label" maxlength="60" required :placeholder="t('Friday game night', 'Piątkowe gry')" autofocus />
          </label>
          <label class="field">{{ t('Desktop', 'Komputer') }}
            <select v-model="form.deviceId" required>
              <option v-if="devices.length !== 1 || !form.deviceId" value="" disabled>{{ t('Choose computer', 'Wybierz komputer') }}</option>
              <option v-for="d in devices" :key="d.id" :value="d.id">{{ d.label }} · {{ availability(d.availability) }}</option>
            </select>
          </label>
        </div>
        <template v-if="form.deviceId">
          <ApplyPreset v-model="form.permissions" :available="allowed" />
          <PermissionPicker v-model="form.permissions" :available="allowed" />
          <p v-if="allowed.length && readiness(form.deviceId) !== 'ready'" class="notice">
            {{ t('Guests can start interactions only when this computer is available and guest access is on.',
              'Goście mogą uruchamiać interakcje tylko wtedy, gdy komputer jest dostępny i dostęp gości jest włączony.') }}
          </p>
        </template>
        <LinkLifetime v-model:expires="form.expiresIn" v-model:uses="form.maxUses" />
        <div class="field-row">
          <label class="field">{{ t('PIN (optional)', 'PIN (opcjonalnie)') }}
            <input v-model="form.pin" type="password" inputmode="numeric" pattern="[0-9]{4,10}" minlength="4" maxlength="10" autocomplete="new-password" :placeholder="t('4–10 digits', '4–10 cyfr')" />
          </label>
        </div>
        <small v-if="form.maxUses === 1">{{ t('One guest can send one interaction.', 'Jeden gość może wysłać jedną interakcję.') }}</small>
        <div v-else class="field-row">
          <label class="field">{{ t('Guests at once', 'Liczba gości') }}<input v-model.number="form.maxGuests" required type="number" min="1" max="30" /></label>
          <label class="field">{{ t('Requests per minute', 'Prośby na minutę') }}<input v-model.number="form.maxRequests" required type="number" min="1" max="20" /></label>
          <label class="field">{{ t('Requests at once', 'Jednoczesne prośby') }}<input v-model.number="form.maxConcurrent" required type="number" min="1" max="3" /></label>
        </div>
        <small>{{ t('Creating this link lets anyone with it and any PIN you set start these interactions automatically on this computer. Each visit lasts up to 30 minutes.', 'Tworząc link, zezwalasz każdemu, kto ma link i ewentualny PIN, na automatyczne uruchamianie wybranych interakcji na tym komputerze. Sesja trwa do 30 minut.') }}</small>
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
        <CopyValue share :value="url" :label="t('Guest URL', 'Adres dla gościa')" />
        <button class="primary" :disabled="busy" @click="close">{{ t('Done', 'Gotowe') }}</button>
      </div>
    </Modal>
    <Modal v-if="dialog === 'move' && target" :title="t('Choose computer', 'Wybierz komputer')" @close="close">
      <form class="form-stack" @submit.prevent="moveLink">
        <strong>{{ target.label }}</strong>
        <ScopeSummary :permissions="target.permissions" />
        <p>{{ t('When the link is active, anyone with it and any required PIN can start these interactions automatically on the selected computer. Current visits will end. The URL, limits and expiry stay the same.',
          'Gdy link jest aktywny, każdy z linkiem i wymaganym PIN-em może automatycznie uruchamiać te interakcje na wybranym komputerze. Bieżące sesje gości się zakończą. Link, limity i data ważności pozostaną bez zmian.') }}</p>
        <label v-if="replacements.length" class="field">{{ t('New computer', 'Nowy komputer') }}
          <select v-model="replacement" required>
            <option value="" disabled>{{ t('Choose computer', 'Wybierz komputer') }}</option>
            <option v-for="d in replacements" :key="d.id" :value="d.id">{{ d.label }} · {{ availability(d.availability) }}</option>
          </select>
        </label>
        <p v-else class="notice">{{ t('Sign in on a computer and allow these types in Permissions first. You can also limit the link’s scope.',
          'Zaloguj się na komputerze i zezwól na te typy w Uprawnieniach. Możesz też ograniczyć zakres linku.') }}</p>
        <p v-if="error" class="error" role="alert">{{ error }}</p>
        <div class="modal-actions">
          <button type="button" class="ghost" :disabled="busy" @click="close">{{ t('Cancel', 'Anuluj') }}</button>
          <button class="primary" :disabled="busy || !replacements.some(d => d.id === replacement)">{{ t('Assign link', 'Przypisz link') }}</button>
        </div>
      </form>
    </Modal>
    <Modal v-if="dialog === 'revoke' && target" :title="t('Revoke link?', 'Cofnąć dostęp?')" @close="close">
      <div class="form-stack">
        <p><strong>{{ target.label }}</strong> · {{ t('All guests will lose access and current requests will stop. This cannot be undone.', 'Goście utracą dostęp, a trwające prośby zostaną zatrzymane. Tej operacji nie można cofnąć.') }}</p>
        <p v-if="error" class="error" role="alert">{{ error }}</p>
        <button class="danger-fill" :disabled="busy" @click="update(target, true)">{{ t('Revoke link', 'Cofnij dostęp') }}</button>
      </div>
    </Modal>
    <GuestHistory v-if="dialog === 'visits' && target" :key="target.id" :link="target" @close="close" @changed="reload" />
    <LinkPermissions v-if="editing" :key="editing.id" :link="editing" @close="close" @changed="close(); reload()" />
  </template>
</template>

<style scoped>
.link-history { margin:0 0 16px; scroll-margin-top:100px }
</style>
