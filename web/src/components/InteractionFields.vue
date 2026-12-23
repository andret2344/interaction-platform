<script setup lang="ts">
import { Plus, X } from '@lucide/vue'
import { computed } from 'vue'
import { language, optionLabel, t } from '../localization'
import { modules, poolOptions, type Interaction, type Kind } from '../models'

const props = defineProps<{ allowed: Kind[] }>()
const data = defineModel<Interaction>({ required: true })
const module = computed(() => modules[data.value.kind])
const pool = computed(() => poolOptions.filter(k => props.allowed.includes(k)))
const choices = computed(() => data.value.config.options as string[] ?? [])
function remove(index: number) {
  choices.value.splice(index, 1)
  const answer = Number(data.value.config.answer)
  if (index === answer) data.value.config.answer = 0
  if (index < answer) data.value.config.answer = answer - 1
}
</script>

<template>
  <template v-for="(field,key) in module.fields" :key="key">
    <label v-if="field.type === 'text'" class="field">
      {{ field.label[language] }}
      <textarea v-if="(field.max ?? 0) > 160" v-model="data.config[key]" rows="3" required :maxlength="field.max" />
      <input v-else v-model="data.config[key]" type="text" required :maxlength="field.max" />
    </label>
    <label v-else-if="field.type === 'select'" class="field">
      {{ field.label[language] }}
      <select v-model="data.config[key]">
        <option v-for="item in field.options" :key="item" :value="item">{{ optionLabel(item) }}</option>
      </select>
    </label>
    <label v-else-if="key === 'answer'" class="field">
      {{ field.label[language] }}
      <select v-model="data.config.answer">
        <option v-for="(choice,i) in choices" :key="i" :value="i">{{ i+1 }}. {{ choice }}</option>
      </select>
    </label>
    <label v-else-if="field.type === 'number'" class="field">
      {{ field.label[language] }}
      <input v-model.number="data.config[key]" type="number" step="1" :min="field.min" :max="field.max" required />
    </label>
    <fieldset v-else-if="field.type === 'list'">
      <legend>{{ field.label[language] }}</legend>
      <div class="stack">
        <div v-for="(_,i) in choices" :key="i" class="inline">
          <input v-model="choices[i]" :aria-label="t('Option ', 'Opcja ') + (i+1)" required :maxlength="field.maxLength" />
          <button v-if="choices.length > 2" class="icon" type="button" :aria-label="t('Remove option ', 'Usuń opcję ') + (i+1)" @click="remove(i)"><X /></button>
        </div>
      </div>
      <button v-if="choices.length < 5" class="text-button" type="button" @click="choices.push('')"><Plus />{{ t('Add option', 'Dodaj opcję') }}</button>
    </fieldset>
    <fieldset v-else-if="field.type === 'pool'">
      <legend>{{ field.label[language] }}</legend>
      <div class="stack">
        <label v-for="option in pool" :key="option" class="checkbox">
          <input v-model="data.config.pool" type="checkbox" :value="option" />{{ modules[option].title[language] }}
        </label>
        <small>{{ t('Choose at least two. The receiver gets one built-in example.', 'Wybierz co najmniej dwie opcje. Odbiorca otrzyma jeden z gotowych przykładów.') }}</small>
      </div>
    </fieldset>
  </template>
  <label v-if="module.duration.min !== module.duration.max" class="field">
    {{ t('Duration in seconds', 'Czas w sekundach') }}
    <input v-model.number="data.duration" type="number" required step="1" :min="module.duration.min" :max="module.duration.max" />
    <small>{{ module.duration.min }}–{{ module.duration.max }} {{ t('seconds', 'sekund') }}</small>
  </label>
</template>
