<script setup lang="ts">
import { computed, ref } from 'vue'
import { CircleX, Clock, Monitor, UserMinus } from '@lucide/vue'
import { api, useClock, useTask } from '../api'
import { date, duration, language, reasonLabel, statusLabel, t } from '../localization'
import { modules, isLive, showsDuration, type RequestHistory } from '../models'
import { useResource } from '../resources'
import InteractionIcon from './InteractionIcon.vue'
import LoadState from './LoadState.vue'
import Modal from './Modal.vue'
import RequestParty from './RequestParty.vue'
import RequestResult from './RequestResult.vue'

const props = defineProps<{ requestId: string }>()
const emit = defineEmits<{ close: [], changed: [] }>()
const { data, failure, reload } = useResource<RequestHistory>('/activity/' + props.requestId)
const { busy, error, run } = useTask()
const item = computed(() => data.value?.interaction)
const now = useClock()
const ended = ref(false)
const withdrawn = ref(false)
type Protection = 'none' | 'revoke_link' | 'block_sender'
const reported = ref<Protection>()
const category = ref('')
function report(protection: Protection) {
  const request = item.value
  if (!request || request.id !== props.requestId || request.direction !== 'incoming' || !category.value) return
  void run(async () => {
    await api('/requests/' + request.id + '/report', 'POST', { category: category.value, protection })
    reported.value = protection
    if (request.guestId) ended.value = true
    withdrawn.value = true
    emit('changed')
    await reload()
  })
}
const canEndVisit = computed(() => !ended.value && item.value?.direction === 'incoming' &&
  item.value.guestId && (data.value?.visitExpiresAt ?? 0) > now.value)
const when = (seconds: number) => new Date(seconds * 1000).toLocaleString(language.value, {
  day: 'numeric', month: 'short', hour: '2-digit', minute: '2-digit', second: '2-digit',
})

function withdraw(visit: boolean) {
  const request = item.value
  if (!request || request.id !== props.requestId || (visit ? !canEndVisit.value : !isLive(request))) return
  void run(async () => {
    if (visit) {
      await api('/guest-sessions/' + request.guestId, 'DELETE')
      ended.value = true
    } else await api('/requests/' + request.id + '/cancel', 'POST')
    withdrawn.value = true
    emit('changed')
    await reload()
  })
}
</script>

