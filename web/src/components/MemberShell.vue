<script setup lang="ts">
import { computed, onMounted, onUnmounted, ref, watch } from 'vue'
import { useRoute, useRouter } from 'vue-router'
import { Workflow, Gift, UsersRound, Send, Activity, CirclePause, CirclePlay, House, Link2, LogOut, Menu, Settings2, ShieldCheck, X, Monitor } from '@lucide/vue'
import { api, useTask } from '../api'
import { member, onlineDevices, refresh, reset, safety, startLive, stopLive } from '../state'
import { t, usePageTitle } from '../localization'
import Brand from './Brand.vue'
import EmergencyButton from './EmergencyButton.vue'
import StopFeedback from './StopFeedback.vue'

const menu = ref(false)
const route = useRoute()
const router = useRouter()
const items = computed(() => [
  { to: '/', title: t('Dashboard', 'Pulpit'), icon: House },
  { to: '/connections', title: t('Connections', 'Znajomi'), icon: UsersRound },
  { to: '/links', title: t('Open Links', 'Otwarte linki'), icon: Link2 },
  { to: '/interactions', title: t('Interactions', 'Interakcje'), icon: Send },
  { to: '/flows', title: t('Flows', 'Scenariusze'), icon: Workflow },
  { to: '/rewards', title: t('Rewards', 'Nagrody'), icon: Gift },
  { to: '/activity', title: t('Activity', 'Aktywność'), icon: Activity },
  { to: '/safety', title: t('Safety Center', 'Bezpieczeństwo'), icon: ShieldCheck },
  { to: '/settings', title: t('Settings', 'Ustawienia'), icon: Settings2 },
])
const title = computed(() => items.value.find(i => route.path === i.to)?.title)
usePageTitle(() => title.value)
const content = ref<HTMLElement>()
const { busy, error, run } = useTask()
const connected = startLive()
let timer: number
const mobileMenu = ref<HTMLDialogElement>()
watch(menu, value => value ? mobileMenu.value?.showModal() : mobileMenu.value?.close())
watch(() => route.path, () => { menu.value = false })
// Move to the new landmark after navigation and menu dismissal. Live updates leave focus alone.
watch(() => route.path, () => content.value?.focus({ preventScroll: true }), { flush: 'post' })
function update() {
  if (document.visibilityState === 'visible' && member.value) void refresh().catch(() => undefined)
}
onMounted(() => {
  timer = window.setInterval(update, 15000)
  document.addEventListener('visibilitychange', update)
})
onUnmounted(() => {
  stopLive()
  window.clearInterval(timer)
  document.removeEventListener('visibilitychange', update)
})
function logout() {
  void run(async () => {
    await api('/auth/logout', 'POST')
    reset()
    await router.replace('/login')
  })
}
</script>

<template>
  <div v-if="member" class="workspace">
    <a class="skip" href="#content">{{ t('Skip to content', 'Przejdź do treści') }}</a>
    <aside class="sidebar">
      <Brand />
      <nav :aria-label="t('Main navigation', 'Nawigacja główna')">
        <RouterLink v-for="item in items" :key="item.to" :to="item.to" class="nav-item">
          <component :is="item.icon" />{{ item.title }}
        </RouterLink>
      </nav>
      <div class="account">
        <div class="avatar">{{ member.displayName.slice(0,1).toUpperCase() }}</div>
        <div><strong>{{ member.displayName }}</strong><small>@{{ member.handle }}</small></div>
        <button class="icon" :title="t('Sign out', 'Wyloguj się')" :aria-label="t('Sign out', 'Wyloguj się')" :disabled="busy" @click="logout"><LogOut /></button>
      </div>
      <p v-if="error" class="error" role="alert">{{ error }}</p>
    </aside>
    <dialog ref="mobileMenu" class="mobile-menu" :aria-label="t('Menu', 'Menu')" @cancel="menu = false">
      <div class="modal-head">
        <Brand />
        <EmergencyButton compact />
        <button class="icon" autofocus :aria-label="t('Close menu','Zamknij menu')" @click="menu = false"><X /></button>
        <StopFeedback v-if="menu" embedded />
      </div>
      <nav>
        <RouterLink v-for="item in items" :key="item.to" :to="item.to" class="nav-item" @click="menu = false">
          <component :is="item.icon" />{{ item.title }}
        </RouterLink>
      </nav>
      <button class="outline" :disabled="busy" @click="logout"><LogOut />{{ t('Sign out', 'Wyloguj się') }}</button>
      <p v-if="error" class="error" role="alert">{{ error }}</p>
    </dialog>
    <div class="work-area">
      <header class="member-header">
        <div class="topbar">
          <button class="icon menu-toggle" :aria-label="t('Open menu', 'Otwórz menu')" @click="menu = true"><Menu /></button>
          <div class="page-info">
            <strong class="page-title">{{ title }}</strong>
            <RouterLink to="/settings" class="presence" :title="t('Manage desktops', 'Zarządzaj komputerami')"
              :class="{ 'is-connected': connected && onlineDevices.length, 'is-waiting': !connected }">
              <Monitor aria-hidden="true" />
              <span aria-live="polite">{{ !connected ? t('Reconnecting…','Ponowne łączenie…') : onlineDevices.length
                ? onlineDevices.length + ' online' : t('No desktop online', 'Komputery offline') }}</span>
            </RouterLink>
          </div>
          <button class="outline pause-button" :aria-label="member.paused ? t('Resume','Wznów') : t('Pause','Wstrzymaj')" @click="safety(member.paused ? 'resume' : 'pause')">
            <CirclePlay v-if="member.paused" /><CirclePause v-else /><span>{{ member.paused ? t('Resume','Wznów') : t('Pause','Wstrzymaj') }}</span>
          </button>
          <EmergencyButton />
        </div>
        <StopFeedback />
      </header>
      <main id="content" ref="content" class="content" tabindex="-1" :aria-label="title">
        <div v-if="member.paused || member.linksSuspended" class="warning split safety-banner">
          {{ member.paused ? t('Interactions are paused.', 'Interakcje wstrzymane.') : t('Open Links are suspended.', 'Otwarte linki są wstrzymane.') }}
          <RouterLink to="/safety">{{ t('Review safety', 'Bezpieczeństwo') }}</RouterLink>
        </div>
        <slot />
      </main>
    </div>
  </div>
</template>
