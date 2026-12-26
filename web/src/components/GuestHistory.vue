<script setup lang="ts">
import { computed, nextTick, ref } from 'vue'
import { ArrowLeft, ChevronRight } from '@lucide/vue'
import { api, useClock, useTask } from '../api'
import { count, date, t } from '../localization'
import type { Activity, OpenLink, Visit } from '../models'
import { useResource } from '../resources'
import HistoryPage from './HistoryPage.vue'
import LoadState from './LoadState.vue'
import Modal from './Modal.vue'
import RequestList from './RequestList.vue'

const props = defineProps<{ link: OpenLink }>()
const emit = defineEmits<{ close: [], changed: [] }>()
const now = useClock()
const { busy, error, run } = useTask()
// A Stop or revocation invalidates any in-flight list, even if it has not returned yet.
const { data, failure, reload } = useResource<{ visits: Visit[] }>('/links/' + props.link.id + '/visits')
const selected = ref('')
const back = ref<HTMLButtonElement>()
const name = ref<HTMLElement>()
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
      <strong ref="name" tabindex="-1"><bdi>{{ link.label }}</bdi></strong>
      <p>{{ t('Ending one session stops its requests. Anyone with a reusable link can join again until you revoke it.',
        'Zakończenie sesji zatrzymuje jej prośby. Link wielorazowy pozwala wrócić, dopóki nie cofniesz dostępu.') }}</p>
    </div>
    <LoadState :loaded="!!data" :failure="failure" @retry="reload" />
    <p v-if="error" class="error" role="alert">{{ error }}</p>
    <button v-if="selected" ref="back" class="text-button visits-back" @click="showVisit('')">
      <ArrowLeft aria-hidden="true" />{{ t('All visits', 'Wszystkie wizyty') }}
    </button>
    <p v-if="data && !rows.length && !selected" class="empty">{{ t('No guest visits.', 'Brak odwiedzin.') }}</p>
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
    <!-- @vue-generic {Activity} -->
    <HistoryPage v-if="selected" :key="selected" v-slot="page" class="visit-requests" embedded
      :title="t('Requests', 'Prośby') + ' · #' + selected.slice(-6)"
      :path="'/activity/requests?filter=guests&visit=' + encodeURIComponent(selected)">
      <RequestList :items="page.items" @changed="changed(page.reload)" />
    </HistoryPage>
  </Modal>
</template>

<style scoped>
.visits-back { margin-top:14px }
.visit .text-button { align-self:flex-start; gap:4px; font-size:inherit }
.visit .text-button svg { width:15px; height:15px }
.visit-requests { margin-top:18px; border-top:1px solid var(--line); padding-top:18px }
</style>
