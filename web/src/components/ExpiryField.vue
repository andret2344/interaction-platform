<script setup lang="ts">
import { t } from '../localization'
const expiresIn = defineModel<number>({ required: true })
</script>
<template>
  <label class="field">
    {{ t('Expires after', 'Wygasa po') }}
    <select v-model="expiresIn">
      <option :value="60">1 min</option>
      <option :value="900">15 min</option>
      <option :value="3600">{{ t('1 hour', '1 godzinie') }}</option>
      <option :value="14400">{{ t('4 hours', '4 godzinach') }}</option>
      <option :value="86400">{{ t('1 day', '1 dniu') }}</option>
      <option :value="604800">{{ t('7 days', '7 dniach') }}</option>
      <option :value="2592000">{{ t('30 days', '30 dniach') }}</option>
    </select>
  </label>
</template>
