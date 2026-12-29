<script setup lang="ts">
import { t } from '../localization'
import type { RequestSummary } from '../models'

defineProps<{ result: RequestSummary['result'] }>()
</script>

<template>
  <small v-if="result?.index !== undefined">{{ t('Option','Opcja') }} {{ result.index + 1 }}
    {{ result.correct === undefined ? '' : result.correct ? t('· Correct', '· Dobrze') : t('· Incorrect', '· Źle') }}</small>
  <small v-if="result?.count">{{ t('Clicks', 'Kliknięcia') }} · {{ result.count }}</small>
</template>