<template>
  <Modal :title="t('Request details', 'Szczegóły prośby')" @close="emit('close')">
    <LoadState :loaded="!!data" :failure="failure" @retry="reload" />
    <div v-if="data && item" class="form-stack">
      <div class="inline request-summary">
        <InteractionIcon :kind="item.kind" />
        <div class="stack">
          <h3>{{ modules[item.kind].title[language] }}</h3>
          <RequestParty :item="item" />
          <RequestResult :result="item.result" />
        </div>
      </div>
      <div class="meta-line">
        <span v-if="data.deviceLabel"><Monitor /><bdi>{{ data.deviceLabel }}</bdi></span>
        <span v-if="showsDuration({ kind: data.interaction.kind, duration: data.duration })"><Clock />{{ t('Requested duration', 'Planowany czas') }} · {{ duration(data.duration) }}</span>
        <span v-if="item.runId">{{ t('Flow step', 'Krok scenariusza') }} #{{ item.runId.slice(-6) }}</span>
      </div>
      <div class="stack">
        <h3>{{ t('Timeline', 'Przebieg') }}</h3>
        <ol class="request-timeline" aria-live="polite">
          <li v-for="step in data.timeline" :key="step.status">
            <strong>{{ step.status === 'requested' ? t('Request sent', 'Wysłano prośbę')
              : step.status === 'executing' ? t('Started', 'Rozpoczęto') : statusLabel(step.status) }}</strong>
            <time :datetime="new Date(step.occurredAt * 1000).toISOString()">{{ when(step.occurredAt) }}</time>
          </li>
        </ol>
        <p v-if="item.reason" class="notice">{{ reasonLabel(item.reason) }}</p>
      </div>
      <p v-if="error" class="error" role="alert">{{ error }}</p>
      <button v-if="isLive(item) && !withdrawn" class="danger" :disabled="busy" @click="withdraw(false)">
        <CircleX />{{ t('Cancel request', 'Anuluj prośbę') }}
      </button>
      <div v-if="canEndVisit && item.guestId && data.visitExpiresAt" class="stack visit-action">
        <strong>{{ t('Guest session', 'Sesja gościa') }} #{{ item.guestId.slice(-6) }}</strong>
        <small>{{ t('Expires', 'Wygasa') }} {{ date(data.visitExpiresAt) }}</small>
        <p class="small">{{ t('Ending this visit stops all its requests. A reusable link still allows new visits.',
          'Zakończenie tej wizyty anuluje wszystkie prośby z tej sesji. Link wielorazowy nadal pozwala na kolejne wizyty.') }}</p>
        <button class="outline" :disabled="busy" @click="withdraw(true)"><UserMinus />{{ t('End guest session', 'Zakończ sesję gościa') }}</button>
      </div>
      <p v-else-if="ended" class="notice" role="status">{{ t('Guest session ended.', 'Zakończono sesję gościa.') }}</p>
      <p v-if="reported" class="notice" role="status">{{ reported === 'revoke_link'
        ? t('Report saved. The link can no longer be used.', 'Zapisano zgłoszenie. Link już nie działa.')
        : reported === 'block_sender' ? t('Report saved. Sender blocked.', 'Zapisano zgłoszenie. Nadawca jest zablokowany.')
        : t('Report saved. No further access was blocked.', 'Zapisano zgłoszenie bez dodatkowych blokad.') }}</p>
      <details v-else-if="item.direction === 'incoming'">
        <summary>{{ t('Report abuse', 'Zgłoś nadużycie') }}</summary>
        <div class="form-stack">
          <label class="field">{{ t('Reason for reporting', 'Powód zgłoszenia') }}
            <select v-model="category" required>
              <option value="" disabled>{{ t('Choose a reason', 'Wybierz powód') }}</option>
              <option value="spam">Spam</option>
              <option value="harassment">{{ t('Harassment', 'Nękanie') }}</option>
              <option value="unsafe">{{ t('Unsafe content', 'Niebezpieczne treści') }}</option>
              <option value="other">{{ t('Other', 'Inny powód') }}</option>
            </select>
          </label>
          <small>{{ t('The report saves the reason and references for review without copying content. It stops this interaction and its visit or flow.',
            'Zapiszemy powód i identyfikatory do sprawdzenia bez kopiowania treści. Zatrzymamy interakcję oraz powiązaną wizytę lub scenariusz.') }}</small>
          <p v-if="item.guestId" class="warning">{{ t('A report alone does not prevent another visit. Revoking this link permanently ends access for everyone using it.',
            'Samo zgłoszenie nie zapobiega kolejnej wizycie. Cofnięcie linku na stałe odbierze dostęp wszystkim osobom, które z niego korzystają.') }}</p>
          <p v-else class="warning">{{ t('A report alone does not prevent new requests. Blocking ends your friendship and shared permissions. It cannot stop anonymous visits.',
            'Samo zgłoszenie nie zapobiega kolejnym prośbom. Blokada usuwa znajomość i wzajemne uprawnienia. Nie powstrzyma anonimowych wizyt.') }}</p>
          <button type="button" class="danger" :disabled="busy || !category" @click="report(item.guestId ? 'revoke_link' : 'block_sender')">
            {{ item.guestId ? t('Report and revoke link', 'Zgłoś i cofnij link') : t('Report and block sender', 'Zgłoś i zablokuj nadawcę') }}
          </button>
          <button type="button" class="outline" :disabled="busy || !category" @click="report('none')">{{ t('Report only', 'Tylko zgłoś') }}</button>
        </div>
      </details>
      <small>{{ t('This history omits message text and request settings.',
        'Treść wiadomości i ustawienia prośby nie są wyświetlane w historii.') }}</small>
    </div>
  </Modal>
</template>

<style scoped>
.request-summary small { display:flex; gap:5px; align-items:center }
.request-summary small svg { width:16px; height:16px; flex:none }
.request-summary .stack { gap:3px; flex:1 }
.meta-line span { max-width:100% }
bdi { overflow-wrap:anywhere }
.request-timeline { margin:2px 0; padding:0; list-style:none }
.request-timeline li { position:relative; padding:8px 0 8px 24px; display:flex; flex-wrap:wrap; gap:4px 12px; align-items:baseline; justify-content:space-between; font-size:14px }
.request-timeline li::before { content:""; position:absolute; left:4px; top:15px; bottom:0; width:2px; background:var(--line) }
.request-timeline li:not(:first-child)::before { top:0 }
.request-timeline li:last-child::before { bottom:calc(100% - 17px) }
.request-timeline li::after { content:""; position:absolute; left:0; top:13px; width:10px; height:10px; border-radius:50%; background:var(--surface); border:2px solid var(--accent); box-sizing:border-box }
.request-timeline li:last-child::after { background:var(--accent); box-shadow:0 0 0 4px var(--tint) }
.request-timeline time { color:var(--muted); font-size:13px; font-variant-numeric:tabular-nums }
.visit-action { padding-top:16px; border-top:1px solid var(--line) }
</style>
