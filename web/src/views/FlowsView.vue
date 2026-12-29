<script setup lang="ts">
import { defineAsyncComponent, ref, shallowRef } from 'vue'
import { ArrowRight, BadgeQuestionMark, CircleCheckBig, Download, Droplets, Dices, PartyPopper, Pencil, Play, Plus, Trash2, Upload, Workflow } from '@lucide/vue'
import { api, useTask } from '../api'
import { count, date, language, t } from '../localization'
import { useResource } from '../resources'
import { revision } from '../state'
import { template, type Draft, type Flow, type TemplateName } from '../flows/graph'
import { templateName, triggerTitle } from '../flows/labels'
import { download, importDefinition } from '../flows/transfer'
import LoadState from '../components/LoadState.vue'
import Modal from '../components/Modal.vue'
import ScopeSummary from '../components/ScopeSummary.vue'
import LaunchDialog from '../flows/LaunchDialog.vue'
import RunHistory from '../flows/RunHistory.vue'

const FlowEditor = defineAsyncComponent(() => import('../flows/FlowEditor.vue'))
const { data, failure, reload } = useResource<{ flows: Flow[] }>('/flows')
const { busy, error, run } = useTask()
const draft = shallowRef<Draft>()
const deleting = ref<Flow>()
const launch = ref<Flow>()
const picker = ref<HTMLInputElement>()
const templates = ['water','quiz','cheer','surprise'] as const
const descriptions = (name: typeof templates[number]) => ({
  water: t('Complete a task, wait, then receive a note.', 'Zadanie, krótka przerwa, potem wiadomość.'),
  quiz: t('Take a quiz with two possible endings.', 'Quiz z dwoma możliwymi zakończeniami.'),
  cheer: t('Applause after a completed task.', 'Brawa po wykonaniu zadania.'),
  surprise: t('Set up two paths. Each run picks one.', 'Ustaw dwie ścieżki. Każde uruchomienie losuje jedną.'),
})[name]
function start(name: TemplateName) {
  error.value = ''
  draft.value = { label:templateName(name), definition:template(name,language.value) }
}
function open(item: Flow, saveFile = false) {
  void run(async () => {
    const saved = await api<Draft>('/flows/' + item.id)
    if (saveFile) download(saved.definition, saved.label)
    else draft.value = saved
  })
}
function importFile() {
  const file = picker.value?.files?.[0]
  if (!file) return
  picker.value!.value = ''
  void run(async () => {
    const definition = await importDefinition(file)
    draft.value = { label: t('Imported flow','Zaimportowany scenariusz'), definition }
  })
}
function remove() {
  if (!deleting.value) return
  const id = deleting.value.id
  void run(async () => {
    await api('/flows/' + id,'DELETE')
    deleting.value = undefined
    await reload()
  })
}
function saved() {
  draft.value = undefined
  void reload()
}
function started() {
  launch.value = undefined
  revision.value++
}
</script>
<template>
  <FlowEditor v-if="draft" :initial="draft" @close="draft = undefined" @saved="saved" />
  <div v-else class="page-stack">
    <div class="split toolbar">
      <div class="stack">
        <h1>{{ t('Your flows', 'Twoje scenariusze') }}</h1>
        <p>{{ t('Combine interactions, add delays and choose what happens next.', 'Łącz interakcje, dodawaj przerwy i wybieraj kolejne kroki.') }}</p>
      </div>
      <div class="actions">
        <input ref="picker" type="file" accept=".json,application/json" hidden :aria-label="t('Import JSON', 'Importuj JSON')" @change="importFile" />
        <button class="outline" :disabled="busy" @click="picker?.click()"><Upload />{{ t('Import', 'Importuj') }}</button>
        <button class="primary" :disabled="busy" @click="start('blank')"><Plus />{{ t('New flow', 'Nowy scenariusz') }}</button>
      </div>
    </div>
    <p v-if="!deleting && error" class="error" role="alert">{{ error }}</p>
    <section>
      <h2 class="template-title">{{ t('Start from an example', 'Zacznij od przykładu') }}</h2>
      <div class="template-grid">
        <button v-for="name in templates" :key="name" class="template panel" :disabled="busy" @click="start(name)">
          <div class="split">
            <div class="inline">
              <span class="tile-icon" :class="{ mint:name === 'water', peach:name === 'cheer' }">
                <Droplets v-if="name === 'water'" /><BadgeQuestionMark v-else-if="name === 'quiz'" /><PartyPopper v-else-if="name === 'cheer'" /><Dices v-else />
              </span>
              <strong>{{ templateName(name) }}</strong>
            </div>
            <ArrowRight />
          </div>
          <small>{{ descriptions(name) }}</small>
        </button>
      </div>
    </section>
    <LoadState :loaded="!!data" :failure="failure" @retry="reload" />
    <section v-if="data" class="panel">
      <h2>{{ t('Saved flows', 'Zapisane scenariusze') }}</h2>
      <p v-if="!data.flows.length" class="empty">{{ t('No saved flows. Open an example to explore the editor.', 'Brak zapisanych scenariuszy. Otwórz przykład, aby poznać edytor.') }}</p>
      <article v-for="item in data.flows" :key="item.id" class="split setting-row saved-flow">
        <div class="stack">
          <div class="inline"><Workflow /><h3>{{ item.label }}</h3></div>
          <div class="meta-line">
            <span><CircleCheckBig />{{ triggerTitle(item.trigger) }}</span>
            <span>{{ count(item.nodeCount, 'node') }}</span>
            <span>{{ date(item.updatedAt) }}</span>
          </div>
          <ScopeSummary :permissions="item.required" />
        </div>
        <div class="actions">
          <button class="tinted compact" :disabled="busy" @click="launch = item"><Play />{{ t('Run', 'Uruchom') }}</button>
          <button class="outline compact" :disabled="busy" @click="open(item)"><Pencil />{{ t('Edit','Edytuj') }}</button>
          <button class="icon" :disabled="busy" :aria-label="t('Export ', 'Eksportuj ') + item.label" @click="open(item,true)"><Download /></button>
          <button class="icon" :disabled="busy" :aria-label="t('Delete ', 'Usuń ') + item.label" @click="deleting = item; error = ''"><Trash2 /></button>
        </div>
      </article>
    </section>
    <RunHistory />
    <LaunchDialog v-if="launch" :flow="launch" @close="launch = undefined" @started="started" />
    <Modal v-if="deleting" :title="t('Delete flow?', 'Usunąć scenariusz?')" @close="deleting = undefined; error = ''">
      <div class="form-stack">
        <p><strong>{{ deleting.label }}</strong> · {{ t('The saved steps and run history will be removed. This cannot be undone.', 'Zapisane kroki i historia uruchomień zostaną usunięte. Nie można tego cofnąć.') }}</p>
        <p v-if="error" class="error" role="alert">{{ error }}</p>
        <button class="danger-fill" :disabled="busy" @click="remove">{{ t('Delete flow', 'Usuń scenariusz') }}</button>
      </div>
    </Modal>
  </div>
</template>
<style scoped>
.template-title { font-size:17px; margin-bottom:14px }
.template-grid { display:grid; gap:16px; grid-template-columns:repeat(auto-fit,minmax(min(224px,100%),1fr)) }
.template { display:flex; flex-direction:column; text-align:left; justify-content:start; align-items:stretch; gap:14px; padding:20px; font-size:16px; line-height:1.35 }
.template:hover { border-color:var(--accent); background:var(--surface) }
.template .split { gap:8px }
.template .split > svg { color:var(--muted) }
.saved-flow .stack { gap:12px }
.saved-flow .actions { gap:6px; flex-wrap:wrap }
@media (max-width:760px) {
  .template-grid { grid-template-columns:1fr; gap:10px }
  .template { gap:7px; padding:15px }
  .template .tile-icon { width:32px; height:32px; border-radius:10px }
  .template .tile-icon svg { width:18px; height:18px }
}
</style>
