<script setup lang="ts">
import { ArrowDownLeft, ArrowUpRight } from '@lucide/vue'
import { t } from '../localization'
import type { Activity } from '../models'

defineProps<{ item: Activity }>()
</script>

<template>
  <small v-if="item.direction === 'incoming'">
    <ArrowDownLeft aria-hidden="true" />
    <span v-if="item.guestId">{{ t('From guest', 'Od gościa') }} #{{ item.guestId.slice(-6) }}
      <template v-if="item.peer">{{ t('via', '· link') }} <bdi>{{ item.peer }}</bdi></template>
    </span>
    <span v-else>{{ t('From', 'Od') }} @{{ item.peer }}</span>
  </small>
  <small v-else><ArrowUpRight aria-hidden="true" />{{ t('To','Do') }} @{{ item.peer }}</small>
</template>
