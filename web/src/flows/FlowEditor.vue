<script setup lang="ts">
import { computed, nextTick, onMounted, onUnmounted, ref, shallowRef, watch } from 'vue'
import { onBeforeRouteLeave } from 'vue-router'
import { ArrowLeft, CheckCheck, Download, Eye, Plus, Redo2, Save, Trash2, Undo2 } from '@lucide/vue'
import { api, ApiError, useTask } from '../api'
import { language, t } from '../localization'
import { example, kinds, modules, type Kind } from '../models'
import { notify } from '../state'
import InteractionFields from '../components/InteractionFields.vue'
import Modal from '../components/Modal.vue'
import FlowCanvas from './FlowCanvas.vue'
import FlowPreview from './FlowPreview.vue'
import { arrange, connect, insert, outputs, remove, target, type Draft, type Output, type Step, type StepType, type Validation } from './graph'
import { nodeTitle, portTitle, stepIcon, stepTitle, taskNote, triggerTitle } from './labels'
import { download } from './transfer'

const props = defineProps<{ initial: Draft }>()
const emit = defineEmits<{ close: [], saved: [value: Draft] }>()
const { busy, error, run } = useTask()
const state = ref<Draft>(JSON.parse(JSON.stringify(props.initial)))
const nodes = computed(() => state.value.definition.nodes)
const selectedId = ref(nodes.value.find(s => s.type === 'trigger')!.id)
const selected = computed(() => nodes.value.find(s => s.id === selectedId.value) ?? nodes.value[0])
const branch = ref<Output>('yes')
const addable: Exclude<StepType,'trigger'>[] = ['action', 'delay', 'random_delay', 'condition', 'end']
const canvas = ref<InstanceType<typeof FlowCanvas>>()
const valid = ref('')
const preview = ref<Validation>()
const previewButton = ref<HTMLButtonElement>()
async function backToEditor() {
  preview.value = undefined
  await nextTick()
  previewButton.value?.focus()
}
const saved = ref(JSON.stringify(state.value))
const changes = ref<string[]>([])
const undone = ref<string[]>([])
const serialized = computed(() => JSON.stringify(state.value))
let restoring = false
watch(serialized, (_current,before) => {
  error.value = valid.value = ''
  if (restoring) { restoring = false; return }
  if (before) changes.value = [...changes.value.slice(-39), before]
  undone.value = []
})
function undo(forward: boolean) {
  const snapshot = (forward ? undone : changes).value.pop()
  if (!snapshot) return
  const destination = forward ? changes : undone
  destination.value.push(serialized.value)
  restoring = true
  state.value = JSON.parse(snapshot)
  selectedId.value = selected.value.id
}
function select(id: string) {
  selectedId.value = id
  branch.value = 'yes'
}
function chooseStep(id: string) {
  select(id)
  void canvas.value?.focusSelected()
}
function link(id: string, port: Output, destination: string) {
  const source = nodes.value.find(n => n.id === id)
  if (source) connect(source,port,destination)
}
function arrangeGraph() {
  arrange(nodes.value)
  void canvas.value?.fit()
}
function canAdd(type: Exclude<StepType,'trigger'>) {
  const node = selected.value
  const port = node.type === 'condition' ? branch.value : 'next'
  return node.type !== 'end' && nodes.value.length + (type === 'condition' ? 2 : 1) <= 24
    && (type !== 'end' || !target(node,port))
    && (type !== 'action' || nodes.value.filter(s => s.type === 'action').length < 12)
}
function add(type: Exclude<StepType,'trigger'>) {
  if (!canAdd(type)) return
  select(insert(nodes.value, selected.value, type, branch.value, language.value))
  void canvas.value?.fit()
}
function discard() {
  const item = selected.value
  const parent = nodes.value.find(s => outputs(s).some(p => target(s,p) === item.id))
  remove(nodes.value, item)
  select(parent?.id ?? nodes.value[0].id)
  arrangeGraph()
}
function changeKind(kind: Kind) {
  if (selected.value.type === 'action') selected.value.interaction = example(kind,language.value)
}
function changeTest(value: string) {
  const step = selected.value
  if (step.type !== 'condition') return
  const { id,x,y,yes,no } = step
  nodes.value[nodes.value.indexOf(step)] = {
    id,x,y,yes,no,type:'condition', ...(value === 'option' ? { test: 'option', index:0 } : value === 'coin_flip' ? { test:'coin_flip' } : { test:'quiz_correct' }),
  }
}
function check(mode: 'validate' | 'preview' | 'export' | 'save') {
  void run(async () => {
    valid.value = ''
    const snapshot = serialized.value
    const { definition, label, revision, id } = state.value
    for (const step of definition.nodes) {
      if (outputs(step).some(o => !target(step,o))) {
        select(step.id)
        throw new ApiError('missing_node')
      }
    }
    try {
      if (mode === 'save') {
        const response = await api<Draft>(id ? '/flows/' + id : '/flows', id ? 'PUT' : 'POST',
          { definition, label, ...(id && { revision }) })
        saved.value = snapshot
        notify(t('Flow saved.', 'Scenariusz zapisany.'))
        emit('saved',response)
        return
      }
      const result = await api<Validation>('/flows/validate', 'POST', { definition })
      if (snapshot !== serialized.value) return
      if (mode === 'preview') {
        preview.value = result
        return
      }
      if (mode === 'export') download(result.definition, label)
      valid.value = t('Valid flow', 'Poprawny scenariusz') + ' · ' + Math.ceil(result.maxSeconds / 60) + ' ' + t('min maximum', 'min maksymalnie')
    } catch (e) {
      if (e instanceof ApiError && e.field && nodes.value.some(n => n.id === e.field)) select(e.field)
      throw e
    }
  })
}
// Keep live updates and Emergency stop usable while deciding about an unsaved draft.
const leaveDecision = shallowRef<(discard: boolean) => void>()
function confirmLeave(): boolean | Promise<boolean> {
  if (busy.value || leaveDecision.value) return false
  if (saved.value === serialized.value) return true
  return new Promise(resolve => { leaveDecision.value = resolve })
}
function decideLeave(discard: boolean) {
  const answer = leaveDecision.value
  leaveDecision.value = undefined
  answer?.(discard)
}
async function backToFlows() {
  if (await confirmLeave()) emit('close')
}
function beforeUnload(event: BeforeUnloadEvent) {
  if (saved.value !== serialized.value) event.preventDefault()
}
onMounted(() => window.addEventListener('beforeunload',beforeUnload))
onUnmounted(() => {
  decideLeave(false)
  window.removeEventListener('beforeunload',beforeUnload)
})
onBeforeRouteLeave(to => to.path === '/login' || confirmLeave())
</script>

