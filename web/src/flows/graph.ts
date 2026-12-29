import waterBreak from '../../../contracts/examples/water-break.json'
import taskCheer from '../../../contracts/examples/task-cheer.json'
import surprise from '../../../contracts/examples/surprise.json'
import quizBreak from '../../../contracts/examples/quiz-break.json'
import { example, newId, type Interaction, type Kind, type Locale } from '../models'

export type Trigger = 'manual' | 'task_completed'
export type Output = 'next' | 'yes' | 'no'
export type Step = { id: string, x: number, y: number } & (
  { type: 'trigger', event: Trigger, next: string }
  | { type: 'action', interaction: Interaction, next: string }
  | { type: 'delay', seconds: number, next: string }
  | { type: 'random_delay', min: number, max: number, next: string }
  | { type: 'condition', yes: string, no: string } & ({ test: 'quiz_correct' } | { test: 'coin_flip' } | { test: 'option', index: number })
  | { type: 'end' }
)
export type StepType = Step['type']
export interface Definition { version: 1, nodes: Step[] }
export interface Flow {
  id: string, label: string, revision: string, nodeCount: number, maxSeconds: number, trigger: Trigger,
  updatedAt: number, required: Kind[]
}
export interface Draft { id?: string, label: string, revision?: string, definition: Definition }
export interface Validation { definition: Definition, maxSeconds: number, trigger: Trigger, required: Kind[] }
export interface Run {
  id: string, flowId: string | null, label: string | null, peer: string, direction: 'incoming' | 'outgoing',
  createdAt: number, updatedAt: number, expiresAt: number, wakeAt: number, steps: number,
  nodeId: string | null, status: 'running' | 'completed' | 'cancelled' | 'failed' | 'expired',
  waiting: boolean, armed: boolean, reason: string | null,
}
export interface RunDetails extends Run {
  events: { nodeId: string | null, event: string, seconds?: number, occurredAt: number }[]
}
export type TemplateName = 'blank' | 'water' | 'quiz' | 'cheer' | 'surprise'
const templates: Record<Exclude<TemplateName, 'blank'>, Definition> = {
  water: waterBreak as Definition, quiz: quizBreak as Definition,
  cheer: taskCheer as Definition, surprise: surprise as Definition,
}
export function template(name: TemplateName, locale: Locale): Definition {
  if (name === 'blank') return {
    version: 1, nodes: [
      { id: 'start', type: 'trigger', event: 'manual', next: 'note', x: 0, y: 0 },
      { id: 'note', type: 'action', interaction: example('message',locale), next: 'finish', x: 242, y: 0 },
      { id: 'finish', type: 'end', x: 484, y: 0 },
    ],
  }
  const graph = structuredClone(templates[name])
  if (locale === 'pl') {
    for (const step of graph.nodes) {
      if (step.type !== 'action') continue
      const { kind } = step.interaction
      if (kind === 'overlay') step.interaction.config.text = 'Dasz radę!'
      if (kind === 'message') step.interaction.config.text = name === 'quiz'
        ? 'Merkury jest najbliżej. Dzięki za udział!' : 'Miłego dnia!'
      if (kind === 'quiz' || kind === 'task') step.interaction.config = example(kind, locale).config
    }
  }
  return graph
}
export function outputs(node: Step): Output[] {
  return node.type === 'end' ? [] : node.type === 'condition' ? ['yes','no'] : ['next']
}
export function target(node: Step, output: Output) {
  if (output === 'next') return 'next' in node ? node.next : ''
  return node.type === 'condition' ? node[output] : ''
}
export function connect(node: Step, output: Output, destination: string) {
  if (node.id === destination) return
  if (output === 'next') {
    if ('next' in node) node.next = destination
  } else if (node.type === 'condition') node[output] = destination
}
export const clipped = (n: number) => Math.min(10000, Math.max(-10000, Math.round(n)))
export function insert(nodes: Step[], source: Step, type: Exclude<StepType,'trigger'>, branch: Output, locale: Locale) {
  const edge = source.type === 'condition' ? branch : 'next'
  const next = target(source, edge)
  const base = { id: 'n' + newId().slice(0,12), x: clipped(source.x + 242), y: source.y }
  let created: Step
  switch (type) {
    case 'action': created = { ...base, type, next, interaction: example('message',locale) }; break
    case 'delay': created = { ...base, type, next, seconds: 5 }; break
    case 'random_delay': created = { ...base, type, next, min: 2, max: 8 }; break
    case 'condition': {
      const no = 'n' + newId().slice(0,12)
      nodes.push({ id: no, type: 'end', x: clipped(base.x + 242), y: clipped(base.y + 160) })
      created = { ...base, type, yes: next, no, ...(source.type === 'action' && source.interaction.kind === 'choice'
        ? { test: 'option', index: 0 } : source.type === 'action' && source.interaction.kind === 'quiz'
          ? { test: 'quiz_correct' } : { test: 'coin_flip' }) }
      break
    }
    case 'end': created = { ...base, type }; break
  }
  connect(source, edge, created.id)
  nodes.push(created)
  arrange(nodes)
  return created.id
}
export function remove(nodes: Step[], step: Step) {
  if (step.type === 'trigger') return
  for (const node of nodes) {
    for (const port of outputs(node)) {
      if (target(node,port) === step.id) connect(node,port,'next' in step ? step.next : '')
    }
  }
  const index = nodes.indexOf(step)
  if (index >= 0) nodes.splice(index, 1)
}

/** Deterministic columns, leaving incomplete/cyclic components visible while editing. */
export function arrange(nodes: Step[]) {
  const incoming = new Map(nodes.map(n => [n.id,0]))
  const depth = new Map(nodes.map(n => [n.id,0]))
  for (const n of nodes) for (const port of outputs(n)) {
    const id = target(n,port)
    if (incoming.has(id)) incoming.set(id, incoming.get(id)! + 1)
  }
  const queue = nodes.filter(n => !incoming.get(n.id))
  while (queue.length) {
    const node = queue.shift()!
    for (const port of outputs(node)) {
      const child = nodes.find(n => n.id === target(node,port))
      if (!child) continue
      depth.set(child.id, Math.max(depth.get(child.id)!, depth.get(node.id)! + 1))
      incoming.set(child.id, incoming.get(child.id)! - 1)
      if (!incoming.get(child.id)) queue.push(child)
    }
  }
  // Number steps in reading order. Keep sibling order stable when arranging again.
  nodes.sort((a,b) => depth.get(a.id)! - depth.get(b.id)!)
  for (const col of new Set(depth.values())) {
    const items = nodes.filter(n => depth.get(n.id) === col)
    items.forEach((n,i) => { n.x = col * 250; n.y = (i - (items.length - 1)/2) * 156 })
  }
}
