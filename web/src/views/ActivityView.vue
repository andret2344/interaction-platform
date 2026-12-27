<script setup lang="ts">
import { computed, ref } from 'vue'
import { ShieldCheck } from '@lucide/vue'
import { date, t } from '../localization'
import type { Activity, Audit } from '../models'
import HistoryPage from '../components/HistoryPage.vue'
import RequestList from '../components/RequestList.vue'

const tabs = computed(() => ({
  all: t('All requests', 'Wszystkie prośby'), incoming: t('Incoming', 'Otrzymane'), outgoing: t('Outgoing', 'Wysłane'),
  guests: t('From guests', 'Od gości'),
  audit: t('Security log', 'Dziennik zabezpieczeń'),
}))
const tab = ref<keyof typeof tabs.value>('all')
const events = computed<Record<string,string>>(() => ({
  service_restored: t('Service restored from backup. Access withdrawn.', 'Przywrócono kopię zapasową i cofnięto dostęp.'),
  reward_saved: t('Reward saved', 'Zapisano nagrodę'), reward_deleted: t('Reward deleted','Usunięto nagrodę'),
  reward_claimed: t('Reward claimed','Odebrano nagrodę'), manual_points: t('Points added','Dodano punkty'),
  flow_saved: t('Flow saved', 'Zapisano scenariusz'), flow_deleted: t('Flow deleted','Usunięto scenariusz'),
  flow_started: t('Flow started','Uruchomiono scenariusz'), flow_stopped: t('Flow stopped','Zatrzymano scenariusz'),
  registered: t('Account created', 'Utworzono konto'), signed_in: t('Signed in', 'Zalogowano'),
  email_verified: t('Recovery email verified', 'Potwierdzono adres do odzyskiwania konta'),
  signed_out_all: t('Signed out everywhere', 'Wylogowano ze wszystkich urządzeń'),
  recovery_requested: t('Password recovery requested', 'Poproszono o odzyskanie hasła'),
  verification_requested: t('Email verification requested', 'Poproszono o potwierdzenie adresu'),
  password_reset: t('Password reset', 'Zresetowano hasło'),
  rewards_enabled: t('Rewards enabled', 'Włączono nagrody'), rewards_disabled: t('Rewards disabled', 'Wyłączono nagrody'),
  password_changed: t('Password changed', 'Zmieniono hasło'), session_limit: t('Oldest browser sessions ended', 'Zakończono najstarsze sesje przeglądarki'),
  interaction_reported: t('Abuse report received', 'Przyjęto zgłoszenie nadużycia'),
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
            <strong>{{ events[event.event] ?? event.event.replaceAll('_', ' ') }}</strong>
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