<template>
  <Modal v-if="leaveDecision" :title="t('Discard changes?', 'Odrzucić zmiany?')" @close="decideLeave(false)">
    <div class="form-stack">
      <p>{{ t('You have unsaved changes to this flow. Leaving will discard them.',
        'Masz niezapisane zmiany w tym scenariuszu. Po wyjściu zostaną utracone.') }}</p>
      <div class="modal-actions">
        <button class="outline" autofocus @click="decideLeave(false)">{{ t('Keep editing', 'Edytuj dalej') }}</button>
        <button class="danger-fill" @click="decideLeave(true)">{{ t('Discard changes', 'Odrzuć zmiany') }}</button>
      </div>
    </div>
  </Modal>
  <FlowPreview v-if="preview" :label="state.label" :validated="preview" @close="backToEditor" />
  <div v-else class="page-stack editor">
    <div class="split editor-header">
      <div class="inline">
        <button class="outline icon" :aria-label="t('Back to flows', 'Wróć do scenariuszy')" @click="backToFlows"><ArrowLeft /></button>
        <h1>{{ t('Flow editor', 'Edytor scenariuszy') }}</h1>
      </div>
      <div class="actions">
        <button class="outline compact" :disabled="busy" @click="check('export')"><Download />{{ t('Export', 'Eksportuj') }}</button>
        <button class="outline compact" :disabled="busy" @click="check('validate')"><CheckCheck />{{ t('Validate','Sprawdź') }}</button>
        <button ref="previewButton" class="outline compact" :disabled="busy" @click="check('preview')"
          :title="t('Validate this draft and explore possible paths','Sprawdź szkic i prześledź możliwe ścieżki')"><Eye />{{ t('Preview','Podgląd') }}</button>
        <button class="primary" :disabled="busy || !state.label.trim()" @click="check('save')"><Save />{{ t('Save flow', 'Zapisz scenariusz') }}</button>
      </div>
    </div>
    <div class="panel board" :class="{ saving: busy }">
      <div class="editor-tools">
        <label class="field flow-title">
          <span class="sr">{{ t('Flow name', 'Nazwa scenariusza') }}</span>
          <input v-model="state.label" :disabled="busy" maxlength="60" required :placeholder="t('Flow name','Nazwa scenariusza')" />
        </label>
        <div class="inline">
          <button class="icon" :disabled="!changes.length || busy" :aria-label="t('Undo','Cofnij')" :title="t('Undo','Cofnij')" @click="undo(false)"><Undo2 /></button>
          <button class="icon" :disabled="!undone.length || busy" :aria-label="t('Redo','Ponów')" :title="t('Redo','Ponów')" @click="undo(true)"><Redo2 /></button>
          <small>{{ nodes.length }} / 24</small>
        </div>
        <div class="actions toolbox">
          <button v-for="type in addable" :key="type" class="compact tinted" :disabled="busy || !canAdd(type)"
            :aria-label="t('Add ', 'Dodaj ') + nodeTitle(type)" @click="add(type)">
            <component :is="stepIcon(type)" />{{ nodeTitle(type) }}<Plus />
          </button>
        </div>
      </div>
      <p v-if="error" class="error" role="alert">{{ error }}</p>
      <p v-if="valid" class="notice" role="status">{{ valid }}</p>
      <div class="board-body">
        <FlowCanvas ref="canvas" :nodes="nodes" :selected="selected.id" @select="select" @link="link" @arrange="arrangeGraph" />
        <fieldset class="inspector form-stack" :disabled="busy">
          <div class="split">
            <h2>{{ t('Step settings', 'Ustawienia kroku') }}</h2>
            <button v-if="selected.type !== 'trigger'" class="danger icon" :aria-label="t('Delete step','Usuń krok')" :title="t('Delete step','Usuń krok')" @click="discard"><Trash2 /></button>
          </div>
          <label class="field">
            {{ t('Selected step', 'Wybrany krok') }}
            <select :value="selected.id" @change="chooseStep(($event.target as HTMLSelectElement).value)">
              <option v-for="(node,i) in nodes" :key="node.id" :value="node.id">{{ i+1 }} · {{ stepTitle(node) }}</option>
            </select>
          </label>
          <div :key="selected.id" class="form-stack">
            <template v-if="selected.type === 'trigger'">
              <label class="field">{{ t('Trigger', 'Wyzwalacz') }}
                <select v-model="selected.event">
                  <option value="manual">{{ triggerTitle('manual') }}</option><option value="task_completed">{{ triggerTitle('task_completed') }}</option>
                </select>
              </label>
              <small>{{ selected.event === 'manual' ? t('Begin when you run this flow.', 'Zacznij po uruchomieniu scenariusza.') : taskNote() }}</small>
            </template>
            <template v-else-if="selected.type === 'action'">
              <label class="field">{{ t('Interaction type', 'Typ interakcji') }}
                <select :value="selected.interaction.kind" @change="changeKind(($event.target as HTMLSelectElement).value as Kind)">
                  <option v-for="kind in kinds" :key="kind" :value="kind">{{ modules[kind].title[language] }}</option>
                </select>
              </label>
              <InteractionFields :key="selected.interaction.kind" v-model="selected.interaction" />
              <small>{{ t('Waits for completion. Dismissing an interaction ends the flow.', 'Czeka na ukończenie. Zamknięcie interakcji kończy scenariusz.') }}</small>
            </template>
            <label v-else-if="selected.type === 'delay'" class="field">{{ t('Wait in seconds', 'Czekaj (sekundy)') }}
              <input v-model.number="selected.seconds" type="number" min="1" max="600" required />
            </label>
            <div v-else-if="selected.type === 'random_delay'" class="field-row">
              <label class="field">{{ t('Minimum (s)', 'Minimum (s)') }}<input v-model.number="selected.min" type="number" min="1" max="599" required /></label>
              <label class="field">{{ t('Maximum (s)', 'Maksimum (s)') }}<input v-model.number="selected.max" type="number" :min="selected.min + 1" max="600" required /></label>
            </div>
            <template v-else-if="selected.type === 'condition'">
              <label class="field">{{ t('Branch based on', 'Wybór ścieżki') }}
                <select :value="selected.test" @change="changeTest(($event.target as HTMLSelectElement).value)">
                  <option value="coin_flip">{{ t('Surprise · 50/50', 'Niespodzianka · 50/50') }}</option>
                  <option value="quiz_correct">{{ t('Correct quiz answer?', 'Poprawna odpowiedź w quizie?') }}</option>
                  <option value="option">{{ t('Selected option?', 'Wybrana opcja?') }}</option>
                </select>
              </label>
              <small v-if="selected.test === 'coin_flip'">{{ t('Each run picks A or B with equal probability. Edit both paths below.', 'Każde uruchomienie losuje A lub B z równą szansą. Ustaw obie ścieżki poniżej.') }}</small>
              <label v-if="selected.test === 'option'" class="field">{{ t('Option number', 'Numer opcji') }}
                <select v-model="selected.index"><option v-for="i in 5" :key="i" :value="i-1">{{ i }}</option></select>
              </label>
              <label class="field">{{ t('Insert new nodes on', 'Dodaj nowe węzły na ścieżce') }}
                <select v-model="branch"><option value="yes">{{ portTitle('yes', selected) }}</option><option value="no">{{ portTitle('no', selected) }}</option></select>
              </label>
            </template>
            <small v-else>{{ t('The flow finishes here. Select an earlier step to add more actions.', 'Scenariusz kończy się tutaj. Wybierz wcześniejszy krok, aby dodać akcje.') }}</small>
            <label v-for="port in outputs(selected)" :key="port" class="field">
              {{ portTitle(port, selected) }}
              <select :value="target(selected,port)" @change="link(selected.id, port, ($event.target as HTMLSelectElement).value)">
                <option value="">{{ t('Unconnected','Brak połączenia') }}</option>
                <template v-for="(other,i) in nodes" :key="other.id">
                  <option v-if="other.id !== selected.id && other.type !== 'trigger'" :value="other.id">{{ i+1 }} · {{ stepTitle(other) }}</option>
                </template>
              </select>
            </label>
          </div>
        </fieldset>
      </div>
      <div class="board-foot">
        <small>{{ t('Select a step, then add a node after it. Drag handles to connect steps or choose a destination in Step settings.', 'Wybierz krok, a potem dodaj za nim węzeł. Przeciągnij uchwyty, aby połączyć kroki lub wybierz cel w ustawieniach kroku.') }}</small>
        <small>{{ t('12 actions · 2 hours max', 'Do 12 akcji i 2 godzin') }}</small>
      </div>
    </div>
    <small v-if="state.id">{{ t('Changes apply to future runs. A running flow keeps the original steps.', 'Zmiany dotyczą przyszłych uruchomień. Trwający scenariusz zachowuje pierwotne kroki.') }}</small>
  </div>
