<script setup lang="ts">
import { icons, type Kind } from '../models'
defineProps<{ kind: Kind }>()
</script>
<template>
  <span :class="['module-icon', 'mi-' + kind]" aria-hidden="true"><component :is="icons[kind]" /></span>
</template>
