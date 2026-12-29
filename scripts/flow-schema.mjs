import { readFile, writeFile } from 'node:fs/promises'

// The public structural schema follows the same catalog used by both validators.
const base = new URL('../contracts/', import.meta.url)
const catalog = JSON.parse(await readFile(new URL('catalog.v1.json', base), 'utf8'))
const integer = (minimum, maximum) => ({ type: 'integer', minimum, maximum })
const object = properties => ({ type: 'object', additionalProperties: false, required: Object.keys(properties), properties })
const field = spec => {
  switch (spec.type) {
    case 'url': return { type: 'string', minLength: spec.min, maxLength: spec.max, pattern: '^https://', description: 'Public DNS hostname over HTTPS, without user information or a custom port.' }
    case 'image': return { type: 'string', maxLength: spec.max, pattern: '^[1-9][0-9]{0,3}x[1-9][0-9]{0,3}:[A-Za-z0-9+/]+={0,2}$', description: 'Width x height followed by a colon and base64 zlib-compressed straight RGBA8 pixels. At most 1024 per side and 16384 compressed bytes.' }
    case 'text': return { type: 'string', minLength: spec.min, maxLength: spec.max }
    case 'number': return integer(spec.min, spec.max)
    case 'select': return { enum: spec.options }
    case 'list': return { type: 'array', uniqueItems: true, minItems: spec.min, maxItems: spec.max,
      items: spec.options ? { enum: spec.options } : { type: 'string', minLength: 1, maxLength: spec.maxLength } }
    default: throw new Error('Unsupported field type')
  }
}
function configSchema(kind, module) {
  const fields = Object.entries(module.fields)
  const schema = object(Object.fromEntries(fields.map(([name, spec]) => [name, field(spec)])))
  schema.required = fields.filter(([, spec]) => !spec.optional).map(([name]) => name)
  if (kind === 'reaction') {
    schema.if = { required: ['position'] }
    schema.then = { properties: { motion: { const: 'solo' } } }
  }
  return schema
}
const interactions = Object.entries(catalog.interactions).map(([kind, module]) => object({
  kind: { const: kind }, duration: integer(module.duration.min, module.duration.max),
  config: configSchema(kind, module),
}))
const id = { type: 'string', pattern: '^[A-Za-z][A-Za-z0-9_-]{0,39}$' }
const common = { id, x: integer(-10000,10000), y: integer(-10000,10000) }
const node = (type, fields) => object({ ...common, type: { const: type }, ...fields })
const schema = {
  $schema: 'https://json-schema.org/draft/2020-12/schema',
  title: 'Yours Remotely flow v1',
  description: 'A directed acyclic graph. The service additionally verifies reachability, one trigger, result compatibility, text safety, time and action budgets and current grants.',
  ...object({
    version: { const: 1 },
    nodes: { type: 'array', minItems: 3, maxItems: 24, items: { oneOf: [
      node('trigger', { event: { enum: ['manual', 'task_completed'] }, next: id }),
      node('action', { interaction: { $ref: '#/$defs/interaction' }, next: id }),
      node('delay', { seconds: integer(1,600), next: id }),
      node('random_delay', { min: integer(1,599), max: integer(2,600), next: id }),
      node('condition', { test: { enum: ['quiz_correct', 'coin_flip'] }, yes: id, no: id }),
      node('condition', { test: { const: 'option' }, index: integer(0,4), yes: id, no: id }),
      node('end', {}),
    ] } },
  }),
  $defs: { interaction: { oneOf: interactions } },
}
await writeFile(new URL('flow.v1.schema.json', base), JSON.stringify(schema, null, 2) + '\n')
