import { readFile, writeFile } from 'node:fs/promises'

// The generated OpenAPI document is standalone. Import the shared graph and interaction
// contracts so that a new module does not require hand-editing every route shape.
const root = new URL('../contracts/', import.meta.url)
const read = async name => JSON.parse(await readFile(new URL(name, root), 'utf8'))
const { interactions } = await read('catalog.v1.json')
const flow = await read('flow.v1.schema.json')
const schemas = {}
const ref = name => ({ $ref: '#/components/schemas/' + name })
const component = (name, value) => {
  if (name in schemas) throw new Error('Duplicate schema ' + name)
  schemas[name] = value
  return ref(name)
}
const str = (minLength = 1, maxLength) => ({ type: 'string', minLength, maxLength })
const pattern = pattern => ({ type: 'string', pattern })
const int = (minimum = 0, maximum) => ({ type: 'integer', minimum, maximum })
const flag = { type: 'boolean' }
const list = (items, maxItems, minItems = 0) => ({ type: 'array', items, minItems, maxItems })
const unique = (...args) => ({ ...list(...args), uniqueItems: true })
const record = (properties, optional = []) => ({
  type: 'object', additionalProperties: false, properties,
  required: Object.keys(properties).filter(key => !optional.includes(key)),
})
const one = (...oneOf) => ({ oneOf })
const either = (...values) => ({ type: 'string', enum: values })
const nullable = schema => one(schema, { type: 'null' })
const token = prefix => ({ ...pattern('^' + prefix + '_[A-Za-z0-9_-]{43}$'), description: 'Secret. Never log this value.' })
const id = component('Id', { ...pattern('^[a-f0-9]{32}$'), description: 'Opaque identifier, never a credential.' })
component('IdReceipt', record({ id }))
const key = component('RequestId', { ...pattern('^[a-f0-9]{32}$'), description: 'Generate a fresh 128-bit random value for each intentional submission. Reuse is rejected.' })
const version = component('Revision', pattern('^[a-f0-9]{64}$'))
const time = component('Timestamp', { ...int(), format: 'int64', description: 'Unix time in seconds, UTC.' })
const serverTimeMs = component('ServerTimeMs', { ...int(1, 253402300799999), format: 'int64',
  description: 'Service Unix time in milliseconds at issue. Bound to this one-time exchange. Never derive an offset from a socket frame.' })
const empty = component('Empty', record({}))
const problem = component('Problem', record({ error: str(), field: nullable(str()) }))
const handle = component('Handle', pattern('^[a-zA-Z0-9_]{3,32}$'))
const label = component('Label', str(1, 60))
const locale = either('en', 'pl')
const password = { ...str(1, 128), format: 'password', writeOnly: true }
const pin = { ...pattern('^[0-9]{4,10}$'), format: 'password', writeOnly: true }
const kind = component('Kind', either(...Object.keys(interactions)))
const policy = component('DeviceScope', unique(kind, Object.keys(interactions).length))
const scope = component('GrantedScope', unique(kind, Object.keys(interactions).length, 1))
const expiresIn = { ...int(60, 2592000), description: 'In seconds. The credential of the target device may expire earlier.' }
const direction = either('incoming', 'outgoing')
component('BrowserSessionIssued', record({ expiresAt: time }))
const sessionFields = { id, label, createdAt: time, expiresAt: time }
const availability = either('online', 'away', 'dnd', 'offline')
component('ChangeAvailability', one(record({ availability: either('dnd','offline') }),
  record({ availability: either('online','away'), safetyRevision: int() })))
component('Availability', record({ availability, safetyRevision: int() }))
const deviceInfo = component('Device', record({ ...sessionFields, permissions: policy, lastSeen: time, online: flag,
  availability, stopped: flag, linksBlocked: flag }))
const session = component('BrowserSession', record(sessionFields))
const profileFields = { displayName: label, locale, rewardsEnabled: flag }
const safetyFields = { paused: flag, linksSuspended: flag, safetyRevision: int() }
const profile = component('Member', record({
  id, handle, ...profileFields, ...safetyFields, sessionId: id, devices: list(deviceInfo), sessions: list(session),
}))
component('SessionStatus', one(record({ member: { type: 'null' } }), record({ member: profile, revision: version })))
const email = { ...str(3, 254), format: 'email', writeOnly: true }
const code = { ...pattern('^[0-9A-Fa-f]{16}$'), writeOnly: true }
component('Register', record({ handle, displayName: label, password: { ...password, minLength: 12 }, locale, email }, ['locale', 'email']))
component('RequestEmail', record({ email, password }))
component('Recover', record({ email }))
component('VerifyEmail', record({ code }))
component('ResetPassword', record({ email, code: { ...pattern('^[0-9A-Fa-f]{20}$'), writeOnly: true },
  newPassword: { ...password, minLength: 12 } }))
