<script setup lang="ts">
import { computed, ref } from 'vue'
import { ArrowRight, Link2, Monitor, Plus, Send, UserRoundPlus, UsersRound } from '@lucide/vue'
import { availability, t } from '../localization'
import { member } from '../state'
import { desktopHint, guestReadiness } from '../devices'
import { isLive, selectable, type History, type OpenLink } from '../models'
import { useContacts } from '../connections'
import { useResource } from '../resources'
import type { SharedGroups } from '../invitations'
import RequestList from '../components/RequestList.vue'
import Modal from '../components/Modal.vue'
import DeviceGuide from '../components/DeviceGuide.vue'
import InviteDialog from '../components/InviteDialog.vue'
import LoadState from '../components/LoadState.vue'

const guide = ref(false)
const invite = ref(false)
const { data, failure, reload } = useResource<History>('/activity')
const { data: people, friends, targets, contacts, now, failure: peopleError, reload: reloadPeople } = useContacts()
const groups = useResource<SharedGroups>('/shared-groups')
const links = useResource<{ links: OpenLink[] }>('/links?view=current')
const devices = computed(() => member.value?.devices.filter(d => d.expiresAt > now.value) ?? [])
const onlineDevices = computed(() => devices.value.filter(d => d.online))
const hint = computed(() => member.value && desktopHint(member.value, now.value))
const activeLinks = computed(() => links.data.value?.links.filter(link => {
  const account = member.value
  const target = devices.value.find(d => d.id === link.deviceId)
  return account && link.state === 'active' && (link.expiresAt === null || link.expiresAt > now.value)
    && guestReadiness(account, target, now.value) === 'ready'
}) ?? [])
const active = computed(() => data.value?.interactions.filter(isLive) ?? [])
const incoming = computed(() => contacts.value.filter(c => c.status === 'received'))
const recent = computed(() => [...friends.value].sort((a, b) => Number(b.online) - Number(a.online)).slice(0, 5))
const destinations = (id: string) => targets.value.filter(g => g.contact.id === id && g.available && selectable(g.allowed).length)
</script>

