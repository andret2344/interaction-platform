<script setup lang="ts">
import { Check } from '@lucide/vue'
import { language, t } from '../localization'
import { modules, type Kind } from '../models'
import InteractionIcon from './InteractionIcon.vue'
defineProps<{ available: Kind[], title?: string }>()
const value = defineModel<Kind[]>({ required: true })
</script>

<template>
  <fieldset>
    <legend>{{ title ?? t('Allowed interactions', 'Dozwolone interakcje') }}</legend>
    <div class="scope-grid">
      <label v-for="kind in available" :key="kind" class="scope" :class="{ checked: value.includes(kind) }">
        <input v-model="value" class="sr" type="checkbox" :value="kind" />
        <InteractionIcon :kind="kind" />
        <span>{{ modules[kind].title[language] }}</span>
        <span class="check-mark"><Check v-if="value.includes(kind)" /></span>
      </label>
    </div>
    <p v-if="value.includes('open_tab')" class="warning">{{ t('Only allow people you trust. Websites open automatically and may see your IP address. Closing a tab is up to you.', 'Zezwól tylko zaufanym osobom. Strony otwierają się automatycznie i mogą poznać Twój adres IP. Kartę zamykasz samodzielnie.') }}</p>
    <p v-if="value.includes('keyboard_mess')" class="small">{{ modules.keyboard_mess.description[language] }}</p>
    <p v-if="!available.length" class="warning">{{ t('Open Permissions in the desktop app and choose what this computer can receive.', 'Otwórz Uprawnienia w aplikacji na komputerze i wybierz, co może odbierać.') }}</p>
  </fieldset>
</template>