component('MailRequested', record({ requested: { const: true } }))
component('EmailStatus', record({ verified: flag, pending: flag }))
component('SignedOut', record({ signedOut: { const: true } }))
component('Login', record({ handle, password, label }, ['label']))
component('EditProfile', one(
  record({ displayName: label, locale }),
  record({ displayName: label, locale, rewardsEnabled: { const: false } }),
  record({ displayName: label, locale, rewardsEnabled: { const: true }, safetyRevision: int() }),
))
const change = { password, newPassword: { ...password, minLength: 12 } }
component('ChangePassword', one(
  record({ ...change, keepDesktops: { const: false, default: false } }, ['keepDesktops']),
  record({ ...change, keepDesktops: { const: true }, expectedDeviceIds: unique(id, 20) }),
))
component('PasswordChanged', record({ changed: { const: true } }))
component('DeleteAccount', record({ password }))
component('Enroll', record({ handle, password, label }))
component('RegisterDesktop', record({ handle, displayName: label, password: { ...password, minLength: 12 }, locale,
  label, email }, ['locale', 'displayName', 'email']))
component('Enrollment', record({ id, label: { ...label, description: 'The requested name with a numbered suffix when another current computer uses it. At most 60 characters.' },
  permissions: { type: 'array', maxItems: 0 }, expires: time, token: token('d'), accountToken: token('a') }))
component('DeviceEdit', one(
  { description: 'Member. Rename or reduce only.', ...record({ label, permissions: policy }) },
  { description: 'Enrolled device. Supply the exact last policy in its original order.', ...record({ permissions: policy, previousPermissions: policy }) },
))
component('Safety', record(safetyFields))
component('SafetyCommand', one(
  record({ action: either('pause', 'suspend_links', 'emergency_stop') }),
  record({ action: either('resume', 'enable_links'), safetyRevision: int() }),
))

const grant = component('Grant', record({
  id, deviceId: id, label, direction: either('send', 'receive'), permissions: scope, allowed: policy,
  allowFlows: flag, available: flag, availability, expiresAt: time,
}))
const contact = component('Connection', record({
  id, handle, displayName: label, status: either('sent', 'received', 'friends'),
  online: flag, createdAt: time, grants: list(grant),
}))
const group = component('Group', record({ id, label, connectionIds: unique(id, 5) }))
component('Directory', record({
  safetyRevision: int(), connections: list(contact, 100), blocked: list(record({ id, handle })), groups: list(group, 30),
}))
component('PresetDraft', record({ label, permissions: scope }))
component('PresetEdit', record({ label, permissions: scope, revision: int(1,4294967294) }))
component('Presets', record({ presets: list(record({ id, label, permissions: scope, revision: int(1) }), 24) }))
component('Report', record({ category: either('spam','harassment','unsafe','other'),
  protection: { ...either('none','revoke_link','block_sender'), default: 'none',
    description: 'Optional atomic protection. Revoke only the originating guest link or block only the registered sender. A report alone does not prevent a new visit or a later request.' },
}, ['protection']))
component('ContactByHandle', record({ handle }))
component('EditGroup', record({ label, connectionIds: unique(id, 5, 1) }))
const delivery = { const: 'automatic', description: 'Consent to automatic execution of the selected interactions.' }
component('EditGrant', record({ delivery,
  deviceId: id, permissions: scope, expiresIn, safetyRevision: int(), allowFlows: { ...flag, default: false },
}, ['allowFlows']))
component('TimedReceipt', record({ id, expiresAt: time }))

const linkExpiry = nullable(int(60, 365 * 86400))
const maxUses = nullable(int(1, 1000))
const invitation = { kind: either('friend','group'), label, group: nullable(label), handle, displayName: label, expiresAt: nullable(time) }
const issuedInvitation = component('Invitation', record({
  ...invitation, id, groupId: nullable(id), state: either('active','revoked','expired','used'), uses: int(), maxUses, createdAt: time,
}))
component('InvitationPreview', record(invitation))
component('InvitationSecret', record({ token: one(token('f'), token('j')) }))
component('Handoff', record({ code: token('h'), expiresAt: time }))
component('HandoffCode', record({ code: token('h') }))
component('HandoffTicket', record({ ticket: token('x') }))
component('HandoffPreview', one(
  record({ ...invitation, ticket: token('x'), validUntil: time, serverTimeMs }),
  record({ kind: either('guest'), token: token('v'), expiresAt: time, serverTimeMs }),
))
component('InvitationJoined', record({ kind: invitation.kind, joined: flag }))
component('Invitations', record({ invitations: list(issuedInvitation, 300) }))
component('NewInvitation', one(
  record({ kind: either('friend'), label, expiresIn: linkExpiry, maxUses }, ['expiresIn','maxUses']),
  record({ kind: either('group'), groupId: id, label, expiresIn: linkExpiry, maxUses }, ['expiresIn','maxUses']),
))
component('InvitationIssued', record({ invitation: issuedInvitation, url: { type:'string', format:'uri' } }))
const groupRole = either('owner','admin','member')
const groupMember = record({ id, role: groupRole, handle, displayName: label, self: flag, eligible: flag })
const groupGrant = record({ ...schemas.Grant.properties, memberId: id, allowFlows: { const: false } })
component('SharedGroups', record({ safetyRevision: int(), groups: list(record({
  id, label, role: groupRole, members: list(groupMember, 10, 1), grants: list(groupGrant),
}), 10) }))
component('NewSharedGroup', record({ label }))
component('ManageMember', record({ memberId: id, action: either('admin','member','remove') }))
component('ShareWithGroup', record({ delivery, memberIds: unique(id, 9, 1), deviceId: id, permissions: scope, expiresIn, safetyRevision: int() }))

