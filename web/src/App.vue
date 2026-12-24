<script setup lang="ts">
import { useRoute } from 'vue-router'
import { AlertCircle, CheckCircle2, X } from '@lucide/vue'
import { brand, t } from './localization'
import { member, toast, toastError } from './state'
import { unavailable } from './router'
import MemberShell from './components/MemberShell.vue'

const route = useRoute()
const reload = () => window.location.reload()
</script>

<template>
  <RouterView v-if="route.path === '/guest'" />
  <main v-else-if="unavailable" class="centered-page">
    <img src="/mark.svg" height="52" :alt="brand" />
    <h1>{{ t('Can’t reach the service', 'Brak połączenia z serwerem') }}</h1>
    <p>{{ t('Check your connection. The desktop Playground still works offline.', 'Sprawdź połączenie. Plac zabaw w aplikacji komputerowej działa offline.') }}</p>
    <button class="primary" @click="reload">{{ t('Retry', 'Spróbuj ponownie') }}</button>
  </main>
  <MemberShell v-else-if="member"><RouterView /></MemberShell>
  <RouterView v-else-if="route.path === '/login' || route.path === '/register'" />
  <main v-else class="centered-page"><span class="spinner" role="status">{{ t('Loading…', 'Ładowanie…') }}</span></main>
  <Transition name="fade">
    <div v-if="toast" :role="toastError ? 'alert' : 'status'" class="toast" :class="{ 'toast-error': toastError }">
      <AlertCircle v-if="toastError" /><CheckCircle2 v-else />
      <span>{{ toast }}</span>
      <button class="icon" :aria-label="t('Dismiss', 'Zamknij')" @click="toast = ''"><X /></button>
    </div>
  </Transition>
</template>
