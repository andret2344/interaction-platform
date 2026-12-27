<script setup lang="ts">
import { nextTick, onBeforeUnmount, ref } from 'vue'
import { Monitor, X } from '@lucide/vue'
import { message } from '../api'
import { desktopOffer } from '../desktopLink'
import { t } from '../localization'

const props = defineProps<{ prepare: () => Promise<unknown> }>()
const dismissed = ref(false)
const busy = ref(false)
const fallback = ref(false)
const error = ref('')
const offer = ref<ReturnType<typeof desktopOffer>>()
const anchor = ref<HTMLAnchorElement>()
let expiry: number | undefined
let finished = false

function clear() {
  window.clearTimeout(expiry)
  offer.value = undefined
}
function dismiss() {
  dismissed.value = true
  clear()
}
async function prepare() {
  if (busy.value) return
  busy.value = true
  error.value = ''
  fallback.value = false
  try {
    const data = await props.prepare()
    if (finished || dismissed.value) return
    const now = Math.floor(Date.now() / 1000)
    const link = desktopOffer(data, now)
    if (!link) throw new Error()
    offer.value = link
    expiry = window.setTimeout(clear, (link.expiresAt - now) * 1000)
    await nextTick()
    anchor.value?.focus({ preventScroll: true })
  } catch (e) {
    if (!finished) error.value = message(e)
  } finally { busy.value = false }
}
function opened() {
  // Leave navigation to the visitor's real link gesture. No installation probes or timed redirects.
  fallback.value = true
  window.setTimeout(clear, 0)
}
onBeforeUnmount(() => { finished = true; clear() })
</script>
<template>
  <div v-if="!dismissed" class="desktop-offer">
    <div class="offer-line">
      <a v-if="offer" ref="anchor" :href="offer.href" rel="noreferrer noopener" referrerpolicy="no-referrer"
        class="button outline" @click="opened"><Monitor />{{ t('Open Interaction Platform', 'Otwórz Interaction Platform') }}</a>
      <button v-else type="button" class="ghost" :disabled="busy" @click="prepare">
        <Monitor />{{ t('Use desktop app', 'Skorzystaj z aplikacji') }}
      </button>
      <button type="button" class="icon" :aria-label="t('Stay in browser', 'Pozostań w przeglądarce')" @click="dismiss"><X /></button>
    </div>
    <small v-if="error" role="alert" class="error">{{ error }}</small>
    <small v-else-if="fallback" role="status">{{ t('Didn’t open? Continue here or try again.', 'Aplikacja się nie otworzyła? Zostań tutaj lub spróbuj ponownie.') }}</small>
    <small v-else-if="offer">{{ t('Only if installed. You can also stay in your browser.', 'Jeśli masz aplikację, możesz ją otworzyć. Możesz też zostać w przeglądarce.') }}</small>
  </div>
</template>
<style scoped>
.desktop-offer { display: grid; gap: .3rem; justify-items: start; }
.offer-line { display: flex; align-items: center; gap: .3rem; max-width: 100%; }
.offer-line .button { white-space: normal; text-align: center; }
.offer-line .icon { flex: none; }
</style>
