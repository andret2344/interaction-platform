<script setup lang="ts">
import { ref, useId } from 'vue'
import { ChevronRight, CircleX } from '@lucide/vue'
import { api, useTask } from '../api'
import { date, language, statusLabel, t } from '../localization'
import { modules, isLive, type Activity, type RequestSummary } from '../models'
import InteractionIcon from './InteractionIcon.vue'
import RequestDetails from './RequestDetails.vue'
import RequestParty from './RequestParty.vue'
import RequestResult from './RequestResult.vue'

const props = defineProps<{ items: (Activity | RequestSummary)[], guest?: string, empty?: string }>()
const emit = defineEmits<{ changed: [] }>()
const { busy, error, run } = useTask()
const list = useId()
const selected = ref('')
const name = (item: RequestSummary) => (item.randomized ? modules.random.title[language.value] + ' · ' : '') +
  modules[item.kind]?.title[language.value]
function cancel(id: string) {
  void run(async () => {
    await api('/requests/' + id + '/cancel', 'POST', {}, props.guest)
    emit('changed')
  })
}
</script>

<template>
  <p v-if="error" class="error" role="alert">{{ error }}</p>
  <ul v-if="items.length" class="item-list request-list">
    <li v-for="(item, i) in items" :key="item.id" class="record" :class="{ 'member-row': !guest && 'direction' in item }">
      <InteractionIcon :kind="item.kind" />
      <div :id="list + '-request-' + i" class="record-title">
        <template v-if="!guest && 'direction' in item">
          <button class="text-button request-name" aria-haspopup="dialog"
            :aria-label="t('Request details', 'Szczegóły prośby') + ' · ' + name(item)"
            :aria-describedby="list + '-party-' + i + ' ' + list + '-status-' + i"
            @click="selected = item.id">{{ name(item) }}<ChevronRight aria-hidden="true" /></button>
          <RequestParty :id="list + '-party-' + i" :item="item" />
        </template>
        <template v-else>
          <strong>{{ name(item) }}</strong>
          <small>{{ date(item.createdAt) }}</small>
        </template>
        <small v-if="'runId' in item && item.runId">{{ t('Flow step','Krok scenariusza') }} #{{ item.runId.slice(-6) }}</small>
        <RequestResult :result="item.result" />
      </div>
      <div class="request-state">
        <span class="badge" role="status" :aria-label="modules[item.kind]?.title[language]"
          :class="{ ok: item.status === 'completed', active: isLive(item) }">
          <span :id="list + '-status-' + i">{{ statusLabel(item.status) }}</span>
        </span>
        <small v-if="'direction' in item" class="record-time">{{ date(item.createdAt) }}</small>
      </div>
      <button v-if="isLive(item)" class="icon danger" :aria-describedby="list + '-request-' + i + ' ' + list + '-status-' + i"
        :aria-label="t('Cancel request', 'Anuluj prośbę')" :title="t('Cancel request', 'Anuluj prośbę')" :disabled="busy" @click="cancel(item.id)"><CircleX /></button>
    </li>
  </ul>
  <div v-else class="empty">{{ empty ?? t('No requests yet. New activity will appear here.', 'Nie ma jeszcze próśb. Nowa aktywność pojawi się tutaj.') }}</div>
  <RequestDetails v-if="selected && !guest" :key="selected" :request-id="selected" @close="selected = ''" @changed="emit('changed')" />
</template>

<style scoped>
.request-list { container-type:inline-size }
.request-state { display:contents }
.member-row { display:grid; grid-template-columns:36px minmax(0,1fr) 145px 127px 36px }
.member-row .badge { justify-self:end }
.member-row .record-title { min-width:0 }
.request-name { align-self:flex-start; text-align:left; font-size:inherit; line-height:1.35; gap:3px; justify-content:flex-start }
.request-name svg { width:15px; height:15px; flex:none }
@container (max-width:620px) {
  .member-row { grid-template-columns:32px minmax(0,1fr) auto; gap:9px; align-items:start }
  .member-row .module-icon { width:32px; height:32px }
  .member-row .icon { grid-column:3; grid-row:1; min-height:40px; min-width:40px }
  .member-row .request-state { grid-column:2/-1; display:flex; flex-wrap:wrap; gap:5px 10px; align-items:center }
  .member-row .record-time { padding-left:0; width:auto }
  .member-row .badge { max-width:100% }
}
</style>
