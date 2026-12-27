import catalog from '../../contracts/catalog.v1.json'
import type { Component } from 'vue'
import {
  AlarmClock, BadgeQuestionMark, CircleCheckBig, ClipboardList, Dices, Focus, HandHeart,
  Keyboard, MessageCircle, MousePointerClick, PanelsTopLeft, PartyPopper, Volume2,
} from '@lucide/vue'

export type Locale = 'en' | 'pl'
export type Accent = 'violet' | 'forest' | 'ocean'
export type Label = Record<Locale, string>
export type Kind = keyof typeof catalog.interactions
export type Field = {
  type: string
  label: Label
  min?: number
  max?: number
  options?: string[]
  maxLength?: number
}
export type Configuration = Record<string, string | number | string[]>
export interface Interaction {
  kind: Kind
  config: Configuration
  duration: number
}
export interface Module {
  title: Label
  description: Label
  category: string
  duration: { min: number, max: number, default: number }
  fields: Record<string, Field>
  examples: Record<Locale, Configuration>
}
export const modules: Record<Kind, Module> = catalog.interactions
export const kinds = Object.keys(modules) as Kind[]
export const poolOptions = catalog.interactions.random.fields.pool.options as Kind[]
export const icons: Record<Kind, Component> = {
  message: MessageCircle, overlay: PanelsTopLeft, sound: Volume2, reaction: PartyPopper,
  typing: Keyboard, countdown: AlarmClock, quiz: BadgeQuestionMark, click: MousePointerClick,
  choice: CircleCheckBig, task: ClipboardList, points: HandHeart, random: Dices, focus: Focus,
}
export function example(kind: Kind, locale: Locale, allowed = kinds): Interaction {
  const definition = modules[kind]
  const config = structuredClone(definition.examples[locale])
  if (kind === 'random') config.pool = poolOptions.filter(k => allowed.includes(k))
  return { kind, config, duration: definition.duration.default }
}
export function validScope(permissions: Kind[]) {
  return !permissions.includes('random') || poolOptions.filter(k => permissions.includes(k)).length >= 2
}
export function permitsDraft(draft: Interaction, allowed: Kind[]) {
  if (!allowed.includes(draft.kind)) return false
  const pool = draft.config.pool
  return draft.kind !== 'random' || (Array.isArray(pool) && pool.every(option => allowed.some(k => k === option)))
}
export function selectable(permissions: Kind[], rewards: boolean) {
  const result = kinds.filter(k => permissions.includes(k) && (k !== 'points' || rewards))
  return validScope(result) ? result : result.filter(k => k !== 'random')
}
export type Availability = 'online' | 'away' | 'dnd' | 'offline'
export interface Device {
  availability: Availability
  stopped: boolean
  linksBlocked: boolean
  id: string
  label: string
  permissions: Kind[]
  online: boolean
  lastSeen: number
  createdAt: number
  expiresAt: number
}
export interface Session {
  id: string
  label: string
  createdAt: number
  expiresAt: number
}
export interface Profile {
  id: string
  handle: string
  displayName: string
  paused: boolean
  linksSuspended: boolean
  safetyRevision: number
  rewardsEnabled: boolean
  locale: Locale
  devices: Device[]
  sessions: Session[]
  sessionId: string
}
export interface OpenLink {
  id: string
  deviceId: string
  label: string
  permissions: Kind[]
  singleUse: boolean
  pinProtected: boolean
  state: 'active' | 'revoked' | 'disabled' | 'used' | 'expired'
  createdAt: number
  expiresAt: number | null
  maxUses: number | null
  uses: number
  maxGuests: number
  maxRequests: number
  maxConcurrent: number
  activeGuests: number
}
export interface Visit { id: string, createdAt: number, expiresAt: number, revokedAt: number | null, requestCount: number }
export interface RequestSummary {
  id: string
  kind: Kind
  randomized: boolean
  status: 'requested' | 'accepted' | 'executing' | 'completed' | 'cancelled' | 'rejected' | 'expired'
  reason: string | null
  result: { index?: number, correct?: boolean, count?: number, awarded?: number, selected?: Kind } | null
  deadline: number
  createdAt: number
  updatedAt: number
}
export interface Activity extends RequestSummary {
  direction: 'incoming' | 'outgoing'
  peer: string | null
  linkId: string | null
  guestId: string | null
  runId: string | null
}
export interface RequestHistory {
  interaction: Activity
  duration: number
  deviceLabel: string | null
  visitExpiresAt: number | null
  timeline: { status: RequestSummary['status'], occurredAt: number }[]
}
export interface Audit { event: string, subjectId: string | null, occurredAt: number, context: Record<string, string | number> }
export interface History { interactions: Activity[], audit: Audit[] }
export const isLive = (request: RequestSummary) => ['requested', 'accepted', 'executing'].includes(request.status)
export interface GuestPanel {
  sessionId: string
  online: boolean
  permissions: Kind[]
  expiresAt: number
  singleUse: boolean
  used: boolean
  remainingUses: number | null
  maxRequests: number
  maxConcurrent: number
  requests: RequestSummary[]
}
export const newId = () => crypto.randomUUID().replaceAll('-', '')
