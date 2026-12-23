<script setup lang="ts">
import { Globe2, Moon, Sun } from '@lucide/vue'
import { language, t, dark } from '../localization'
</script>

<template>
  <div class="preferences">
    <button class="ghost" :aria-label="t('EN · Switch to Polish', 'PL · Zmień na angielski')" @click="language = language === 'pl' ? 'en' : 'pl'">
      <Globe2 /> {{ language === 'pl' ? 'PL' : 'EN' }}
    </button>
    <button class="icon" :aria-label="dark ? t('Light theme', 'Jasny motyw') : t('Dark theme', 'Ciemny motyw')" @click="dark = !dark">
      <Sun v-if="dark" /><Moon v-else />
    </button>
  </div>
</template>
