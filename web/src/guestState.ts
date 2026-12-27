import { isLive, kinds, modules, poolOptions, validScope, type GuestPanel, type Kind, type RequestSummary } from './models'

const id = (v: unknown) => typeof v === 'string' && /^[a-f0-9]{32}$/.test(v)
const integer = (v: unknown, min: number, max = Number.MAX_SAFE_INTEGER) =>
  typeof v === 'number' && Number.isSafeInteger(v) && v >= min && v <= max
const fields = (v: unknown, allowed: string[]): v is Record<string, unknown> =>
  !!v && typeof v === 'object' && !Array.isArray(v) && Object.keys(v).every(key => allowed.includes(key))
const kind = (v: unknown): v is Kind => typeof v === 'string' && kinds.some(k => k === v)
const statuses = ['requested', 'accepted', 'executing', 'completed', 'cancelled', 'rejected', 'expired']

function validResult(value: unknown, type: Kind, randomized: boolean) {
  if (!fields(value, ['index', 'correct', 'count', 'awarded', 'selected'])) return false
  const size = Object.keys(value).length
  if (randomized) return size === 1 && value.selected === type
  switch (type) {
    case 'choice': return size === 1 && integer(value.index, 0, modules.choice.fields.options.max! - 1)
    case 'quiz': return size === 2 && integer(value.index, 0, modules.quiz.fields.options.max! - 1) && typeof value.correct === 'boolean'
    case 'click': return size === 1 && integer(value.count, modules.click.fields.target.min!, modules.click.fields.target.max)
    case 'points': return size === 1 && integer(value.awarded, modules.points.fields.amount.min!, modules.points.fields.amount.max)
    default: return size === 0
  }
}

function summary(value: unknown): value is RequestSummary {
  if (!fields(value, ['id', 'kind', 'randomized', 'status', 'reason', 'result', 'deadline', 'createdAt', 'updatedAt'])) return false
  if (!id(value.id) || !kind(value.kind) || value.kind === 'random' || typeof value.randomized !== 'boolean' ||
      (value.randomized && !poolOptions.includes(value.kind)) ||
      typeof value.status !== 'string' || !statuses.includes(value.status) ||
      !integer(value.createdAt, 1) || !integer(value.updatedAt, 1) || !integer(value.deadline, 1) ||
      !(value.reason === null || (typeof value.reason === 'string' && /^[a-z_]{1,64}$/.test(value.reason)))) return false
  return value.status === 'completed' ? validResult(value.result, value.kind, value.randomized) : value.result === null
}

// Both HTTP and v1 socket reads feed the same UI. A visit can shrink in scope,
// but cannot switch identity, gain access or restore an exhausted link.
export function validGuestState(v: unknown, previous?: GuestPanel): v is GuestPanel {
  if (!fields(v, ['sessionId', 'permissions', 'online', 'expiresAt', 'singleUse', 'used', 'remainingUses', 'maxRequests',
    'maxConcurrent', 'requests', 'role']) || ('role' in v && v.role !== 'guest') ||
      !id(v.sessionId) || !integer(v.expiresAt, 1) || !integer(v.maxRequests, 1, 20) || !integer(v.maxConcurrent, 1, 3) ||
      typeof v.online !== 'boolean' || typeof v.singleUse !== 'boolean' || typeof v.used !== 'boolean' ||
      (v.remainingUses !== null && !integer(v.remainingUses, 0, 1000)) || v.used !== (v.remainingUses === 0) ||
      (v.singleUse && (v.maxRequests !== 1 || v.maxConcurrent !== 1 || v.remainingUses !== (v.used ? 0 : 1)))) return false
  const { permissions, requests } = v
  if (!Array.isArray(permissions) || permissions.length > kinds.length || !permissions.every(kind) ||
      new Set(permissions).size !== permissions.length || !validScope(permissions) ||
      !Array.isArray(requests) || requests.length > 15 || !requests.every(summary) ||
      new Set(requests.map(r => r.id)).size !== requests.length) return false
  if (previous && (previous.sessionId !== v.sessionId || previous.singleUse !== v.singleUse ||
      previous.maxConcurrent !== v.maxConcurrent || previous.maxRequests !== v.maxRequests ||
      Number(v.expiresAt) > previous.expiresAt || (previous.used && !v.used) ||
      (previous.remainingUses !== null && (v.remainingUses === null || Number(v.remainingUses) > previous.remainingUses)) ||
      permissions.some(k => !previous.permissions.includes(k)))) return false
  const active = requests.filter(isLive)
  return active.length <= Number(v.maxConcurrent) && active.every(r =>
    permissions.includes(r.kind) && (!r.randomized || permissions.includes('random')))
}