const creationCursor = pattern('^[1-9][0-9]{0,11}[.][a-f0-9]{32}$')
const guests = int(1, 30), requests = int(1, 20), parallel = int(1, 3)
const link = component('OpenLink', record({
  id, label, deviceId: id, permissions: scope, singleUse: flag, pinProtected: flag,
  state: either('active', 'disabled', 'expired', 'used', 'revoked'),
  createdAt: time, expiresAt: nullable(time), maxGuests: guests, maxRequests: requests, maxConcurrent: parallel, maxUses, uses: int(),
  activeGuests: int(0, 30),
}))
component('NewOpenLink', {
  description: 'One use by default. In single-use mode all three limits are one. maxRequests counts requests per minute.',
  ...record({
    deviceId: id, label, permissions: scope, delivery, safetyRevision: int(), expiresIn: linkExpiry, maxUses, pin, singleUse: flag,
    maxGuests: { ...guests, default: 5 }, maxRequests: { ...requests, default: 5 }, maxConcurrent: { ...parallel, default: 1 },
  }, ['pin', 'singleUse', 'maxGuests', 'maxRequests', 'maxConcurrent', 'maxUses', 'expiresIn']),
})
component('OpenLinkIssued', record({
  link, url: { type: 'string', format: 'uri', description: 'This is the only copy of the complete URL. Keep its fragment private.' },
}))
component('OpenLinks', record({ links: list(link, 200), safetyRevision: int(), next: nullable(creationCursor) }, ['next']))
component('Visits', record({ visits: list(record({
  id, createdAt: time, expiresAt: time, revokedAt: nullable(time), requestCount: int(),
}), 100), next: nullable(creationCursor) }, ['next']))
component('Exchange', record({ token: token('l'), pin }, ['pin']))
component('GuestIssued', record({ token: token('g'), sessionId: id, expiresAt: time }))

// The envelope stays closed, while the interaction branch validates the matching
// configuration and duration. Only "grantId" differs for member vs guest.
const { $defs, $schema, ...graph } = flow
const variants = component('InteractionFields', { oneOf: $defs.interaction.oneOf.map(({ properties }) => recordFields(properties)) })
function recordFields(properties) {
  return { type: 'object', properties, required: Object.keys(properties) }
}
const common = { kind, config: { type: 'object' }, duration: int(1, 3600) }
const enveloped = (fields, optional = []) => ({ ...record({ ...common, ...fields }, optional), allOf: [variants] })
component('Interaction', enveloped({}))
component('SendRequest', {
  description: 'Members must include grantId. Guests must omit it. The server derives the target from the live authorization.',
  ...enveloped({ requestId: key, grantId: id }, ['grantId']),
})
component('SendGroup', enveloped({ requestId: key, grantIds: unique(id, 5, 1) }))
const index = int(0, interactions.choice.fields.options.max - 1)
const target = interactions.click.fields.target
const count = int(target.min, target.max)
const inputResult = component('DeviceResult', one(empty, record({ index }), record({ count })))
const result = component('Result', one(empty, record({ index }), record({ index, correct: flag }),
  record({ count }), record({ awarded: int(1, 100) }),
  record({ selected: either(...interactions.random.fields.pool.options) })))
const summaryFields = {
  id, kind, randomized: flag, status: either('requested', 'accepted', 'executing', 'completed', 'rejected', 'cancelled', 'expired'),
  createdAt: time, updatedAt: time, deadline: time, reason: nullable(str()), result: nullable(result),
}
const summary = component('RequestStatus', record(summaryFields))
component('GroupReceipt', record({ requests: list(record({ ...summaryFields, connectionId: id }), 5, 1) }))
component('Decision', one(
  record({ generation: id, action: either('claim', 'start', 'reject', 'cancel') }),
  record({ generation: id, action: { const: 'complete' }, result: inputResult }),
))
component('GuestPanel', record({
  sessionId: id, permissions: policy, online: flag, expiresAt: time, singleUse: flag, used: flag, remainingUses: nullable(int(0, 1000)),
  maxRequests: requests, maxConcurrent: parallel, requests: list(summary, 15),
}))
const activityEntry = component('ActivityEntry', record({
  ...summaryFields, direction, peer: nullable(label), linkId: nullable(id), guestId: nullable(id), runId: nullable(id),
}))
component('RequestHistory', record({
  interaction: activityEntry, duration: common.duration,
  deviceLabel: { ...nullable(label), description: 'Current desktop label for the receiving account only.' },
  visitExpiresAt: { ...nullable(time), description: 'Only present as a timestamp for a current guest visit on the receiving account.' },
  timeline: list(record({ status: summaryFields.status, occurredAt: time }), 4, 1),
}))
const auditEntry = component('AuditEntry', record({
  event: str(), subjectId: nullable(id), occurredAt: time,
  context: { type: 'object', additionalProperties: { type: ['string', 'integer'] } },
}))
component('Activity', record({ interactions: list(activityEntry, 100), audit: list(auditEntry, 100) }))
const auditCursor = pattern('^[1-9][0-9]{0,11}[.][1-9][0-9]{0,4}$')
component('RequestPage', record({ entries: list(activityEntry, 25), next: nullable(creationCursor) }))
component('SecurityPage', record({ entries: list(auditEntry, 25), next: nullable(auditCursor) }))

