import { ApiError, api } from '../api'
import { parseFlowFile } from './file'
import type { Definition, Validation } from './graph'

export async function importDefinition(file: File): Promise<Definition> {
  if (file.size > 65536) throw new ApiError('too_large')
  let definition: unknown
  try { definition = parseFlowFile(await file.arrayBuffer()) }
  catch { throw new ApiError('invalid_file') }
  const normalized = await api<Validation>('/flows/validate', 'POST', { definition })
  return normalized.definition
}

export function download(definition: Definition, label: string) {
  const blob = new Blob([JSON.stringify(definition, null, 2)], { type: 'application/json' })
  const link = document.createElement('a')
  link.download = (label.toLowerCase().replace(/[^a-z0-9]+/g,'-').slice(0,60) || 'flow') + '-v1.json'
  link.href = URL.createObjectURL(blob)
  link.click()
  window.setTimeout(() => URL.revokeObjectURL(link.href), 5000)
}
