/** Decode an untrusted file before sending a single definition to the structural validator. */
export function parseFlowFile(bytes: ArrayBuffer): unknown {
  const text = new TextDecoder('utf-8', { fatal: true }).decode(bytes)
  let members = 0
  const definition: unknown = JSON.parse(text, (_key, value: unknown) => {
    if (value !== null && typeof value === 'object' && !Array.isArray(value)) members += Object.keys(value).length
    return value
  })
  // JSON.parse keeps just the last value for a repeated key. Each colon outside a string
  // in the valid source must still have one matching object member after parsing.
  let quoted = false
  for (let i = 0; i < text.length; i++) {
    if (quoted && text[i] === '\\') i++
    else if (text[i] === '"') quoted = !quoted
    else if (!quoted && text[i] === ':') members--
  }
  if (members !== 0) throw new SyntaxError('Duplicate flow property')
  return definition
}
