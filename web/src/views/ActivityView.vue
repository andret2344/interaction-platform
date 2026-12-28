<script setup lang="ts">
import { computed, ref } from 'vue'
import { ShieldCheck } from '@lucide/vue'
import { date, language, t } from '../localization'
import { eventLabel } from '../activity'
import type { Activity, Audit } from '../models'
import HistoryPage from '../components/HistoryPage.vue'
import RequestList from '../components/RequestList.vue'

const tabs = computed(() => ({
  all: t('All requests', 'Wszystkie prośby'), incoming: t('Incoming', 'Otrzymane'), outgoing: t('Outgoing', 'Wysłane'),
  guests: t('From guests', 'Od gości'),
  audit: t('Security log', 'Dziennik zabezpieczeń'),
}))
const tab = ref<keyof typeof tabs.value>('all')
</script>
<template>
  <div class="page-stack">
    <div class="stack">
      <h1>{{ t('Your activity', 'Twoja aktywność') }}</h1>
      <p>{{ t('Request history lasts up to 30 days and security records up to 90 days. Message text clears when a request ends.',
        'Historia próśb jest dostępna do 30 dni, a wpisy w dzienniku zabezpieczeń do 90 dni. Treść wiadomości znika po zakończeniu prośby.') }}</p>
    </div>
    <div class="segments" role="group" :aria-label="t('Activity filters', 'Filtry aktywności')">
      <button v-for="(label,key) in tabs" :key="key" :aria-pressed="tab === key" @click="tab = key">{{ label }}</button>
    </div>
    <!-- @vue-generic {Activity} -->
    <HistoryPage v-if="tab !== 'audit'" :key="tab" v-slot="{ items, reload }"
      :path="'/activity/requests?filter=' + tab" :title="tabs[tab]">
      <RequestList :items="items" @changed="reload" />
    </HistoryPage>
    <!-- @vue-generic {Audit} -->
    <HistoryPage v-else v-slot="{ items }" path="/activity/security" :title="tabs.audit">
      <p v-if="!items.length" class="empty">{{ t('No security events yet.', 'Nie ma jeszcze zdarzeń w dzienniku.') }}</p>
      <ul v-else class="item-list">
        <li v-for="(event,index) in items" :key="index" class="record security-entry">
          <span class="tile-icon mint"><ShieldCheck /></span>
          <div class="record-title">
            <strong>{{ eventLabel(event.event, language) }}</strong>
            <small v-if="event.subjectId">#{{ event.subjectId.slice(-6) }}
              {{ typeof event.context.session === 'string' ? ' · ' + t('Session', 'Sesja') + ' #' + event.context.session.slice(-6) : '' }}</small>
          </div>
          <small class="record-time">{{ date(event.occurredAt, true) }}</small>
        </li>
      </ul>
    </HistoryPage>
  </div>
</template>

<style scoped>
@media (max-width:620px) {
  .security-entry { display:grid; grid-template-columns:36px minmax(0,1fr); gap:4px 10px }
  .security-entry .tile-icon { width:36px; height:36px; border-radius:12px; align-self:start; grid-row:1/3 }
  .security-entry .record-time { padding-left:0 }
}
</style>