// Resolve the flow schema's internal reference against the OpenAPI document root.
const definition = component('FlowDefinition', JSON.parse(JSON.stringify(graph).replaceAll('#/$defs/interaction', '#/components/schemas/Interaction')))
const trigger = either('manual', 'task_completed')
const nodeId = graph.properties.nodes.items.oneOf[0].properties.id
const limits = { required: scope, trigger, maxSeconds: int(1, 7200) }
const saved = { id, label, revision: version, ...limits, updatedAt: time, nodeCount: int(3, 24) }
const flowSummary = component('FlowSummary', record(saved))
component('Flows', record({ flows: list(flowSummary, 40) }))
component('Flow', record({ ...saved, definition }))
component('ValidateFlow', record({ definition }))
component('Validation', record({ definition, ...limits, start: nodeId }))
component('NewFlow', record({ label, definition }))
component('EditFlow', record({ label, definition, revision: version }))
component('Launch', record({ requestId: key, grantId: id, revision: version }))
const runFields = {
  id, flowId: nullable(id), label: nullable(label), peer: handle, direction, status: either('running', 'cancelled', 'failed', 'completed', 'expired'),
  steps: int(0, 24), reason: nullable(str()), createdAt: time, updatedAt: time, expiresAt: time, wakeAt: time,
  waiting: flag, armed: flag, nodeId: nullable(nodeId),
}
const run = component('Run', record(runFields))
component('Runs', record({ runs: list(run, 100) }))
const event = component('FlowEvent', record({
  nodeId: nullable(nodeId), event: either('started', 'armed', 'task_completed', 'action_completed', 'requested', 'delay', 'random_delay', 'yes', 'no', 'completed'),
  seconds: nullable(int(1, 600)), occurredAt: time,
}))
component('RunDetails', record({ ...runFields, events: list(event) }))

const rewardFields = { label, achievement: flag, cost: int(1, 1000000) }
const reward = component('Reward', record({ ...rewardFields, id, createdAt: time, claimed: flag, version }))
component('NewReward', record(rewardFields))
component('EditReward', record({ ...rewardFields, version }))
component('Claim', record({ requestId: key, version }))
component('AddPoints', record({ requestId: key, amount: int(1, 100), label: str(1, 80) }))
const cursor = pattern('^[1-9][0-9]{0,18}$')
const entry = component('LedgerEntry', record({
  id: cursor, source: either('manual', 'flow', 'interaction', 'achievement', 'redeem'),
  points: int(-1000000, 100), label: str(1, 80), createdAt: time,
}))
const page = { entries: list(entry, 50), next: nullable(cursor) }
const totals = { balance: int(), earned: int() }
component('Rewards', record({ ...totals, ...page, rewards: list(reward, 100) }))
component('Ledger', record(page))
component('Totals', record(totals))
component('TicketRequest', { oneOf: [record({}), record({ protocol: { const: 2 } })], description: 'Device receivers require protocol 2. Members and guests send an empty object.' })
component('Ticket', record({ ticket: token('t'), expiresIn: { const: 15 }, version: { const: 1 }, serverTimeMs }))
component('Health', record({ version: { const: 1 }, status: { const: 'ready' } }))
component('Deleted', record({ deleted: { const: true } }))
component('Respond', record({ accept: flag }))
component('EnableLink', one(
  record({ enabled: { const: false } }),
  record({ enabled: { const: true }, safetyRevision: int() }),
  { description: 'Replace an expired enrollment only. Confirm the full unchanged scope. All existing visits end.',
    ...record({ deviceId: id, previousDeviceId: id, delivery, permissions: scope, safetyRevision: int() }) },
  { description: 'Permanently remove types from the current scope. An empty remaining scope revokes the link.',
    ...record({ removePermissions: scope }) },
))

