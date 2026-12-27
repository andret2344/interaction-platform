<script setup lang="ts">
import { computed, ref } from 'vue'
import { ArrowRight, CircleCheckBig, Link2, Monitor, Plus, ShieldCheck, Sparkles } from '@lucide/vue'
import { count, t } from '../localization'
import { member, onlineDevices } from '../state'
import { isLive, type History, type OpenLink } from '../models'
import { useResource } from '../resources'
import { useClock } from '../api'
import RequestList from '../components/RequestList.vue'
import Modal from '../components/Modal.vue'
import DeviceGuide from '../components/DeviceGuide.vue'
import InviteDialog from '../components/InviteDialog.vue'
import LoadState from '../components/LoadState.vue'

const now = useClock(5)
const guide = ref(false)
const invite = ref(false)
const { data, failure, reload } = useResource<History>('/activity')
const links = useResource<{ links: OpenLink[] }>('/links?view=current')
const activeLinks = computed(() => links.data.value?.links.filter(l => l.state === 'active' && (l.expiresAt === null || l.expiresAt > now.value)))
const devices = computed(() => member.value?.devices.filter(d => d.expiresAt > now.value) ?? [])
const active = computed(() => data.value?.interactions.filter(isLive) ?? [])
</script>

<template>
  <div v-if="member" class="page-stack">
    <div class="welcome panel">
      <div>
        <div class="eyebrow"><Sparkles />{{ devices.length ? t('Your space', 'Twoja przestrzeń') : t('Getting started', 'Pierwsze kroki') }}</div>
        <h1>{{ t('Hello, ', 'Cześć, ') }}{{ member.displayName }}!</h1>
        <p v-if="!devices.length">{{ t('Connect your desktop to receive interactions. You decide who can send them and what they can do.', 'Połącz komputer, aby odbierać interakcje. Wybierasz osoby i zakres ich uprawnień.') }}</p>
        <p v-else-if="member.paused">{{ t('You’re on pause. Review your permissions before resuming.', 'Interakcje są wstrzymane. Sprawdź uprawnienia przed wznowieniem.') }}</p>
        <p v-else-if="!onlineDevices.length">{{ t('Your desktop is offline. Open the app and connect to receive new requests.', 'Komputer jest offline. Otwórz aplikację i połącz się, aby odbierać nowe prośby.') }}</p>
        <p v-else>{{ t('Your desktop is ready. Invite a guest to send a message, play a game or take a break together.', 'Komputer jest gotowy. Zaproś gościa, aby wysłać wiadomość, zagrać lub zrobić sobie wspólną przerwę.') }}</p>
        <div class="actions">
          <button v-if="!devices.length" class="primary" @click="guide = true"><Plus />{{ t('Connect desktop', 'Połącz komputer') }}</button>
          <RouterLink v-else-if="!member.paused" to="/links" class="button primary"><Link2 />{{ t('Open Links', 'Otwarte linki') }}</RouterLink>
          <RouterLink to="/safety" class="button outline"><ShieldCheck />{{ t('Safety Center', 'Bezpieczeństwo') }}</RouterLink>
          <button class="outline" @click="invite = true"><Link2 />{{ t('Friend Link','Link do znajomych') }}</button>
        </div>
      </div>
      <img src="/moments.svg" alt="" />
    </div>
    <InviteDialog v-if="invite" @close="invite = false" />
    <div class="overview-grid">
      <RouterLink to="/settings" class="panel overview">
        <span class="tile-icon"><Monitor /></span>
        <div><h3>{{ t('Desktops', 'Komputery') }}</h3><p>{{ onlineDevices.length }} / {{ devices.length }} {{ t('online','online') }}</p></div>
        <ArrowRight />
      </RouterLink>
      <RouterLink to="/links" class="panel overview">
        <span class="tile-icon peach"><Link2 /></span>
        <div><h3>{{ t('Open Links', 'Otwarte linki') }}</h3>
          <p>{{ member.linksSuspended || member.paused ? t('Suspended', 'Wstrzymano') :
            activeLinks ? count(activeLinks.length, 'activeLink') : links.failure.value || '…' }}</p>
        </div><ArrowRight />
      </RouterLink>
      <RouterLink to="/safety" class="panel overview">
        <span class="tile-icon mint"><CircleCheckBig /></span>
        <div><h3>{{ t('Interactions', 'Interakcje') }}</h3><p>{{ member.paused ? t('Paused', 'Wstrzymano') : data ? active.length + ' ' + t('in progress', 'w toku') : failure || '…' }}</p></div>
        <ArrowRight />
      </RouterLink>
    </div>
    <section class="panel">
      <div class="split">
        <h2>{{ active.length ? t('Happening now', 'Teraz') : t('Recent activity', 'Ostatnia aktywność') }}</h2>
        <RouterLink class="inline small" to="/activity">{{ t('View all', 'Zobacz wszystko') }}<ArrowRight /></RouterLink>
      </div>
      <LoadState :loaded="!!data" :failure="failure" @retry="reload" />
      <RequestList v-if="data" :items="active.length ? active : data.interactions.slice(0, 5)" @changed="reload" />
    </section>
    <Modal v-if="guide" :title="t('Connect a desktop', 'Połącz komputer')" @close="guide = false"><DeviceGuide /></Modal>
  </div>
</template>
