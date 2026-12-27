<script setup lang="ts">
import { ref } from 'vue'
import { Check, Copy, Share2 } from '@lucide/vue'
import { t, errorText } from '../localization'

const props = defineProps<{ label: string, value: string, share?: boolean }>()
const canShare = typeof navigator.share === 'function'
async function shareLink() {
  if (!props.share || !canShare) return
  try { await navigator.share({ url: props.value }) }
  catch (error) {
    if (!(error instanceof DOMException && error.name === 'AbortError')) field.value?.select()
  }
}
const field = ref<HTMLInputElement>()
const copied = ref(false)
const failed = ref(false)
async function copy() {
  failed.value = false
  try {
    await navigator.clipboard.writeText(props.value)
    copied.value = true
  } catch {
    field.value?.select()
    failed.value = true
  }
}
</script>

<template>
  <div class="stack">
    <label class="field">{{ label }}<input ref="field" readonly :value="value" autocomplete="off" spellcheck="false" @click="field?.select()" /></label>
    <div class="actions">
    <button type="button" class="tinted" @click="copy">
      <Check v-if="copied" /><Copy v-else />{{ copied ? t('Copied', 'Skopiowano') : t('Copy', 'Kopiuj') }}
    </button>
    <button v-if="share && canShare" type="button" class="outline" @click="shareLink"><Share2 />{{ t('Share', 'Udostępnij') }}</button>
    </div>
    <small v-if="failed" role="alert">{{ errorText('clipboard') }}</small>
  </div>
</template>
