import catalog from '../../contracts/catalog.v1.json'
import type { Component } from 'vue'
import {
  AlarmClock, BadgeQuestionMark, CircleCheckBig, ClipboardList, Focus,
  ExternalLink, Image, Shuffle, Keyboard, MessageCircle, MousePointerClick, PanelsTopLeft, PartyPopper, Volume2,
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
  optional?: boolean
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
export const icons: Record<Kind, Component> = {
  message: MessageCircle, overlay: PanelsTopLeft, sound: Volume2, reaction: PartyPopper,
  typing: Keyboard, countdown: AlarmClock, quiz: BadgeQuestionMark, click: MousePointerClick,
  choice: CircleCheckBig, task: ClipboardList, focus: Focus,
  open_tab: ExternalLink, image_overlay: Image, keyboard_mess: Shuffle,
}
export function example(kind: Kind, locale: Locale): Interaction {
  const definition = modules[kind]
  const config = structuredClone(definition.examples[locale])
  if (kind === 'open_tab') config.url = ''
  if (kind === 'image_overlay') config.image = ''
  return { kind, config, duration: definition.duration.default }
}
export function showsDuration({ kind, duration }: Pick<Interaction, 'kind' | 'duration'>) {
  const limits = modules[kind].duration
  return limits.min !== limits.max && (kind !== 'typing' || duration !== limits.default)
}
export function validScope(permissions: Kind[]) {
  return new Set(permissions).size === permissions.length && permissions.every(k => kinds.includes(k))
}
export function permitsDraft(draft: Interaction, allowed: Kind[]) {
  return kinds.includes(draft.kind) && allowed.includes(draft.kind)
}
export function selectable(permissions: Kind[]) {
  return kinds.filter(k => permissions.includes(k))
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
  result: { index?: number, correct?: boolean, count?: number } | null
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
