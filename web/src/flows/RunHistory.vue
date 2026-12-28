<script setup lang="ts">
import { computed, ref, shallowRef, watch } from 'vue'
import { ArrowDownLeft, ArrowUpRight, ListTree, Square } from '@lucide/vue'
import { api, useTask, useClock, message } from '../api'
import { count, t, date } from '../localization'
import { notify, revision } from '../state'
import { useResource } from '../resources'
import type { Run, RunDetails } from './graph'
import LoadState from '../components/LoadState.vue'
import Modal from '../components/Modal.vue'

const props = defineProps<{ activeOnly?: boolean }>()
const { data, failure, reload } = useResource<{ runs: Run[] }>('/flow-runs')
const now = useClock()
const { busy, error, run } = useTask()
const list = computed(() => data.value?.runs.filter(item => !props.activeOnly || item.status === 'running') ?? [])
const detailId = ref('')
const details = shallowRef<RunDetails>()
const detailError = ref('')
watch([detailId,revision], async ([id], _old, cleanup) => {
  let wanted = true
  cleanup(() => { wanted = false })
  detailError.value = ''
  if (id !== details.value?.id) details.value = undefined
  if (!id) return
  try {
    const next = await api<RunDetails>('/flow-runs/' + id)
    if (wanted) details.value = next
  } catch (e) { if (wanted) detailError.value = message(e) }
})
const statusLabel = (item: Run) => ({
  running: item.waiting ? t('Awaiting completion','Czeka na ukończenie') : item.armed ?
    t('Waiting for a new task', 'Czeka na nowe zadanie') : item.wakeAt > now.value ? t('Waiting','Czeka') + ' ' + (item.wakeAt - now.value) + ' s' : t('Running', 'W toku'),
  cancelled: t('Stopped','Zatrzymano'), completed: t('Completed','Ukończono'),
  expired: t('Expired','Wygasł'), failed: t('Failed','Niepowodzenie'),
})[item.status]
const label = (item: Run) => item.label ?? t('Flow from @','Scenariusz od @') + item.peer
const terms = computed<Record<string,string>>(() => ({
  started: t('Started', 'Uruchomiono'), armed: t('Waiting for a new task', 'Czeka na nowe zadanie'),
  task_completed: t('Task completed', 'Zadanie wykonane'), requested: t('Sent to desktop', 'Wysłano na komputer'),
  action_completed: t('Interaction completed', 'Interakcja ukończona'), yes: t('Yes branch','Gałąź Tak'), no: t('No branch','Gałąź Nie'),
  delay: t('Delay','Opóźnienie'), random_delay: t('Random delay','Losowe opóźnienie'), completed: t('Completed','Ukończono'),
  rejected: t('Delivery blocked', 'Odrzucono prośbę'), cancelled: t('Request cancelled', 'Anulowano prośbę'),
  withdrawn: t('Stopped by a participant','Uczestnik zatrzymał scenariusz'), permission_denied: t('Access denied','Odmowa dostępu'),
  session_revoked: t('The sender’s session ended', 'Sesja nadawcy się zakończyła'),
  permission_revoked: t('Permission revoked','Cofnięto uprawnienia'), permission_expired: t('Permission expired','Uprawnienia wygasły'),
  connection_ended: t('Connection ended','Koniec znajomości'), rewards_disabled: t('Rewards disabled','Wyłączono nagrody'),
  disconnected: t('Desktop disconnected','Rozłączono komputer'), reconnected: t('Desktop reconnected','Komputer połączony ponownie'),
  paused: t('Paused','Wstrzymano'), pause: t('Paused','Wstrzymano'), emergency_stop: t('Emergency stop','Zatrzymano wszystko'),
  expired: t('Time expired','Upłynął czas'), deadline: t('Time expired','Upłynął czas'), device_updated: t('Desktop settings changed','Zmieniono ustawienia komputera'),
  busy: t('Receiver busy','Odbiorca jest zajęty'), rate_limited: t('Rate limit reached','Osiągnięto limit próśb'),
  device_unavailable: t('Desktop unavailable','Komputer niedostępny'),
}))
function stop(item: Run) {
  void run(async () => {
    await api('/flow-runs/' + item.id + '/stop','POST')
    detailId.value = ''
    await reload()
    notify(t('Flow stopped.', 'Scenariusz zatrzymany.'))
  })
}
</script>
<template>
  <section class="panel">
    <h2>{{ activeOnly ? t('Active flows','Aktywne scenariusze') : t('Run history','Historia uruchomień') }}</h2>
    <LoadState :loaded="!!data" :failure="failure" @retry="reload" />
    <p v-if="!detailId && error" class="error" role="alert">{{ error }}</p>
    <p v-if="data && !list.length" class="empty">{{ activeOnly ? t('No flows in progress.', 'Brak aktywnych scenariuszy.') : t('No runs yet. Incoming and outgoing runs appear here.', 'Brak uruchomień. Tutaj zobaczysz scenariusze przychodzące i wychodzące.') }}</p>
    <ul v-else class="item-list">
      <li v-for="item in list" :key="item.id" class="record">
        <span class="tile-icon"><ArrowDownLeft v-if="item.direction === 'incoming'" /><ArrowUpRight v-else /></span>
        <div class="record-title">
          <strong>{{ label(item) }}</strong>
          <small v-if="item.direction === 'outgoing'">{{ t('To @', 'Do @') }}{{ item.peer }}</small>
          <small>#{{ item.id.slice(-6) }} · {{ date(item.createdAt) }}</small>
        </div>
        <span class="badge" :class="{ active:item.status === 'running', ok:item.status === 'completed' }">{{ statusLabel(item) }}</span>
        <div class="actions">
          <button v-if="item.status === 'running'" class="danger compact" :disabled="busy" @click="stop(item)"><Square />{{ t('Stop flow', 'Zatrzymaj scenariusz') }}</button>
          <button class="outline compact" @click="detailId = item.id; error = ''"><ListTree />{{ t('Details','Szczegóły') }}</button>
        </div>
      </li>
    </ul>
    <Modal v-if="detailId" :title="t('Run details', 'Szczegóły przebiegu')" @close="detailId = ''">
      <p v-if="detailError || error" role="alert" class="error">{{ detailError || error }}</p>
      <div v-if="details" class="form-stack">
        <div class="stack">
          <h3>{{ label(details) }}</h3>
          <small>{{ statusLabel(details) }} · {{ count(details.steps, 'step') }}</small>
          <small v-if="details.status === 'running'">{{ t('Ends by', 'Zakończy się do') }} {{ date(details.expiresAt, true) }}</small>
          <small v-if="details.reason">{{ terms[details.reason] ?? t('Execution ended for safety.','Zakończono ze względów bezpieczeństwa.') }}</small>
        </div>
        <button v-if="details.status === 'running'" class="danger" :disabled="busy" @click="stop(details)">{{ t('Stop flow','Zatrzymaj scenariusz') }}</button>
        <ol class="item-list timeline">
          <li v-for="(event,i) in details.events" :key="i" class="record">
            <span class="avatar">{{ i+1 }}</span>
            <div class="record-title"><strong>{{ terms[event.event] }} {{ event.seconds ? '· ' + event.seconds + ' s' : '' }}</strong>
              <small v-if="event.nodeId">{{ event.nodeId }}</small>
            </div>
            <small>{{ new Date(event.occurredAt * 1000).toLocaleTimeString() }}</small>
          </li>
        </ol>
      </div>
      <p v-else-if="!detailError" class="empty" role="status">{{ t('Loading…', 'Wczytywanie…') }}</p>
    </Modal>
  </section>
</template>
<style scoped>
.timeline { margin:0 }
.timeline .record { padding:10px 0 }
.timeline .avatar { width:27px; height:27px; font-size:12px }
.record button svg { width:15px; height:15px }
@media (max-width:650px) { .record .actions { width:100%; padding-left:50px } }
</style>
