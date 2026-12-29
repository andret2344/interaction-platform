<script setup lang="ts">
import { computed, onMounted, reactive, ref } from 'vue'
import { ArrowLeft, Check, CircleStop, ListChecks, RotateCcw, ShieldCheck } from '@lucide/vue'
import { optionLabel, t } from '../localization'
import { showsDuration, type Interaction } from '../models'
import ScopeSummary from '../components/ScopeSummary.vue'
import { iconFor, portTitle, stepTitle, taskNote } from './labels'
import { previewPath } from './preview'
import type { Validation } from './graph'

const props = defineProps<{ validated: Validation, label: string }>()
defineEmits<{ close: [] }>()
const title = ref<HTMLHeadingElement>()
const stopped = ref('')
const answers = reactive(new Map<string, number>())
const preview = computed(() => previewPath(props.validated.definition, answers, stopped.value))
const wait = computed(() => {
  const path = preview.value
  return path && path.maxWait !== path.minWait ? path.minWait + '–' + path.maxWait : path?.minWait
})
function choose(id: string, index: number) {
  answers.set(id,index)
  stopped.value = ''
}
function reset() {
  answers.clear()
  stopped.value = ''
}
function describe({ kind, config }: Interaction) {
  switch (kind) {
    case 'quiz': case 'choice': return config.question
    case 'sound': return optionLabel(String(config.clip))
    case 'reaction': return optionLabel(String(config.symbol))
    case 'overlay': return config.text + ' · ' + optionLabel(String(config.tone))
    case 'typing': return config.phrase
    case 'open_tab': return config.url
    case 'image_overlay': return t('Opacity', 'Krycie') + ' · ' + config.opacity + '%'
    case 'keyboard_mess': return t('Practice field only', 'Tylko w polu ćwiczeń')
    case 'click': return t('Click target', 'Liczba kliknięć') + ' · ' + config.target
    default: return config.text ?? config.label
  }
}
onMounted(() => title.value?.focus())
</script>

<template>
  <div class="page-stack path-preview">
    <div class="split">
      <div class="inline">
        <button class="outline icon" :aria-label="t('Back to editor','Wróć do edytora')" @click="$emit('close')"><ArrowLeft /></button>
        <h1 ref="title" tabindex="-1">{{ t('Flow preview','Podgląd scenariusza') }}</h1>
      </div>
      <button class="outline compact" :disabled="!answers.size && !stopped" @click="reset"><RotateCcw />{{ t('Reset preview','Resetuj podgląd') }}</button>
    </div>
    <p v-if="!preview" class="error" role="alert">{{ t('Couldn’t trace this path. Go back and check the steps.', 'Nie można prześledzić tej ścieżki. Wróć i sprawdź kroki.') }}</p>
    <div v-else class="preview-layout">
      <section class="panel path-summary stack">
        <span class="eyebrow"><ListChecks />{{ t('This path','Ta ścieżka') }}</span>
        <h2>{{ label.trim() || t('Untitled flow','Scenariusz bez nazwy') }}</h2>
        <p>{{ t('Try an answer, preview either branch or stop a step. Nothing is sent.',
          'Wypróbuj odpowiedź, sprawdź obie ścieżki lub zatrzymaj krok. Podgląd niczego nie wysyła.') }}</p>
        <dl aria-live="polite" aria-atomic="true">
          <div><dt>{{ t('Interactions','Interakcje') }}</dt><dd>{{ preview.interactions }}</dd></div>
          <div><dt>{{ t('Scheduled delays','Zaplanowane opóźnienia') }}</dt><dd>{{ wait }} s</dd></div>
        </dl>
      </section>
      <ol class="preview-steps" :aria-label="t('Preview steps','Kroki podglądu')">
        <li v-for="row in preview.path" :key="row.step.id" :class="['panel', row.step.type, { stopped:row.stopped }]">
          <span class="tile-icon"><component :is="iconFor(row.step)" /></span>
          <div class="stack step-detail">
            <div class="actions">
              <h2>{{ row.index + 1 }} · {{ stepTitle(row.step) }}</h2>
              <span v-if="row.branch" class="badge" :class="row.branch === 'yes' ? 'ok' : 'active'">{{ portTitle(row.branch, row.step) }}</span>
              <small v-if="row.step.type === 'action' && showsDuration(row.step.interaction)">· {{ row.step.interaction.duration }} s</small>
            </div>
            <small v-if="row.step.type === 'trigger' && row.step.event === 'task_completed'">{{ taskNote() }}</small>
            <div v-if="row.step.type === 'condition' && row.step.test === 'coin_flip'" class="actions answers">
              <button v-for="(label, index) in ['A','B']" :key="label" class="outline compact" :aria-pressed="row.branch === (index === 0 ? 'yes' : 'no')"
                @click="choose(row.step.id, index)">{{ t('Preview path', 'Pokaż ścieżkę') }} {{ label }}</button>
            </div>
            <template v-if="row.step.type === 'action'">
              <p v-if="!row.stopped">{{ describe(row.step.interaction) }}</p>
              <div v-if="row.options" role="group" :aria-label="t('Try an answer','Wypróbuj odpowiedź')" class="actions answers">
                <button v-for="(answer,index) in row.options" :key="index" class="outline compact" :aria-pressed="row.selected === index"
                  @click="choose(row.step.id, index)"><Check v-if="row.selected === index" />{{ answer }}</button>
              </div>
              <p v-if="row.stopped" class="stop-note" role="status">{{ t('The flow stops here.', 'Tutaj scenariusz się kończy.') }}</p>
              <button class="compact ghost try-stop" :aria-pressed="!!row.stopped"
                @click="stopped = row.stopped ? '' : row.step.id">
                <component :is="row.stopped ? RotateCcw : CircleStop" />
                {{ row.stopped ? t('Undo stop','Cofnij zatrzymanie') : t('Try stopping','Wypróbuj zatrzymanie') }}
                <span class="sr">{{ t('at step','w kroku') }} {{ row.index + 1 }}</span>
              </button>
            </template>
          </div>
        </li>
      </ol>
      <section class="panel path-access stack">
        <h2 class="inline"><ShieldCheck />{{ t('Required permissions','Wymagane uprawnienia') }}</h2>
        <ScopeSummary :permissions="validated.required" />
        <small>{{ t('A single desktop permission must cover every branch and allow flows. Allowed steps start automatically.',
          'Uprawnienie na jednym komputerze musi obejmować wszystkie ścieżki i zezwalać na scenariusze. Dozwolone kroki wykonują się automatycznie.') }}</small>
        <small>{{ t('Longest path including delivery time','Najdłuższa ścieżka z czasem dostarczenia') }} · <strong>{{ Math.floor(validated.maxSeconds / 60) }} min {{ validated.maxSeconds % 60 }} s</strong></small>
      </section>
    </div>
  </div>
