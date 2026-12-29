import { expect, test } from 'vitest'
import { presetScope, type Preset } from './presets'

const preset: Preset = { id: 'template', label:'Social', revision:1, permissions:['message','reaction','sound'] }

test('a draft is detached from the template and only uses already available types', () => {
  const draft = presetScope(preset, ['message','task'])
  expect(draft).toEqual(['message'])
  draft.push('task')
  expect(preset.permissions).toEqual(['message','reaction','sound'])
  expect(presetScope(preset, ['message','reaction','sound','overlay'])).toEqual(preset.permissions)
  expect(presetScope(preset, [])).toEqual([])
})