<template>
  <div v-if="member" class="page-stack home">
    <div class="split home-actions">
      <h1>{{ t('Hello, ', 'Cześć, ') }}{{ member.displayName }}!</h1>
      <div class="actions">
        <button class="outline" @click="invite = true"><UserRoundPlus />{{ t('Friend Link', 'Link do znajomych') }}</button>
        <button v-if="!devices.length" class="primary" @click="guide = true"><Plus />{{ t('Connect desktop', 'Połącz komputer') }}</button>
        <RouterLink v-else-if="hint === 'ready'" to="/links?create=1" class="button primary">
          <Link2 />{{ t('New Open Link', 'Nowy otwarty link') }}
        </RouterLink>
      </div>
    </div>

    <section v-if="active.length" class="panel">
      <div class="split">
        <h2>{{ t('Happening now', 'Teraz') }}</h2>
        <RouterLink to="/safety" class="inline small">{{ t('Safety Center', 'Bezpieczeństwo') }}<ArrowRight /></RouterLink>
      </div>
      <RequestList :items="active" @changed="reload" />
    </section>

    <div class="home-columns">
      <section class="panel home-directory">
        <div class="split">
          <h2>{{ t('Friends', 'Znajomi') }}</h2>
          <RouterLink class="inline small" to="/connections">{{ t('Manage', 'Zarządzaj') }}<ArrowRight /></RouterLink>
        </div>
        <LoadState :loaded="!!people" :failure="peopleError" @retry="reloadPeople" />
        <RouterLink v-if="incoming.length" class="inline home-row" to="/connections">
          <UserRoundPlus />{{ t('Friend requests', 'Zaproszenia do znajomych') }} ({{ incoming.length }})
        </RouterLink>
        <p v-if="people && !friends.length && !incoming.length">
          {{ t('Share a Friend Link or find someone by their handle.', 'Udostępnij link do znajomych lub znajdź osobę po nazwie.') }}
        </p>
        <div v-for="person in recent" :key="person.id" class="home-row">
          <div class="inline">
            <span class="avatar">{{ person.displayName.slice(0, 1).toUpperCase() }}</span>
            <div><strong>{{ person.displayName }}</strong><small>@{{ person.handle }} · {{ person.online ? 'Online' : 'Offline' }}</small></div>
          </div>
          <div v-if="!member.paused" class="actions">
            <RouterLink v-for="target in destinations(person.id)" :key="target.id"
              :to="{ path: '/interactions', query: { grant: target.id } }" class="inline small">
              <Send />{{ target.label }}
            </RouterLink>
          </div>
        </div>
        <div class="split home-subheading">
          <h2>{{ t('Groups', 'Grupy') }}</h2>
          <RouterLink class="inline small" to="/connections?tab=groups">{{ t('Manage', 'Zarządzaj') }}<ArrowRight /></RouterLink>
        </div>
        <LoadState :loaded="!!groups.data.value" :failure="groups.failure.value" @retry="groups.reload" />
        <p v-if="groups.data.value && !groups.data.value.groups.length">
          {{ t('No groups yet.', 'Nie należysz jeszcze do żadnej grupy.') }}
        </p>
        <RouterLink v-for="entry in groups.data.value?.groups.slice(0, 4)" :key="entry.id"
          to="/connections?tab=groups" class="home-row inline"><UsersRound />{{ entry.label }}</RouterLink>
      </section>

      <section class="panel home-devices">
        <div class="split">
          <h2>{{ t('Desktops', 'Komputery') }}</h2>
          <RouterLink v-if="devices.length" to="/settings" class="inline small">
            {{ onlineDevices.length }} / {{ devices.length }} online <ArrowRight />
          </RouterLink>
        </div>
        <div v-for="d in devices" :key="d.id" class="home-row">
          <strong class="inline"><Monitor />{{ d.label }}</strong>
          <span class="badge" :class="{ ok: d.online && !d.stopped && !member.paused && ['online', 'away'].includes(d.availability) }">
            {{ d.stopped || member.paused ? t('Paused', 'Wstrzymano') : availability(d.online ? d.availability : 'offline') }}
          </span>
        </div>
        <p v-if="hint === 'connect'">{{ t('Sign in to Yours Remotely on the computer where you want to receive interactions.', 'Zaloguj się do Yours Remotely na komputerze, na którym chcesz odbierać interakcje.') }}</p>
        <p v-else-if="hint === 'stopped'">{{ t('Resume on the computer where you want to receive interactions.', 'Wznów odbieranie interakcji na wybranym komputerze.') }}</p>
        <p v-else-if="hint === 'suspended'">{{ t('Open Links are suspended.', 'Otwarte linki są wstrzymane.') }}</p>
        <p v-else-if="hint === 'dnd'">{{ t('Turn off Do not disturb on your computer to receive interactions.', 'Wyłącz tryb Nie przeszkadzać na komputerze, aby odbierać interakcje.') }}</p>
        <p v-else-if="hint === 'offline'">{{ t('Open the desktop app and set your status to Online or Away.', 'Otwórz aplikację na komputerze i ustaw status Online lub Zaraz wracam.') }}</p>
        <p v-else-if="hint === 'permissions'">{{ t('Open Permissions on your desktop to choose what it can receive.', 'Otwórz Uprawnienia na komputerze i wybierz, co może odbierać.') }}</p>
        <p v-else>{{ t('Your desktop is ready.', 'Komputer jest gotowy.') }}</p>
        <template v-if="devices.length">
          <div class="split home-subheading">
            <h2>{{ t('Open Links', 'Otwarte linki') }}</h2>
            <RouterLink class="inline small" to="/links">{{ t('Manage', 'Zarządzaj') }}<ArrowRight /></RouterLink>
          </div>
          <LoadState :loaded="!!links.data.value" :failure="links.failure.value" @retry="links.reload" />
          <p v-if="links.data.value && !activeLinks.length">{{ t('No links accepting guests.', 'Żaden link nie przyjmuje gości.') }}</p>
          <div v-for="link in activeLinks.slice(0, 4)" :key="link.id" class="home-row">
            <strong class="inline"><Link2 />{{ link.label }}</strong>
            <small>{{ devices.find(d => d.id === link.deviceId)?.label }}</small>
          </div>
        </template>
      </section>
    </div>

    <section v-if="!active.length && (failure || data?.interactions.length)" class="panel">
      <div class="split">
        <h2>{{ t('Recent activity', 'Ostatnia aktywność') }}</h2>
        <RouterLink class="inline small" to="/activity">{{ t('View all', 'Zobacz wszystko') }}<ArrowRight /></RouterLink>
      </div>
      <LoadState :loaded="!!data" :failure="failure" @retry="reload" />
      <RequestList v-if="data" :items="data.interactions.slice(0, 5)" @changed="reload" />
    </section>
    <InviteDialog v-if="invite" @close="invite = false" />
    <Modal v-if="guide" :title="t('Connect a desktop', 'Połącz komputer')" @close="guide = false"><DeviceGuide /></Modal>
  </div>
</template>
