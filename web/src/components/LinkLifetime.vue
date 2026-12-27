<script setup lang="ts">
import { t } from '../localization'
const expires = defineModel<number | null>('expires', { required: true })
const uses = defineModel<number | null>('uses', { required: true })
function update(event: Event) {
  const value = (event.target as HTMLInputElement).valueAsNumber
  uses.value = Number.isFinite(value) ? value : null
}
</script>
<template>
  <div class="field-row">
    <label class="field">{{ t('Expires after', 'Wygasa po') }}
      <select v-model="expires">
        <option :value="null">{{ t('Never', 'Nigdy') }}</option>
        <option :value="60">1 min</option>
        <option :value="900">15 min</option>
        <option :value="3600">{{ t('1 hour', '1 godzinie') }}</option>
        <option :value="14400">{{ t('4 hours', '4 godzinach') }}</option>
        <option :value="86400">{{ t('1 day', '1 dniu') }}</option>
        <option :value="604800">{{ t('7 days', '7 dniach') }}</option>
        <option :value="2592000">{{ t('30 days', '30 dniach') }}</option>
        <option :value="31536000">{{ t('1 year', '1 roku') }}</option>
      </select>
    </label>
    <label class="field">{{ t('Total uses', 'Łączna liczba użyć') }}
      <input type="number" inputmode="numeric" min="1" max="1000" step="1" :value="uses ?? ''"
        :placeholder="t('Unlimited', 'Bez limitu')" @input="update" />
    </label>
  </div>
</template>
