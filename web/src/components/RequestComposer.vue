<script setup lang="ts">
import { computed, ref, watch } from 'vue'
import { Send, Check } from '@lucide/vue'
import { t, language } from '../localization'
import { example, modules, permitsDraft, type Kind, type Interaction } from '../models'
import { validDestination } from '../effects'
import InteractionIcon from './InteractionIcon.vue'
import InteractionFields from './InteractionFields.vue'

const props = defineProps<{ allowed: Kind[], disabled?: boolean, busy: boolean, error: string }>()
const emit = defineEmits<{ submit: [interaction: Interaction] }>()
const data = ref<Interaction | undefined>(props.allowed.length ? example(props.allowed[0], language.value) : undefined)
watch(() => props.allowed.join(), () => {
  // Never substitute a different interaction under a pending click.
  if (data.value && !permitsDraft(data.value, props.allowed)) data.value = undefined
})
const current = computed(() => data.value ? modules[data.value.kind] : null)
function pick(kind: Kind) {
  if (data.value?.kind !== kind && props.allowed.includes(kind)) data.value = example(kind, language.value)
}
const ready = computed(() => {
  if (!data.value) return false
  if (data.value.kind === 'open_tab') return validDestination(String(data.value.config.url))
  if (data.value.kind === 'image_overlay') return !!data.value.config.image
  return true
})
function submit() {
  if (!data.value || !ready.value || props.disabled || props.busy || !permitsDraft(data.value, props.allowed)) return
  const payload: Interaction = JSON.parse(JSON.stringify(data.value))
  for (const [key, value] of Object.entries(payload.config)) {
    if (typeof value === 'string') payload.config[key] = value.trim().replace(/[\r\n]+/g, ' ')
  }
  emit('submit', payload)
}
</script>

<template>
  <div v-if="allowed.length" class="composer">
    <section class="panel">
      <h2>{{ t('Choose an interaction', 'Wybierz interakcję') }}</h2>
      <div class="module-list">
        <button v-for="kind in allowed" :key="kind" class="module-button" :aria-pressed="data?.kind === kind" @click="pick(kind)">
          <InteractionIcon :kind="kind" /><span>{{ modules[kind].title[language] }}</span>
          <Check v-if="data?.kind === kind" class="selection" />
        </button>
      </div>
    </section>
    <form v-if="data && current" class="panel form-stack composer-fields" @submit.prevent="submit">
      <div class="inline">
        <InteractionIcon :kind="data.kind" />
        <div><h2>{{ current.title[language] }}</h2><p class="small">{{ current.description[language] }}</p></div>
      </div>
      <InteractionFields :key="data.kind" v-model="data" />
      <p v-if="error" role="alert" class="error">{{ error }}</p>
      <button type="submit" class="primary large" :disabled="disabled || busy || !ready">
        <span v-if="busy" class="spinner"></span><Send v-else />{{ t('Send request', 'Wyślij prośbę') }}
      </button>
      <small v-if="data.kind === 'open_tab'">{{ t('A browser tab can only be closed in the browser.', 'Otwartą kartę można zamknąć tylko w przeglądarce.') }}</small>
      <small v-else>{{ t('Allowed interactions start automatically. You can cancel at any time.', 'Dozwolone interakcje uruchamiają się automatycznie. Możesz je anulować w każdej chwili.') }}</small>
    </form>
    <p v-else class="notice" role="status">{{ t('Permissions changed. Choose an interaction again.',
      'Uprawnienia się zmieniły. Wybierz interakcję ponownie.') }}</p>
  </div>
  <p v-else class="warning">{{ t('No interactions are available right now.', 'Brak dostępnych interakcji.') }}</p>
</template>
