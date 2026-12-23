<script setup lang="ts">
import { modules, icons, type Kind } from '../models'
import { language, t } from '../localization'
defineProps<{ permissions: Kind[] }>()
</script>
<template>
  <div v-if="permissions.length" class="chips">
    <span v-for="kind in permissions" :key="kind"><component :is="icons[kind]" />{{ modules[kind].title[language] }}</span>
  </div>
  <small v-else>{{ t('No permissions', 'Brak uprawnień') }}</small>
</template>
