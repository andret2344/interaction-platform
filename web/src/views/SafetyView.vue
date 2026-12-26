<script setup lang="ts">
import { computed, shallowRef } from 'vue'
import { ArrowUpRight, CirclePause, CirclePlay, Link2, Link2Off, OctagonAlert, ShieldCheck } from '@lucide/vue'
import { member, safety, safetyBusy } from '../state'
import { count, t } from '../localization'
import { isLive, type History, type OpenLink } from '../models'
import { useResource } from '../resources'
import RunHistory from '../flows/RunHistory.vue'
import BlockList from '../components/BlockList.vue'
import type { Contacts } from '../connections'
import RequestList from '../components/RequestList.vue'
import GuestHistory from '../components/GuestHistory.vue'
import LoadState from '../components/LoadState.vue'

const { data, failure, reload } = useResource<History>('/activity')
const links = useResource<{ links: OpenLink[] }>('/links?view=current')
const contacts = useResource<Contacts>('/connections')
const active = computed(() => data.value?.interactions.filter(isLive) ?? [])
const guests = computed(() => links.data.value?.links.filter(l => l.activeGuests))
const visits = shallowRef<OpenLink>()
function changed() {
  void reload()
  void links.reload()
}
</script>
<template>
  <div v-if="member" class="page-stack">
    <section class="panel emergency split">
      <div class="stack">
        <h1>{{ t('Stop everything', 'Zatrzymaj wszystko') }}</h1>
        <p>{{ t('Cancel current requests and flows, pause new interactions and suspend all Open Links. Use the desktop stop button or tray menu even when offline.', 'Anuluj bieżące prośby i scenariusze, wstrzymaj interakcje i wyłącz wszystkie linki. Bez internetu użyj przycisku w aplikacji lub menu w zasobniku.') }}</p>
      </div>
      <button class="danger-fill large" @click="safety('emergency_stop')"><OctagonAlert />{{ t('Emergency stop', 'Zatrzymaj wszystko') }}</button>
    </section>
    <section class="panel">
      <div class="inline"><ShieldCheck /><h2>{{ t('Consent controls', 'Zarządzaj zgodą') }}</h2></div>
      <div class="setting-row split">
        <div class="stack"><h3>{{ t('Interactions', 'Interakcje') }} · {{ member.paused ? t('Paused','Wstrzymane') : t('Enabled','Włączone') }}</h3>
          <p>{{ t('Pausing also ends current requests, flows and guest sessions. Nothing restarts automatically.', 'Wstrzymanie kończy bieżące prośby, scenariusze i sesje gości. Nic nie wznowi się automatycznie.') }}</p></div>
        <button class="outline" :disabled="safetyBusy" @click="safety(member.paused ? 'resume' : 'pause')">
          <CirclePlay v-if="member.paused" /><CirclePause v-else />
          {{ member.paused ? t('Resume interactions','Wznów interakcje') : t('Pause interactions','Wstrzymaj interakcje') }}
        </button>
      </div>
      <div class="setting-row split">
        <div class="stack"><h3>{{ t('Open Links', 'Otwarte linki') }} · {{ member.linksSuspended ? t('Suspended','Wstrzymano') : t('Enabled','Włączone') }}</h3>
          <p>{{ t('Suspend access for every guest. Enabling links allows new sessions on valid links when interactions are on.', 'Wstrzymaj dostęp dla wszystkich gości. Włączenie linków umożliwi nowe sesje na ważnych linkach po wznowieniu interakcji.') }}</p>
        </div>
        <button class="outline" :disabled="safetyBusy" @click="safety(member.linksSuspended ? 'enable_links' : 'suspend_links')">
          <Link2 v-if="member.linksSuspended" /><Link2Off v-else />
          {{ member.linksSuspended ? t('Enable links', 'Włącz linki') : t('Suspend all links', 'Wstrzymaj linki') }}
        </button>
      </div>
    </section>
    <section class="panel">
      <h2>{{ t('Live requests', 'Aktywne prośby') }}</h2>
      <LoadState :loaded="!!data" :failure="failure" @retry="reload" />
      <RequestList v-if="data" :items="active" :empty="t('No requests in progress.', 'Brak aktywnych próśb.')" @changed="changed" />
    </section>
    <RunHistory active-only />
    <section class="panel">
      <h2>{{ t('Sessions and access', 'Sesje i dostęp') }}</h2>
      <div class="setting-row split">
        <strong>{{ count(member.sessions.length, 'session') }} · {{ count(member.devices.length, 'desktop') }}</strong>
        <RouterLink class="inline" to="/settings">{{ t('Manage devices and sessions','Urządzenia i sesje') }}<ArrowUpRight /></RouterLink>
      </div>
      <div class="setting-row split">
        <div class="stack">
          <strong>{{ t('Active guests', 'Aktywni goście') }}</strong>
          <LoadState :loaded="!!guests" :failure="links.failure.value" @retry="links.reload" />
          <p v-if="guests && !guests.length">{{ t('No active sessions.', 'Brak aktywnych sesji.') }}</p>
          <button v-for="link in guests" :key="link.id" class="text-button review-guests" aria-haspopup="dialog" @click="visits = link">
            <bdi>{{ link.label }}</bdi> · {{ count(link.activeGuests, 'guest') }}<ArrowUpRight />
          </button>
        </div>
        <RouterLink class="inline" to="/links">{{ t('Review Open Links', 'Zarządzaj linkami') }}<ArrowUpRight /></RouterLink>
      </div>
    </section>
    <GuestHistory v-if="visits" :key="visits.id" :link="visits" @close="visits = undefined" @changed="changed" />
    <LoadState :loaded="!!contacts.data.value" :failure="contacts.failure.value" @retry="contacts.reload" />
    <BlockList v-if="contacts.data.value" :blocked="contacts.data.value.blocked" @changed="contacts.reload" />
  </div>
</template>

<style scoped>
.review-guests { justify-content:flex-start; flex-wrap:wrap; text-align:left }
.review-guests bdi { overflow-wrap:anywhere }
</style>