const securitySchemes = {
  member: { type: 'apiKey', in: 'cookie', name: 'yr_session', description: 'Seven-day HttpOnly SameSite Strict browser session. Secure in production.' },
  desktop: { type: 'http', scheme: 'bearer', bearerFormat: 'opaque', description: 'Native account session bound to the enrollment. Cannot claim requests, use the socket or grant access on another device.' },
  device: { type: 'http', scheme: 'bearer', bearerFormat: 'opaque', description: 'A device token from password enrollment. It authorizes only this desktop.' },
  guest: { type: 'http', scheme: 'bearer', bearerFormat: 'opaque', description: 'A temporary credential for a guest visit, issued by POST /guest/access or its desktop handoff. The fragment and launch code are never bearers.' },
}
const parameters = {
  id: { name: 'id', in: 'path', required: true, schema: id },
  client: { name: 'X-Yours-Remotely-Client', in: 'header', required: true, schema: { type: 'string', const: '1' } },
  tab: { name: 'X-Yours-Remotely-Session', in: 'header', required: false, schema: id,
    description: 'Browser tab consistency check. Send the sessionId displayed by this tab to prevent account substitution.' },
  before: { name: 'before', in: 'query', required: false, schema: cursor,
    description: 'Exclusive next cursor returned by the previous ledger page. Keep it a string.' },
  filter: { name: 'filter', in: 'query', required: false, schema: { ...either('all', 'incoming', 'outgoing', 'guests'), default: 'all' } },
  visit: { name: 'visit', in: 'query', required: false, schema: id,
    description: 'Restrict results to one guest session on your links. Compatible with all or guests.' },
  linkView: { name: 'view', in: 'query', required: false, schema: either('current', 'all'),
    description: 'Omit for the original summary. Use current for live management or all for pages of 25 retained entries.' },
  earlierLink: { name: 'before', in: 'query', required: false, schema: creationCursor,
    description: 'Only with view=all. Pass next from the previous page on this resource.' },
  earlierRequest: { name: 'before', in: 'query', required: false, schema: creationCursor,
    description: 'Pass next from the previous request page with the same filters.' },
  earlierAudit: { name: 'before', in: 'query', required: false, schema: auditCursor,
    description: 'Pass next from the previous security page.' },
}
const param = key => ({ $ref: '#/components/parameters/' + key })
const body = schema => ({ 'application/json': { schema } })
const responses = {
  Error: { description: 'Application error. Retain the stable error code and optional field name only.', content: body(problem) },
  Throttled: { description: 'Request rate exceeded. Observe Retry-After when supplied. Never replay a sensitive action automatically.',
    headers: { 'Retry-After': { schema: { type: 'integer', minimum: 0 }, description: 'Seconds until the window renews.' } },
    content: body(problem) },
}
const paths = {}
const operations = new Set()
function route(tag, method, path, operationId, summary, roles, input, output, status = 200, description) {
  const operation = method.toLowerCase()
  const item = paths[path] ??= {}
  if (operations.has(operationId) || item[operation]) throw new Error('Duplicate endpoint ' + operationId)
  operations.add(operationId)
  if (!schemas[output] || (method !== 'GET' && !schemas[input])) throw new Error('Unknown schema in ' + operationId)
  const security = roles.split(' ').filter(Boolean).map(role => ({ [role]: [] }))
  if (path === '/auth/session') security.push({}, { member: [] })
  const headers = []
  if (path.includes('{id}')) headers.push(param('id'))
  if (method !== 'GET') headers.push(param('client'))
  if (roles.includes('member')) headers.push(param('tab'))
  if (path === '/rewards/transactions') headers.push(param('before'))
  if (method === 'GET' && ['/links', '/links/{id}/visits'].includes(path)) headers.push(param('linkView'), param('earlierLink'))
  if (path === '/activity/requests') headers.push(param('filter'), param('visit'), param('earlierRequest'))
  if (path === '/activity/security') headers.push(param('earlierAudit'))
  const success = { description: status === 201 ? 'Created' : 'OK', content: body(ref(output)) }
  if (output === 'BrowserSessionIssued' || ['logout', 'logoutAll', 'deleteAccount', 'changePassword'].includes(operationId)) {
    success.headers = { 'Set-Cookie': { description: 'Set or clear yr_session for /api/v1.', schema: { type: 'string' } } }
  }
  item[operation] = {
    tags: [tag], operationId, summary, description, security, parameters: headers,
    requestBody: input ? { required: true, content: body(ref(input)) } : undefined,
    responses: {
      [status]: success,
      ...(method !== 'GET' && { 429: { $ref: '#/components/responses/Throttled' } }),
      default: { $ref: '#/components/responses/Error' },
    },
  }
}

const account = 'member desktop', member = 'member', device = 'device', guest = 'guest', owner = 'member device', all = 'member device guest'
const signInLimits = 'Browser login and enrollment share five-minute limits of 10 attempts per handle and IP pair, 30 per IP and 100 per handle. A 429 includes Retry-After.'
route('Service', 'GET', '/health', 'health', 'Check SQL and Redis connectivity', '', null, 'Health')
route('Accounts', 'GET', '/auth/session', 'getSession', 'Read the current browser profile or null', '', null, 'SessionStatus')
route('Accounts', 'POST', '/auth/register', 'register', 'Create an account and sign in', '', 'Register', 'BrowserSessionIssued', 201)
route('Accounts', 'POST', '/auth/login', 'login', 'Start a browser session', '', 'Login', 'BrowserSessionIssued', 200,
  'At most 24 active sessions per account. A new login beyond that limit signs out the oldest browser session. ' + signInLimits)
