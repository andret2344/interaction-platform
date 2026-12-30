<script setup lang="ts">
import { Plus, X, Check } from '@lucide/vue'
import WatermarkField from './WatermarkField.vue'
import { validDestination } from '../effects'
import { computed } from 'vue'
import { language, optionLabel, t } from '../localization'
import { modules, showsDuration, type Interaction } from '../models'

const data = defineModel<Interaction>({ required: true })
const image = computed({
  get: () => String(data.value.config.image ?? ''),
  set: (value: string) => { data.value.config.image = value },
})
const module = computed(() => modules[data.value.kind])
const symbols: Record<string, string> = { heart:'❤️', star:'⭐', clap:'👏', sparkles:'✨' }
const solo = computed(() => !data.value.config.motion || data.value.config.motion === 'solo')
function choose(key: string, value: string) {
  data.value.config[key] = value
  if (key === 'motion' && value !== 'solo') delete data.value.config.position
}
const maxDuration = computed(() => module.value.duration.max - (data.value.kind === 'typing' ? 1 : 0))
const duration = computed({
  get: () => data.value.duration,
  set: (seconds: number) => {
    // The full typing safety limit means no user deadline. Only the checkbox can select it.
    data.value.duration = data.value.kind === 'typing' && seconds > maxDuration.value ? maxDuration.value : seconds
  },
})
function deadline(enabled: boolean) {
  data.value.duration = enabled ? 60 : module.value.duration.default
}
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
    <label v-if="field.type === 'url'" class="field">
      {{ field.label[language] }}
      <input v-model="data.config.url" type="url" autocomplete="off" spellcheck="false" placeholder="https://example.org/" required :maxlength="field.max" />
      <small v-if="data.config.url && !validDestination(String(data.config.url))" class="error">
        {{ t('Use an HTTPS domain without a login or port.', 'Użyj domeny HTTPS bez danych logowania i portu.') }}
      </small>
    </label>
    <WatermarkField v-else-if="field.type === 'image'" v-model="image" :opacity="Number(data.config.opacity)" />
    <small v-else-if="key === 'scope'">{{ t('It leaves other apps and fields untouched.', 'Pozostałe aplikacje i pola działają bez zmian.') }}</small>
    <label v-else-if="field.type === 'text'" class="field">
      {{ field.label[language] }}
      <textarea v-if="(field.max ?? 0) > 160" v-model="data.config[key]" rows="3" required :maxlength="field.max" />
      <input v-else v-model="data.config[key]" type="text" required :maxlength="field.max" />
    </label>
    <template v-else-if="key === 'position'">
      <fieldset v-if="solo" class="position-picker">
        <legend>{{ field.label[language] }}</legend>
        <div class="position-row">
          <div class="screen">
            <button v-for="spot in field.options" :key="spot" type="button" :aria-pressed="data.config.position === spot"
              :aria-label="optionLabel(spot)" :title="optionLabel(spot)" @click="choose('position', spot)"><i /></button>
          </div>
          <div class="position-text">
            <strong>{{ optionLabel(String(data.config.position ?? 'auto')) }}</strong>
            <button v-if="data.config.position" type="button" class="text-button" @click="delete data.config.position">
              {{ optionLabel('auto') }}
            </button>
          </div>
        </div>
      </fieldset>
    </template>
    <fieldset v-else-if="key === 'tone' || key === 'symbol' || key === 'motion'">
      <legend>{{ field.label[language] }}</legend>
      <div :class="['swatches',key]">
        <button v-for="value in field.options" :key="value" type="button" :class="value"
          :aria-label="optionLabel(value)" :title="optionLabel(value)"
          :aria-pressed="(data.config[key] ?? 'solo') === value" @click="choose(key, value)">
          <span v-if="key === 'symbol'" aria-hidden="true">{{ symbols[value] }}</span>
          <template v-else>{{ optionLabel(value) }}</template>
          <Check v-if="key === 'tone' && data.config[key] === value" />
        </button>
      </div>
    </fieldset>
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
  </template>
  <label v-if="data.kind === 'typing'" class="checkbox">
    <input type="checkbox" :checked="showsDuration(data)" @change="deadline(($event.target as HTMLInputElement).checked)" />
    {{ t('Set a deadline', 'Ustaw limit czasu') }}
  </label>
  <small v-if="data.kind === 'typing' && !showsDuration(data)">{{ t('Ends on completion. Safety stop after 10 minutes.', 'Kończy się po przepisaniu tekstu. Zabezpieczenie zatrzyma je po 10 minutach.') }}</small>
  <label v-if="showsDuration(data)" class="field">
    {{ t('Duration in seconds', 'Czas w sekundach') }}
    <input v-model.number="duration" type="number" required step="1" :min="module.duration.min" :max="maxDuration" />
    <small>{{ module.duration.min }}–{{ maxDuration }} {{ t('seconds', 'sekund') }}</small>
  </label>
</template>

<style scoped>
.swatches { display:grid; gap:9px; grid-template-columns:repeat(auto-fit,minmax(min(88px,100%),1fr)) }
.swatches button { position:relative; padding:8px; border:1px solid transparent }
.swatches button[aria-pressed=true] { box-shadow:0 0 0 2px var(--surface),0 0 0 4px var(--accent) }
.swatches button:focus-visible { outline-offset:6px }
.swatches.tone { grid-template-columns:1fr 1fr }
.swatches.tone button { color:#17243a; min-height:58px; font-size:15px; gap:5px }
.swatches.tone .sky { background:linear-gradient(120deg,#a8d7ff,#daeaff) }
.swatches.tone .mint { background:linear-gradient(120deg,#96ecd6,#dcffc8) }
.swatches.tone .sunset { background:linear-gradient(120deg,#ffc483,#ffacc1) }
.swatches.tone .glass { background:linear-gradient(120deg,#252534,#474856); color:white }
.swatches.symbol { grid-template-columns:repeat(4,1fr) }
.symbol button { font-size:26px }
.position-row { display:flex; flex-wrap:wrap; align-items:center; gap:8px 18px }
.position-text { display:grid; justify-items:start; font-size:14px }
.screen { display:grid; grid-template-columns:repeat(3,44px); padding:3px; border:2px solid var(--edge); border-radius:12px }
.screen button { border-radius:6px; min-height:32px; padding:0; background:transparent }
.screen i { display:block; height:8px; width:8px; border-radius:50%; background:var(--muted) }
.screen button:hover { background:var(--tint) }
.screen button[aria-pressed=true] { background:var(--fill) }
.screen button[aria-pressed=true] i { background:white }
</style>
