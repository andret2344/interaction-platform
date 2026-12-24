<script setup lang="ts">
import { ArrowDownLeft, ArrowUpRight, CircleX } from '@lucide/vue'
import { api, useTask } from '../api'
import { date, language, statusLabel, t } from '../localization'
import { modules, isLive, type Activity, type RequestSummary } from '../models'
import InteractionIcon from './InteractionIcon.vue'

const props = defineProps<{ items: (Activity | RequestSummary)[], guest?: string }>()
const emit = defineEmits<{ changed: [] }>()
const { busy, error, run } = useTask()
function cancel(id: string) {
  void run(async () => {
    await api('/requests/' + id + '/cancel', 'POST', {}, props.guest)
    emit('changed')
  })
}
</script>

<template>
  <p v-if="error" class="error" role="alert">{{ error }}</p>
  <ul v-if="items.length" class="item-list">
    <li v-for="item in items" :key="item.id" class="record">
      <InteractionIcon :kind="item.kind" />
      <div class="record-title">
        <strong><template v-if="item.randomized">{{ modules.random.title[language] }} · </template>{{ modules[item.kind]?.title[language] }}</strong>
        <small v-if="'direction' in item && item.direction === 'incoming'">
          <ArrowDownLeft />{{ t('From', 'Od') }} {{ item.linkId ? t('guest via ', 'gościa przez ') : '' }}{{ item.peer }}
        </small>
        <small v-else-if="'direction' in item"><ArrowUpRight />{{ t('To','Do') }} {{ item.peer }}</small>
        <small v-else>{{ date(item.createdAt) }}</small>
        <small v-if="'runId' in item && item.runId">{{ t('Flow step','Krok scenariusza') }} #{{ item.runId.slice(-6) }}</small>
        <small v-if="item.result?.index !== undefined">{{ t('Option','Opcja') }} {{ item.result.index + 1 }}
          {{ item.result.correct === undefined ? '' : item.result.correct ? t('· Correct', '· Dobrze') : t('· Incorrect', '· Źle') }}</small>
        <small v-if="item.result?.count">{{ t('Clicks', 'Kliknięcia') }} · {{ item.result.count }}</small>
        <small v-if="item.result?.awarded">+{{ item.result.awarded }} {{ t('points','pkt') }}</small>
      </div>
      <span class="badge" :class="{ ok: item.status === 'completed', active: isLive(item) }">{{ statusLabel(item.status) }}</span>
      <small v-if="'direction' in item" class="record-time">{{ date(item.createdAt) }}</small>
      <button v-if="isLive(item)" class="icon danger" :aria-label="t('Cancel request', 'Anuluj prośbę')" :title="t('Cancel request', 'Anuluj prośbę')" :disabled="busy" @click="cancel(item.id)"><CircleX /></button>
    </li>
  </ul>
  <div v-else class="empty">{{ t('No requests yet. New activity will appear here.', 'Nie ma jeszcze próśb. Nowa aktywność pojawi się tutaj.') }}</div>
</template>