route('Accounts', 'POST', '/auth/logout', 'logout', 'End the current browser session', member, 'Empty', 'IdReceipt')
route('Accounts', 'POST', '/auth/logout-all', 'logoutAll', 'End every session and revoke desktop access and Open Links', owner, 'DeleteAccount', 'SignedOut')
route('Accounts', 'POST', '/auth/recover', 'recover', 'Request recovery without disclosing registration or replacing a pending or live 15-minute code', '', 'Recover', 'MailRequested')
route('Accounts', 'POST', '/auth/reset', 'resetPassword', 'Replace password and retire all sessions and devices', '', 'ResetPassword', 'PasswordChanged')
route('Accounts', 'GET', '/me/email', 'emailStatus', 'Check recovery setup without returning the address', owner, null, 'EmailStatus')
route('Accounts', 'POST', '/me/email', 'requestVerification', 'Confirm current password to add or change a recovery address', owner, 'RequestEmail', 'MailRequested')
route('Accounts', 'POST', '/me/email/verify', 'verifyEmail', 'Verify a one-time email code', owner, 'VerifyEmail', 'EmailStatus')
route('Accounts', 'GET', '/me', 'getProfile', 'Read the profile, safety state, sessions and devices', account, null, 'Member')
route('Accounts', 'PATCH', '/me', 'editProfile', 'Update display preferences and reward participation', member, 'EditProfile', 'Member', 200,
  'Omit rewardsEnabled for display-only changes. Opt-in requires the last observed safetyRevision.')
route('Accounts', 'PATCH', '/me/password', 'changePassword', 'Change the password and end all browser sessions', member, 'ChangePassword', 'PasswordChanged', 200,
  'Requires the current password and a different 12–128 character password. Ends all browsers and by default retires every desktop, native account credential, grant, visit, Open Link and invitation link. Explicit keepDesktops=true retains full desktop access and sharing. Supply all reviewed unexpired desktop IDs, including offline ones, as expectedDeviceIds. A changed set returns 409 devices_changed without changing the password.')
route('Accounts', 'DELETE', '/me', 'deleteAccount', 'Confirm the password and erase the account', member, 'DeleteAccount', 'Deleted')
route('Accounts', 'DELETE', '/sessions/{id}', 'revokeSession', 'Revoke an owned browser session', account, 'Empty', 'IdReceipt')
route('Desktop', 'POST', '/devices/register', 'registerDesktop', 'Create an account and its first desktop without a browser session', '', 'RegisterDesktop', 'Enrollment', 201)
route('Desktop', 'POST', '/devices/enroll', 'enroll', 'Enroll a named desktop with account credentials', '', 'Enroll', 'Enrollment', 201, signInLimits)
route('Desktop', 'PATCH', '/availability', 'setAvailability', 'Change the availability of this receiver', 'device', 'ChangeAvailability', 'Availability')
route('Desktop', 'PATCH', '/devices/{id}', 'editDevice', 'Change the local policy or reduce it from a browser', 'member desktop device', 'DeviceEdit', 'IdReceipt')
route('Desktop', 'DELETE', '/devices/{id}', 'removeDevice', 'Remove an owned device or disconnect this device', 'member desktop device', 'Empty', 'IdReceipt')
route('Safety', 'POST', '/safety', 'safety', 'Pause, resume, control links or stop immediately', owner, 'SafetyCommand', 'Safety', 200,
  'Only resume and enable_links require the displayed safetyRevision. An emergency pauses interactions and suspends links.')
route('Safety', 'GET', '/presets', 'presets', 'List permission templates owned by this account', account, null, 'Presets')
route('Safety', 'POST', '/presets', 'newPreset', 'Save a template without granting access', account, 'PresetDraft', 'IdReceipt', 201)
route('Safety', 'PUT', '/presets/{id}', 'editPreset', 'Change a template without updating grants', account, 'PresetEdit', 'IdReceipt')
route('Safety', 'DELETE', '/presets/{id}', 'deletePreset', 'Delete a template without updating grants', account, 'Empty', 'IdReceipt')
route('Safety', 'POST', '/requests/{id}/report', 'report', 'Record a recipient report, stop the visit, run or request and optionally revoke the link or block the sender', account, 'Report', 'IdReceipt')
route('People', 'GET', '/connections', 'connections', 'Read contacts, directional grants, blocks and groups', account, null, 'Directory')
route('People', 'POST', '/connections', 'invite', 'Invite by exact handle', account, 'ContactByHandle', 'IdReceipt', 201)
route('People', 'PATCH', '/connections/{id}', 'respond', 'Accept or reject an incoming invitation', account, 'Respond', 'IdReceipt')
route('People', 'DELETE', '/connections/{id}', 'removeContact', 'End a connection or withdraw an invitation', account, 'Empty', 'IdReceipt')
route('People', 'PUT', '/connections/{id}/permission', 'grant', 'Replace a friend’s permission for a single owned device', account, 'EditGrant', 'TimedReceipt', 200,
  'Use the safetyRevision from the directory displayed when opening the form. Never retry a stale grant automatically.')
