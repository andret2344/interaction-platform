<script setup lang="ts">
import { computed, nextTick, ref } from 'vue'
import { ArrowLeft, ChevronRight } from '@lucide/vue'
import { api, useClock, useTask } from '../api'
import { count, date, t } from '../localization'
import type { Activity, OpenLink, Visit } from '../models'
import { usePages } from '../resources'
import HistoryPage from './HistoryPage.vue'
import HistoryPaging from './HistoryPaging.vue'
import LoadState from './LoadState.vue'
import Modal from './Modal.vue'
import RequestList from './RequestList.vue'

const props = defineProps<{ link: OpenLink }>()
const emit = defineEmits<{ close: [], changed: [] }>()
const now = useClock()
const { busy, error, run } = useTask()
// A Stop or revocation invalidates any in-flight list, even if it has not returned yet.
const { data, failure, reload, heading: name, page, move } =
  usePages<{ visits: Visit[] }>('/links/' + props.link.id + '/visits?view=all')
const selected = ref('')
const back = ref<HTMLButtonElement>()
const rows = computed(() => data.value?.visits.filter(row => !selected.value || row.id === selected.value) ?? [])
async function showVisit(id: string) {
  const previous = selected.value
  selected.value = id
  await nextTick()
  if (id) back.value?.focus()
  else (document.getElementById('requests-' + previous) ?? name.value)?.focus()
}

async function changed(requests?: () => Promise<void>) {
  emit('changed')
  await Promise.all([reload(), requests?.()])
}

function remove(visit: Visit) {
  void run(async () => {
    await api('/guest-sessions/' + visit.id, 'DELETE')
    await changed()
  })
}
</script>

<template>
  <Modal :title="t('Guest history', 'Historia gości')" @close="emit('close')">
    <div class="stack">
      <strong ref="name" tabindex="-1" class="visit-heading">
        <bdi>{{ link.label }}</bdi><template v-if="page > 1 && !selected"> · {{ t('Page', 'Strona') }} {{ page }}</template>
      </strong>
      <p>{{ t('Ending one session stops its requests. Anyone with a reusable link can join again until you revoke it.',
        'Zakończenie sesji zatrzymuje jej prośby. Link wielorazowy pozwala wrócić, dopóki nie cofniesz dostępu.') }}</p>
      <p v-if="!selected && (page > 1 || data?.next)" class="small">
        {{ t('Active sessions stay at the top of every page.', 'Aktywne sesje są widoczne na początku każdej strony.') }}
      </p>
    </div>
    <LoadState :loaded="!!data" :failure="failure" @retry="reload" />
    <p v-if="error" class="error" role="alert">{{ error }}</p>
    <button v-if="selected" ref="back" class="text-button visits-back" @click="showVisit('')">
      <ArrowLeft aria-hidden="true" />{{ t('All visits', 'Wszystkie wizyty') }}
    </button>
    <p v-if="data && !rows.length && !selected" class="empty">{{ page > 1
      ? t('No older visits remain.', 'Nie ma już starszych wizyt.') : t('No guest visits.', 'Brak odwiedzin.') }}</p>
    <ul v-else-if="rows.length" class="item-list">
      <li v-for="visit in rows" :key="visit.id" class="record visit">
        <div class="record-title">
          <strong :id="'visit-' + visit.id">#{{ visit.id.slice(-6) }}</strong>
          <small>{{ date(visit.createdAt) }}</small>
          <button v-if="visit.requestCount && !selected" :id="'requests-' + visit.id" class="text-button"
            :aria-describedby="'visit-' + visit.id" @click="showVisit(visit.id)">
            {{ count(visit.requestCount, 'request') }} <ChevronRight aria-hidden="true" />
          </button>
          <small v-else>{{ count(visit.requestCount, 'request') }}</small>
        </div>
        <span v-if="visit.revokedAt || visit.expiresAt <= now" class="badge">{{ t('Ended','Zakończono') }}</span>
        <button v-else class="danger compact" :aria-describedby="'visit-' + visit.id" :disabled="busy" @click="remove(visit)">{{ t('End session', 'Zakończ sesję') }}</button>
      </li>
    </ul>
    <HistoryPaging v-if="!selected" :page="page" :next="data?.next" @move="move" />
    <!-- @vue-generic {Activity} -->
    <HistoryPage v-if="selected" :key="selected" v-slot="requests" class="visit-requests" embedded
      :title="t('Requests', 'Prośby') + ' · #' + selected.slice(-6)"
      :path="'/activity/requests?filter=guests&visit=' + encodeURIComponent(selected)">
      <RequestList :items="requests.items" @changed="changed(requests.reload)" />
    </HistoryPage>
  </Modal>
</template>

<style scoped>
.visits-back { margin-top:14px }
.visit-heading { scroll-margin-top:80px }
.visit .text-button { align-self:flex-start; gap:4px; font-size:inherit }
.visit .text-button svg { width:15px; height:15px }
.visit-requests { margin-top:18px; border-top:1px solid var(--line); padding-top:18px }
</style>
