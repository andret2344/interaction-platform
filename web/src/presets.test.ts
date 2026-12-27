import { expect, test } from 'vitest'
import { presetScope, type Preset } from './presets'

const preset: Preset = { id: 'template', label:'Social', revision:1, permissions:['message','reaction','random'] }

test('a draft is detached from the template and only uses already available types', () => {
  const draft = presetScope(preset, ['message','random','task'])
  expect(draft).toEqual(['message'])
  draft.push('task')
  expect(preset.permissions).toEqual(['message','reaction','random'])
  expect(presetScope(preset, ['message','reaction','random','points'])).toEqual(preset.permissions)
  expect(presetScope(preset, [])).toEqual([])
})