route('People', 'DELETE', '/permissions/{id}', 'revokeGrant', 'Withdraw a grant', account, 'Empty', 'IdReceipt')
route('Safety', 'POST', '/blocks', 'block', 'Block a handle and end associated grants', account, 'ContactByHandle', 'IdReceipt', 201)
route('Safety', 'DELETE', '/blocks/{id}', 'unblock', 'Remove a block without restoring access', account, 'Empty', 'IdReceipt')
route('Groups', 'POST', '/groups', 'createGroup', 'Create a private group of friends', member, 'EditGroup', 'IdReceipt', 201)
route('Groups', 'PUT', '/groups/{id}', 'editGroup', 'Replace the group name and membership', member, 'EditGroup', 'IdReceipt')
route('Groups', 'DELETE', '/groups/{id}', 'deleteGroup', 'Delete a private group', member, 'Empty', 'IdReceipt')
route('Groups', 'POST', '/groups/{id}/requests', 'sendGroup', 'Submit one request per friend atomically', member, 'SendGroup', 'GroupReceipt', 201)
route('Groups', 'GET', '/shared-groups', 'sharedGroups', 'List shared rosters and my directional permissions', account, null, 'SharedGroups')
route('Groups', 'POST', '/shared-groups', 'newSharedGroup', 'Start a shared group as its owner', account, 'NewSharedGroup', 'IdReceipt', 201)
route('Groups', 'PATCH', '/shared-groups/{id}', 'manageSharedGroup', 'Manage roles, remove a participant or leave', account, 'ManageMember', 'IdReceipt')
route('Groups', 'DELETE', '/shared-groups/{id}', 'deleteSharedGroup', 'Delete a shared group and withdraw all its permissions', account, 'Empty', 'IdReceipt')
route('Groups', 'PUT', '/shared-groups/{id}/permission', 'grantGroup', 'Replace grants to the selected current members on one computer', account, 'ShareWithGroup', 'IdReceipt')
route('Groups', 'DELETE', '/group-permissions/{id}', 'revokeGroupGrant', 'Cancel the exact group grant and active deliveries', account, 'Empty', 'IdReceipt')
route('Invitations', 'GET', '/invitations', 'invitations', 'List manageable invitations without secrets', account, null, 'Invitations')
route('Invitations', 'POST', '/invitations', 'createInvitation', 'Issue a Friend or Group Link and reveal its URL once', account, 'NewInvitation', 'InvitationIssued', 201)
route('Invitations', 'DELETE', '/invitations/{id}', 'revokeInvitation', 'Revoke an invitation URL', account, 'Empty', 'IdReceipt')
route('Invitations', 'POST', '/invitations/preview', 'previewInvitation', 'Preview who invited you before signing in', '', 'InvitationSecret', 'InvitationPreview')
route('Invitations', 'POST', '/invitations/handoff', 'handoffInvitation', 'Prepare a one-use desktop code for at most 90 seconds', '', 'InvitationSecret', 'Handoff', 201)
route('Guests', 'POST', '/guest/handoff', 'handoffVisit', 'Let the desktop continue this guest visit with its existing limits', guest, 'Empty', 'Handoff', 201)
route('Invitations', 'POST', '/handoffs/redeem', 'redeemHandoff', 'Consume a launch code to preview an invitation or continue a visit', '', 'HandoffCode', 'HandoffPreview')
route('Invitations', 'POST', '/handoffs/accept', 'acceptHandoff', 'Accept the previewed invitation once within ten minutes', 'desktop', 'HandoffTicket', 'InvitationJoined')
route('Invitations', 'POST', '/invitations/accept', 'acceptInvitation', 'Join a group or make a friend without sharing access', account, 'InvitationSecret', 'InvitationJoined')
route('Open Links', 'GET', '/links', 'listLinks', 'List current and previous links without secrets', account, null, 'OpenLinks', 200,
  'Default summary includes up to 200 rows with current links first. Current includes disabled links and used links with a live visit. All orders by creation time and ID, newest first, and returns next or null.')
route('Open Links', 'POST', '/links', 'createLink', 'Create a scoped capability and reveal its URL once', account, 'NewOpenLink', 'OpenLinkIssued', 201)
route('Open Links', 'PATCH', '/links/{id}', 'switchLink', 'Enable, disable, narrow an Open Link or replace an expired target', account, 'EnableLink', 'OpenLink')
route('Open Links', 'DELETE', '/links/{id}', 'revokeLink', 'Permanently revoke the capability and end visits', account, 'Empty', 'OpenLink')
route('Open Links', 'GET', '/links/{id}/visits', 'visits', 'Review anonymous access history', account, null, 'Visits', 200,
  'Default summary lists up to 100 visits. Current lists only open sessions. All pins every open session above each page of 25 ended visits ordered by creation time and ID, newest first. Only ended visits advance next.')
route('Open Links', 'DELETE', '/guest-sessions/{id}', 'endVisit', 'End one guest session', account, 'Empty', 'IdReceipt')
route('Guests', 'POST', '/guest/access', 'exchange', 'Exchange the fragment token and optional PIN for guest access', '', 'Exchange', 'GuestIssued', 201,
  'The active guest cap returns 409 guest_limit. Each link also admits at most 30 visits per rolling minute and 180 per rolling hour, including ended visits. On 429 rate_limited, wait for Retry-After before a manual retry.')
