<script setup lang="ts">
import { api, useClock, useTask } from '../api'
import { count, date, t } from '../localization'
import type { OpenLink, Visit } from '../models'
import { useResource } from '../resources'
import LoadState from './LoadState.vue'
import Modal from './Modal.vue'

const props = defineProps<{ link: OpenLink }>()
const emit = defineEmits<{ close: [], changed: [] }>()
const now = useClock()
const { busy, error, run } = useTask()
// A Stop or revocation invalidates any in-flight list, even if it has not returned yet.
const { data, failure, reload } = useResource<{ visits: Visit[] }>('/links/' + props.link.id + '/visits')

function remove(visit: Visit) {
  void run(async () => {
    await api('/guest-sessions/' + visit.id, 'DELETE')
    emit('changed')
    await reload()
  })
}
</script>

<template>
  <Modal :title="t('Guest history', 'Historia gości')" @close="emit('close')">
    <div class="stack">
      <strong>{{ link.label }}</strong>
      <p>{{ t('Ending one session stops its requests. Anyone with a reusable link can join again until you revoke it.',
        'Zakończenie sesji zatrzymuje jej prośby. Link wielorazowy pozwala wrócić, dopóki nie cofniesz dostępu.') }}</p>
    </div>
    <LoadState :loaded="!!data" :failure="failure" @retry="reload" />
    <p v-if="error" class="error" role="alert">{{ error }}</p>
    <p v-if="data && !data.visits.length" class="empty">{{ t('No guest visits.', 'Brak odwiedzin.') }}</p>
    <ul v-else-if="data" class="item-list">
      <li v-for="visit in data.visits" :key="visit.id" class="record">
        <div :id="'visit-' + visit.id" class="record-title"><strong>#{{ visit.id.slice(-6) }}</strong><small>{{ date(visit.createdAt) }}</small></div>
        <small>{{ count(visit.requestCount, 'request') }}</small>
        <span v-if="visit.revokedAt || visit.expiresAt <= now" class="badge">{{ t('Ended','Zakończono') }}</span>
        <button v-else class="danger compact" :aria-describedby="'visit-' + visit.id" :disabled="busy" @click="remove(visit)">{{ t('End session', 'Zakończ sesję') }}</button>
      </li>
    </ul>
  </Modal>
</template>