</template>

<style scoped>
.path-preview > .split { flex-wrap:wrap }
.path-preview h1 { font-size:26px; scroll-margin-top:105px; outline:none }
.preview-layout { display:grid; grid-template-columns:minmax(0,1.8fr) minmax(282px,1fr); grid-template-rows:auto 1fr; align-items:start; gap:18px }
.path-summary { grid-column:2; grid-row:1; gap:13px }
.path-summary h2 { font-size:24px }
.path-access { grid-column:2; grid-row:2; gap:14px }
.path-access h2 { font-size:17px }
.path-access h2 svg { color:var(--accent) }
.path-access strong { white-space:nowrap; color:var(--ink) }
dl { margin:4px 0 0; border-top:1px solid var(--line); padding:14px 0 0; display:grid; gap:10px }
dl div { display:flex; justify-content:space-between; gap:14px; font-size:14px }
dd { margin:0; font-weight:800; white-space:nowrap; font-variant-numeric:tabular-nums }
.preview-steps { grid-column:1; grid-row:1/3; display:grid; min-width:0; gap:17px; padding:0; list-style:none }
.preview-steps li { position:relative; display:flex; padding:17px 20px; align-items:flex-start; gap:14px }
.preview-steps li:not(:last-child)::after { content:''; position:absolute; left:41px; top:100%; height:18px; border-left:2px solid var(--edge) }
.preview-steps .tile-icon { width:42px; height:42px }
.preview-steps :is(.trigger,.end) .tile-icon { background:var(--green-bg); color:var(--good) }
.preview-steps :is(.delay,.random_delay,.condition) .tile-icon { background:var(--warn-bg); color:var(--warn) }
.step-detail { flex:1; gap:10px; align-self:center }
.step-detail h2 { font-size:17px }
.step-detail p { color:var(--ink) }
.answers button { overflow-wrap:anywhere; text-align:left }
.answers button[aria-pressed=true] { border-color:var(--accent); color:var(--accent); background:var(--tint) }
.try-stop { align-self:flex-start; color:var(--muted); margin-left:-8px; padding:6px 8px }
.try-stop svg { width:16px; height:16px }
.stopped .tile-icon { background:var(--danger-bg); color:var(--danger) }
.stopped .stop-note { font-weight:700; color:var(--danger) }
@media (max-width:900px) {
  .preview-layout { grid-template-columns:minmax(0,1fr); grid-template-rows:auto; gap:16px }
  .path-summary,.preview-steps,.path-access { grid-column:auto; grid-row:auto }
  dl { grid-template-columns:repeat(3,minmax(0,1fr)); gap:6px }
  dl div { flex-direction:column-reverse; gap:3px; justify-content:flex-end; font-size:12px; color:var(--muted) }
  dt { overflow-wrap:anywhere }
  dd { font-size:16px; color:var(--ink) }
  .preview-steps li { padding:15px; gap:10px }
  .preview-steps .tile-icon { width:34px; height:34px; border-radius:11px }
  .preview-steps li:not(:last-child)::after { left:31px }
  .step-detail h2 { font-size:16px }
}
</style>