route('Guests', 'GET', '/guest/session', 'guestSession', 'Read effective capabilities and the current guest’s own history', guest, null, 'GuestPanel')
route('Guests', 'DELETE', '/guest/session', 'leaveGuest', 'Leave the current anonymous session', guest, 'Empty', 'IdReceipt')
route('Interactions', 'POST', '/requests', 'sendRequest', 'Send a bounded interaction under an existing permission', 'member desktop guest', 'SendRequest', 'RequestStatus', 201)
route('Interactions', 'POST', '/requests/{id}/cancel', 'cancelRequest', 'Withdraw an authorized request', 'member desktop device guest', 'Empty', 'RequestStatus')
route('Interactions', 'POST', '/requests/{id}/decision', 'decide', 'Apply a decision from the receiving desktop', device, 'Decision', 'RequestStatus', 200,
  'The generation must match the current socket. Include result only for complete. Submit a zero-based index for choice or quiz, the exact target count for click and an empty object for other modules.')
route('Flows', 'GET', '/flows', 'flows', 'List my saved flows', member, null, 'Flows')
route('Flows', 'POST', '/flows', 'createFlow', 'Validate and save a new definition', member, 'NewFlow', 'Flow', 201)
route('Flows', 'POST', '/flows/validate', 'validateFlow', 'Check structure, budgets and required permissions', member, 'ValidateFlow', 'Validation')
route('Flows', 'GET', '/flows/{id}', 'getFlow', 'Read an owned flow definition', member, null, 'Flow')
route('Flows', 'PUT', '/flows/{id}', 'editFlow', 'Replace a definition at a known revision', member, 'EditFlow', 'Flow')
route('Flows', 'DELETE', '/flows/{id}', 'deleteFlow', 'Delete an inactive flow and its history', member, 'Empty', 'IdReceipt')
route('Flows', 'POST', '/flows/{id}/run', 'launch', 'Start or arm a validated flow with a scoped grant', member, 'Launch', 'TimedReceipt', 201)
route('Flows', 'GET', '/flow-runs', 'runs', 'Read recent runs as sender or receiver', member, null, 'Runs')
route('Flows', 'GET', '/flow-runs/{id}', 'runDetails', 'Read scoped events and the run state', member, null, 'RunDetails')
route('Flows', 'POST', '/flow-runs/{id}/stop', 'stopRun', 'Stop a run as either participant', member, 'Empty', 'Run')
route('Rewards', 'GET', '/rewards', 'rewards', 'Read private rewards, totals and the latest ledger page', member, null, 'Rewards')
route('Rewards', 'GET', '/rewards/transactions', 'ledger', 'Page through the private ledger', member, null, 'Ledger')
route('Rewards', 'POST', '/rewards', 'createReward', 'Create a private reward or achievement', member, 'NewReward', 'Reward', 201)
route('Rewards', 'PUT', '/rewards/{id}', 'editReward', 'Update an unclaimed definition at a known version', member, 'EditReward', 'Reward')
route('Rewards', 'DELETE', '/rewards/{id}', 'deleteReward', 'Remove a definition without erasing its ledger entries', member, 'Empty', 'IdReceipt')
route('Rewards', 'POST', '/rewards/{id}/claim', 'claim', 'Redeem points or claim a one-time achievement', member, 'Claim', 'Totals')
route('Rewards', 'POST', '/rewards/points', 'addPoints', 'Record a personal positive award', member, 'AddPoints', 'Totals', 201)
route('Interactions', 'GET', '/activity', 'activity', 'Read recent incoming and outgoing statuses and audit events', account, null, 'Activity')
route('Interactions', 'GET', '/activity/requests', 'requestPage', 'Browse retained requests by creation time and participant role', member, null, 'RequestPage')
route('Interactions', 'GET', '/activity/security', 'securityPage', 'Browse the signed-in member’s security events', member, null, 'SecurityPage')
route('Interactions', 'GET', '/activity/{id}', 'requestHistory', 'Read the ordered request timeline as its recipient or sending member', member, null, 'RequestHistory')
route('Service', 'POST', '/socket/ticket', 'ticket', 'Issue a fifteen-second, one-use socket ticket', all, 'TicketRequest', 'Ticket')

const document = {
  openapi: '3.1.0',
  info: {
    title: 'Yours Remotely API', version: '1.0.0',
    description: 'Same-origin JSON API. Authenticated credentials are alternatives. Supplied origins must match the configured origin. All mutations require X-Yours-Remotely-Client and an object body, including DELETE. The body limit is 65,536 bytes. Reject repeated property names within each JSON object, including escaped aliases. Never put secrets in paths or queries. See docs/API.md and docs/REALTIME_PROTOCOL.md.',
  },
  servers: [{ url: '/api/v1' }],
  paths,
  components: { securitySchemes, parameters, responses, schemas },
}
const output = JSON.stringify(document, null, 2) + '\n'
await writeFile(new URL('openapi.v1.json', root), output)
console.log('OpenAPI generated for', operations.size, 'operations and', Object.keys(schemas).length, 'schemas.')
