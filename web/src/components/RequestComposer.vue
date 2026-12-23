<script setup lang="ts">
import { computed, ref, watch } from 'vue'
import { Send, Check } from '@lucide/vue'
import { t, language } from '../localization'
import { example, modules, type Kind, type Interaction } from '../models'
import InteractionIcon from './InteractionIcon.vue'
import InteractionFields from './InteractionFields.vue'

const props = defineProps<{ allowed: Kind[], disabled?: boolean, busy: boolean, error: string }>()
const emit = defineEmits<{ submit: [interaction: Interaction] }>()
const data = ref<Interaction>()
watch(() => props.allowed.join(), () => {
  if (!props.allowed.length) data.value = undefined
  else if (!data.value || !props.allowed.includes(data.value.kind) || data.value.kind === 'random')
    data.value = example(props.allowed[0], language.value, props.allowed)
}, { immediate: true })
const current = computed(() => data.value ? modules[data.value.kind] : null)
function pick(kind: Kind) {
  if (data.value?.kind !== kind) data.value = example(kind, language.value, props.allowed)
}
function submit() {
  if (!data.value || props.disabled || props.busy) return
  const payload: Interaction = JSON.parse(JSON.stringify(data.value))
  for (const [key, value] of Object.entries(payload.config)) {
    if (typeof value === 'string') payload.config[key] = value.trim().replace(/[\r\n]+/g, ' ')
  }
  emit('submit', payload)
}
</script>

<template>
  <div v-if="data && current" class="composer">
    <section class="panel">
      <h2>{{ t('Choose an interaction', 'Wybierz interakcję') }}</h2>
      <div class="module-list">
        <button v-for="kind in allowed" :key="kind" class="module-button" :aria-pressed="data.kind === kind" @click="pick(kind)">
          <InteractionIcon :kind="kind" /><span>{{ modules[kind].title[language] }}</span>
          <Check v-if="data.kind === kind" class="selection" />
        </button>
      </div>
    </section>
    <form class="panel form-stack composer-fields" @submit.prevent="submit">
      <div class="inline">
        <InteractionIcon :kind="data.kind" />
        <div><h2>{{ current.title[language] }}</h2><p class="small">{{ current.description[language] }}</p></div>
      </div>
      <InteractionFields :key="data.kind" v-model="data" :allowed="allowed" />
      <p v-if="error" role="alert" class="error">{{ error }}</p>
      <button type="submit" class="primary large" :disabled="disabled || busy || (data.kind === 'random' && (data.config.pool as string[]).length < 2)">
        <span v-if="busy" class="spinner"></span><Send v-else />{{ t('Send request', 'Wyślij prośbę') }}
      </button>
      <small>{{ t('The receiver chooses whether to accept. You can cancel any time.', 'Odbiorca decyduje, czy przyjąć prośbę. Możesz ją anulować w każdej chwili.') }}</small>
    </form>
  </div>
  <p v-else class="warning">{{ t('No interactions are available right now.', 'Brak dostępnych interakcji.') }}</p>
</template>
