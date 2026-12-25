import type { Definition, Step } from './graph'

export interface PreviewEntry {
  step: Step
  index: number
  options?: string[]
  selected?: number
  branch?: 'yes' | 'no'
  declined?: boolean
}
export interface Projection {
  path: PreviewEntry[]
  minWait: number
  maxWait: number
  invitations: number
  points: number
}

/** Describe a single path in a validated, immutable draft. No requests, timers or reward mutations. */
export function previewPath(definition: Definition, answers: ReadonlyMap<string, number>, decline = ''): Projection | undefined {
  const { nodes } = definition
  if (definition.version !== 1 || nodes.length > 24) return
  const entries = new Map(nodes.map((step, index) => [step.id, { step, index }]))
  const triggers = nodes.filter(step => step.type === 'trigger')
  if (triggers.length !== 1 || entries.size !== nodes.length) return
  const projection: Projection = { path: [], minWait: 0, maxWait: 0, invitations: 0, points: 0 }
  let previous: { index: number, correct?: boolean } | undefined
  let id = triggers[0].id
  // Consume each node at most once, even if a damaged response points back into its own path.
  while (entries.has(id)) {
    const current: PreviewEntry = entries.get(id)!
    entries.delete(id)
    projection.path.push(current)
    const { step } = current
    switch (step.type) {
      case 'end': return projection
      case 'trigger': break
      case 'delay':
        projection.minWait += step.seconds
        projection.maxWait += step.seconds
        break
      case 'random_delay':
        projection.minWait += step.min
        projection.maxWait += step.max
        break
      case 'action': {
        projection.invitations++
        if (decline === step.id) {
          current.declined = true
          return projection
        }
        const { kind, config } = step.interaction
        previous = undefined
        if (kind === 'points') projection.points += Number(config.amount)
        if (kind !== 'quiz' && kind !== 'choice') break
        if (!Array.isArray(config.options)) return
        const selected = answers.get(step.id) ?? (kind === 'quiz' ? Number(config.answer) : 0)
        if (!Number.isInteger(selected) || selected < 0 || selected >= config.options.length) return
        current.options = config.options
        current.selected = selected
        previous = { index: selected, correct: kind === 'quiz' ? selected === config.answer : undefined }
        break
      }
      case 'condition': {
        if (!previous) return
        const match = step.test === 'quiz_correct' ? previous.correct : previous.index === step.index
        if (match === undefined) return
        current.branch = match ? 'yes' : 'no'
        id = step[current.branch]
        continue
      }
      default: return
    }
    id = step.next
  }
}