</template>
<style scoped>
.editor { gap:18px }
.editor-header,.editor-tools,.board-foot { display:flex; flex-wrap:wrap; align-items:center; gap:12px; justify-content:space-between }
.editor h1 { font-size:26px }
.editor .panel.board { padding:0; overflow:hidden }
.editor-tools,.board-foot { padding:15px 19px }
.editor-tools { border-bottom:1px solid var(--line) }
.editor-tools .inline { gap:2px }
.editor-tools .inline small { margin-left:6px }
.editor-tools .icon { min-width:35px; min-height:35px }
.toolbox { gap:7px; width:100% }
.toolbox button { gap:6px; padding:7px 10px }
.toolbox button svg { width:16px; height:16px }
.toolbox button svg:last-child { width:14px; height:14px }
.flow-title { width:min(340px,100%) }
.editor-tools .flow-title input { border:1px solid var(--line); font-size:17px; font-weight:750; padding:8px 12px; min-height:40px }
.board :is(.notice,.error) { border-radius:0 }
.board-body { display:grid; grid-template-columns:minmax(0,1fr) clamp(284px,24vw,348px); height:clamp(560px,66vh,820px) }
.saving .board-body { pointer-events:none; opacity:.72 }
.inspector { padding:20px; overflow-y:auto; border-left:1px solid var(--line); gap:16px }
.inspector .form-stack { gap:16px }
.inspector h2 { font-size:17px }
.inspector .icon { min-width:32px; min-height:32px; padding:6px }
.inspector .icon svg { width:16px; height:16px }
.inspector .field-row { grid-template-columns:repeat(2,minmax(0,1fr)); gap:10px }
.board-foot { border-top:1px solid var(--line) }
.board-foot small { font-size:12px }
@media (max-width:780px) {
  .board-body { grid-template-columns:1fr; height:auto }
  .inspector { border-left:0; border-top:1px solid var(--line) }
  .editor-tools,.board-foot { padding:13px }
  .editor-tools .flow-title { flex:1; min-width:145px }
  .editor-tools .inline small { display:none }
  .editor-header .actions { width:100%; display:grid; grid-template-columns:repeat(2,minmax(0,1fr)); gap:7px }
  .editor-header .actions button { padding:9px; font-size:13px; gap:6px }
  .toolbox button { font-size:12px }
}
</style>
