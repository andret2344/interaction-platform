<script setup lang="ts">
import { computed, nextTick, onMounted, onUnmounted, ref, shallowRef, watch } from 'vue'
import { Background, Handle, MarkerType, Position, VueFlow, type Connection, type Edge, type Node, type NodeChangeset, type FitViewOptions } from '@xyflow/vue'
import '@xyflow/vue/style.css'
import { Focus, Maximize, Minus, MoveHorizontal, MoveVertical, Plus, Workflow } from '@lucide/vue'
import { dark, t } from '../localization'
import { inFile, onCanvas, preferVertical } from './layout'
import { outputs, target, type Step, type Output } from './graph'
import { iconFor, nodeTitle, portTitle, stepTitle } from './labels'

type CanvasNode = Node<{ step: Step, order: number },'step'>
const props = defineProps<{ nodes: Step[], selected: string }>()
const emit = defineEmits<{ select: [id: string], link: [source: string, port: Output, destination: string], arrange: [] }>()
const display = shallowRef<CanvasNode[]>([])
const surface = ref<HTMLDivElement>()
const portrait = ref(false)
const ready = ref(false)
const manual = ref(false)
let lastWidth = 0
// Re-evaluate the layout when the canvas width changes, never during a drag or text edit.
const observer = new ResizeObserver(([entry]) => {
  const { width, height } = entry.contentRect
  if (!width || !height || Math.abs(width - lastWidth) < 1) return
  lastWidth = width
  if (!manual.value) portrait.value = preferVertical(props.nodes,width,height)
  if (ready.value) void fit()
  ready.value = true
})
onMounted(() => observer.observe(surface.value!))
onUnmounted(() => observer.disconnect())
const rotateTitle = computed(() => portrait.value ? t('Read left to right','Czytaj od lewej') : t('Read top to bottom','Czytaj od góry'))
function rotate() {
  manual.value = true
  portrait.value = !portrait.value
}
const view = shallowRef<{ fitView: (options: FitViewOptions<CanvasNode>) => unknown, zoomIn: () => unknown, zoomOut: () => unknown }>()
const fitOptions = computed<FitViewOptions<CanvasNode>>(() => ({
  padding: { top:'14px', bottom:'72px', left:'14px', right:'14px' }, maxZoom: 1.24,
}))
const labels = computed(() => ({
  'node.a11yDescription.default': t('Select with Enter or Space. Use arrow keys to move the selected step.',
    'Wybierz klawiszem Enter lub spacją. Przesuwaj wybrany krok za pomocą strzałek.'),
  'node.a11yDescription.ariaLiveMessage': ({x,y}:{x:number,y:number}) => t('Position', 'Pozycja') + ' ' + x + ', ' + y,
  'handle.ariaLabel': t('Connection point', 'Punkt połączenia'),
}))
watch([portrait, () => props.nodes.map(n => [n.id, n.x, n.y, stepTitle(n)])], () => {
  const selectedIds = new Set(display.value.filter(n => n.selected).map(n => n.id))
  display.value = props.nodes.map((step,i) => ({
    id: step.id, type: 'step', data: { step, order: i+1 }, ariaLabel: (i+1) + '. ' + stepTitle(step),
    position: onCanvas(step,portrait.value),
    selected: selectedIds.has(step.id), deletable: false, focusable: true, dragHandle: '.step-content',
  }))
}, { immediate: true })
const edges = shallowRef<Edge[]>([])
watch(() => props.nodes.flatMap(node => outputs(node).flatMap(port => {
  const end = target(node,port)
  if (!props.nodes.some(n => n.id === end)) return []
  const color = port === 'no' ? 'var(--warn)' : port === 'yes' ? 'var(--good)' : 'var(--accent)'
  return [{
    id: node.id + ':' + port, source: node.id, sourceHandle: port, target: end, type: 'default',
    style: { stroke: color, strokeWidth: 2.2 }, markerEnd: { type: MarkerType.ArrowClosed, color, width: 15, height: 15 },
    ariaLabel: stepTitle(node) + ' · ' + portTitle(port, node) + ' → ' + end, selectable: false,
  }]
})), next => { edges.value = next }, { immediate: true })
function wire(event: Connection) {
  const node = props.nodes.find(n => n.id === event.source)
  const port = event.sourceHandle as Output
  if (node && outputs(node).includes(port) && props.nodes.some(n => n.id === event.target && n.type !== 'trigger'))
    emit('link', node.id, port, event.target)
}
function changed(changes: NodeChangeset<CanvasNode>) {
  for (const change of changes) {
    if (change.type === 'select' && change.selected) emit('select',change.id)
    if (change.type !== 'position' || change.dragging || !change.position) continue
    const node = props.nodes.find(s => s.id === change.id)
    if (!node) continue
    Object.assign(node, inFile(change.position,portrait.value))
  }
}
async function fit() {
  await nextTick()
  void view.value?.fitView(fitOptions.value)
}
async function focusSelected() {
  await nextTick()
  void view.value?.fitView({ ...fitOptions.value, nodes:[{ id: props.selected }] })
}
defineExpose({ fit, focusSelected })
</script>
<template>
  <div ref="surface" class="flow-canvas" :class="{ portrait }">
    <VueFlow v-if="ready" :key="String(portrait)" v-model:nodes="display" v-model:edges="edges" :delete-key-code="null" :min-zoom=".12" :max-zoom="2.4"
      :color-mode="dark ? 'dark' : 'light'" :fit-view-options="fitOptions" fit-view
      :aria-label-config="labels" :zoom-on-double-click="false" :nodes-connectable="true" :edges-focusable="false"
      @init="view = $event" @connect="wire" @node-click="emit('select',$event.node.id)" @nodes-change="changed">
      <Background :gap="20" :size="1.45" color="var(--edge)" />
      <template #node-step="{ data }">
        <div :class="['flow-step', data.step.type, { chosen: data.step.id === selected }]">
          <Handle role="img" aria-hidden="true" v-if="data.step.type !== 'trigger'" type="target" :position="portrait ? Position.Top : Position.Left" />
          <div class="step-content" @click="emit('select',data.step.id)">
            <span class="step-symbol"><component :is="iconFor(data.step)" /></span>
            <div class="step-text">
              <small>{{ data.order }} · {{ nodeTitle(data.step.type) }}</small>
              <strong>{{ stepTitle(data.step) }}</strong>
            </div>
          </div>
          <template v-if="data.step.type === 'condition'">
            <span class="fork fork-yes">{{ portTitle('yes', data.step) }}</span>
            <span class="fork fork-no">{{ portTitle('no', data.step) }}</span>
            <Handle role="img" aria-hidden="true" id="yes" type="source" :position="portrait ? Position.Bottom : Position.Right" :style="{ [portrait ? 'left' : 'top']: '24%', background: 'var(--good)' }" />
            <Handle role="img" aria-hidden="true" id="no" type="source" :position="portrait ? Position.Bottom : Position.Right" :style="{ [portrait ? 'left' : 'top']: '76%', background: 'var(--warn)' }" />
          </template>
          <Handle role="img" aria-hidden="true" v-else-if="data.step.type !== 'end'" id="next" type="source" :position="portrait ? Position.Bottom : Position.Right" />
        </div>
      </template>
    </VueFlow>
    <div class="canvas-tools">
      <button type="button" class="icon" :title="t('Zoom out','Oddal')" :aria-label="t('Zoom out','Oddal')" @click="view?.zoomOut()"><Minus /></button>
      <button type="button" class="icon" :title="t('Zoom in','Przybliż')" :aria-label="t('Zoom in','Przybliż')" @click="view?.zoomIn()"><Plus /></button>
      <button type="button" class="icon" :title="t('Fit to view', 'Dopasuj widok')" :aria-label="t('Fit to view', 'Dopasuj widok')" @click="fit"><Maximize /></button>
      <button type="button" class="icon" :title="t('Zoom to selection','Powiększ wybrany krok')" :aria-label="t('Zoom to selection','Powiększ wybrany krok')" @click="focusSelected"><Focus /></button>
      <button type="button" class="icon" :title="rotateTitle" :aria-label="rotateTitle" @click="rotate"><MoveHorizontal v-if="portrait" /><MoveVertical v-else /></button>
      <button type="button" class="icon" :title="t('Arrange nodes','Uporządkuj węzły')" :aria-label="t('Arrange nodes','Uporządkuj węzły')" @click="emit('arrange')"><Workflow /></button>
    </div>
  </div>
