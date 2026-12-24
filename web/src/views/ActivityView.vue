<script setup lang="ts">
import { computed, ref } from 'vue'
import { ShieldCheck } from '@lucide/vue'
import { date, t } from '../localization'
import type { History } from '../models'
import { useResource } from '../resources'
import LoadState from '../components/LoadState.vue'
import RequestList from '../components/RequestList.vue'

const { data, failure, reload } = useResource<History>('/activity')
const tab = ref('all')
const tabs = computed(() => ({
  all: t('All requests', 'Wszystkie prośby'), incoming: t('Incoming', 'Otrzymane'), outgoing: t('Outgoing', 'Wysłane'),
  audit: t('Security log', 'Dziennik zabezpieczeń'),
}))
const items = computed(() => data.value?.interactions.filter(r => tab.value === 'all' || r.direction === tab.value) ?? [])
const events = computed<Record<string,string>>(() => ({
  reward_saved: t('Reward saved', 'Zapisano nagrodę'), reward_deleted: t('Reward deleted','Usunięto nagrodę'),
  reward_claimed: t('Reward claimed','Odebrano nagrodę'), manual_points: t('Points added','Dodano punkty'),
  flow_saved: t('Flow saved', 'Zapisano scenariusz'), flow_deleted: t('Flow deleted','Usunięto scenariusz'),
  flow_started: t('Flow started','Uruchomiono scenariusz'), flow_stopped: t('Flow stopped','Zatrzymano scenariusz'),
  registered: t('Account created', 'Utworzono konto'), signed_in: t('Signed in', 'Zalogowano'),
  rewards_enabled: t('Rewards enabled', 'Włączono nagrody'), rewards_disabled: t('Rewards disabled', 'Wyłączono nagrody'),
  password_changed: t('Password changed', 'Zmieniono hasło'), session_limit: t('Oldest browser sessions ended', 'Zakończono najstarsze sesje przeglądarki'),
  session_revoked: t('Session ended', 'Zakończono sesję'), profile_updated: t('Profile updated', 'Zaktualizowano profil'),
  guest_left: t('Guest left', 'Gość opuścił sesję'), guest_removed: t('Guest session ended', 'Zamknięto sesję gościa'),
  link_narrowed: t('Link permissions reduced', 'Ograniczono uprawnienia linku'),
  permission_narrowed: t('Friend permissions reduced', 'Ograniczono uprawnienia znajomego'),
  device_enrolled: t('Desktop connected', 'Połączono komputer'), device_updated: t('Desktop updated', 'Zmieniono ustawienia komputera'),
  device_revoked: t('Desktop removed', 'Usunięto komputer'), link_created: t('Open Link created', 'Utworzono link'),
  link_revoked: t('Open Link revoked', 'Cofnięto dostęp do linku'), link_enabled: t('Open Link enabled', 'Włączono link'),
  link_disabled: t('Open Link disabled', 'Wyłączono link'), guest_joined: t('Guest joined', 'Gość dołączył'),
  pause: t('Interactions paused', 'Wstrzymano interakcje'), resume: t('Interactions resumed', 'Wznowiono interakcje'),
  emergency_stop: t('Emergency stop', 'Zatrzymano wszystko'), suspend_links: t('Open Links suspended', 'Wstrzymano linki'),
  enable_links: t('Open Links enabled', 'Włączono linki'),
  invitation_sent: t('Invitation sent', 'Wysłano zaproszenie'), invitation_received: t('Invitation received', 'Otrzymano zaproszenie'),
  invitation_accepted: t('Invitation accepted', 'Przyjęto zaproszenie'), connection_ended: t('Connection ended', 'Zakończono znajomość'),
  permission_received: t('Permission received', 'Otrzymano uprawnienia'), permission_given: t('Permission given', 'Udzielono uprawnień'),
  permission_revoked: t('Permission revoked', 'Cofnięto uprawnienia'), blocked: t('User blocked', 'Zablokowano użytkownika'),
  unblocked: t('User unblocked', 'Odblokowano użytkownika'), group_saved: t('Group saved', 'Zapisano grupę'),
  group_deleted: t('Group deleted', 'Usunięto grupę'), group_sent: t('Group requests sent', 'Wysłano prośby do grupy'),
}))
</script>
<template>
  <div class="page-stack">
    <div class="stack">
      <h1>{{ t('Your activity', 'Twoja aktywność') }}</h1>
      <p>{{ t('Up to 100 recent entries. Message content clears when a request ends.', 'Do 100 ostatnich wpisów. Treść wiadomości jest usuwana po zakończeniu prośby.') }}</p>
    </div>
    <div class="segments">
      <button v-for="(label,key) in tabs" :key="key" :aria-pressed="tab === key" @click="tab = key">{{ label }}</button>
    </div>
    <LoadState :loaded="!!data" :failure="failure" @retry="reload" />
    <section v-if="data" class="panel">
      <h2>{{ tabs[tab as keyof typeof tabs] }}</h2>
      <RequestList v-if="tab !== 'audit'" :items="items" @changed="reload" />
      <ul v-else class="item-list">
        <li v-for="(event,index) in data.audit" :key="index" class="record">
          <span class="tile-icon mint"><ShieldCheck /></span>
          <div class="record-title">
            <strong>{{ events[event.event] ?? event.event.replaceAll('_', ' ') }}</strong>
            <small v-if="event.subjectId">#{{ event.subjectId.slice(-6) }}
              {{ event.context.session ? ' · ' + t('Session', 'Sesja') + ' #' + event.context.session.slice(-6) : '' }}</small>
          </div>
          <small>{{ date(event.occurredAt, true) }}</small>
        </li>
      </ul>
    </section>
  </div>
</template>
