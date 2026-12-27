<script setup lang="ts">
import { ref, watch } from 'vue'
import { t } from '../localization'
import type { Kind } from '../models'
import { presetScope, type Preset } from '../presets'
import { useResource } from '../resources'

const props = defineProps<{ available: Kind[] }>()
const value = defineModel<Kind[]>({ required: true })
const { data } = useResource<{ presets: Preset[] }>('/presets')
const narrowed = ref(false)
watch(() => props.available, () => { narrowed.value = false })
function apply(preset: Preset) {
  value.value = presetScope(preset, props.available)
  narrowed.value = value.value.length !== preset.permissions.length
}
</script>
<template>
  <div v-if="data?.presets.length && available.length" class="stack">
    <strong>{{ t('Use a preset', 'Użyj zestawu') }}</strong>
    <div class="actions">
      <button v-for="preset in data.presets" :key="preset.id" class="tinted compact" type="button"
        :disabled="!presetScope(preset, available).length" @click="apply(preset)">{{ preset.label }}</button>
    </div>
    <small v-if="narrowed" role="status">{{ t('Unavailable types were skipped. Review your selection below.', 'Pominięto niedostępne typy. Sprawdź zaznaczenie poniżej.') }}</small>
  </div>
</template>