</template>
<style scoped>
.flow-canvas { position:relative; height:100%; min-width:0; min-height:460px; overflow:hidden; background:var(--bg) }
.flow-canvas :deep(.vue-flow) {
  --xy-background-color:var(--bg); --xy-handle-border-color:var(--surface);
  --xy-connectionline-stroke:var(--accent); --xy-connectionline-stroke-width:2px;
  --xy-handle-background-color:var(--accent); --xy-node-boxshadow-selected:none;
}
.flow-canvas :deep(.vue-flow__attribution) { background:var(--surface); padding:4px 8px; border-radius:10px 0 0 0 }
.flow-canvas :deep(.vue-flow__attribution a) { color:var(--muted); font-size:11px; opacity:1 }
.flow-canvas :deep(.vue-flow__node-step) { border:0; background:none; border-radius:17px }
.flow-canvas :deep(.vue-flow__handle) { width:13px; height:13px; border-width:2px; box-shadow:0 0 0 1px var(--edge) }
.flow-step { width:186px; background:var(--surface); color:var(--ink); box-shadow:0 4px 14px #1315340e;
  border:1.5px solid var(--edge); border-radius:17px; position:relative }
.flow-step.chosen,.flow-step:hover { border-color:var(--accent); box-shadow:0 0 0 3px color-mix(in srgb,var(--accent),transparent 82%) }
.step-content { display:flex; align-items:center; gap:11px; height:84px; padding:0 15px; cursor:grab }
.step-content:active { cursor:grabbing }
.step-symbol { display:grid; place-items:center; width:36px; height:36px; flex:none; border-radius:11px; color:var(--accent); background:var(--tint) }
.trigger .step-symbol { color:var(--good); background:var(--green-bg) }
.delay .step-symbol,.random_delay .step-symbol { background:#e2f1ff; color:#215d93 }
.condition .step-symbol { background:var(--warn-bg); color:var(--warn) }
.end .step-symbol { background:var(--surface2); color:var(--muted) }
.step-text { display:flex; flex-direction:column; gap:4px; min-width:0 }
.step-text strong { font-size:15px; letter-spacing:-.03em; line-height:1.24 }
.step-text small { font-size:12px; font-weight:650; line-height:1.3 }
.condition .step-content { padding-right:34px }
.fork { position:absolute; right:10px; font-size:11px; font-weight:800; line-height:1; transform:translateY(-50%) }
.fork-yes { top:24%; color:var(--good) }
.fork-no { top:76%; color:var(--warn) }
.portrait .condition .step-content { padding:0 12px 12px }
.portrait .fork { top:auto; right:auto; bottom:10px; transform:translateX(-50%) }
.portrait .fork-yes { left:24% }
.portrait .fork-no { left:76% }
.canvas-tools { position:absolute; bottom:16px; left:16px; display:flex; gap:1px; border:1px solid var(--line); padding:3px;
  background:var(--surface); border-radius:13px; box-shadow:var(--shadow); z-index:2 }
.canvas-tools button { border-radius:9px; min-width:36px; min-height:36px; padding:7px }
.canvas-tools svg { width:17px; height:17px }
@media (max-width:780px) { .flow-canvas { min-height:410px; height:56vh; max-height:560px } }
@media (max-width:650px) { .flow-canvas { height:clamp(465px,64vh,640px); max-height:none } .canvas-tools { left:12px; bottom:25px } }
</style>
