import { describe, expect, it } from 'vitest'
import { insert, template } from './graph'
import { previewPath } from './preview'

describe('flow preview', () => {
  it('uses the quiz result across a delay without changing the saved definition', () => {
    const data = template('quiz', 'en')
    const question = data.nodes.find(n => n.id === 'question')!
    insert(data.nodes, question, 'delay', 'next', 'en')
    const before = JSON.stringify(data)
    const example = previewPath(data, new Map())!
    expect(example.path.map(e => e.step.type)).toEqual(['trigger','action','delay','condition','action','end'])
    expect(example.path[3].branch).toBe('yes')
    expect(example.path[4].step.id).toBe('celebrate')
    expect(example.maxWait).toBeGreaterThan(0)
    expect(example.minWait).toBe(example.maxWait)
    const different = previewPath(data, new Map([['question', 0]]))!
    expect(different.path[3].branch).toBe('no')
    expect(different.path[4].step.id).toBe('hint')
    expect(JSON.stringify(data)).toBe(before)
  })

  it('tracks a choice through both outputs and stops at the selected interaction', () => {
    const data = template('quiz','pl')
    const action = data.nodes.find(step => step.type === 'action')!
    action.interaction = { kind: 'choice', config: { question: 'Przerwa?', options: ['Tak','Nie'] }, duration: 30 }
    const condition = data.nodes.findIndex(step => step.type === 'condition')
    data.nodes[condition] = { id:'answer', type:'condition', test:'option', index:1, yes:'celebrate', no:'hint', x:0, y:0 }
    expect(previewPath(data, new Map())?.path[3].step.id).toBe('hint')
    expect(previewPath(data, new Map([['question',1]]))?.path[3].step.id).toBe('celebrate')
    const stopped = previewPath(data, new Map(), 'question')!
    expect(stopped.interactions).toBe(1)
    expect(stopped.path).toHaveLength(2)
    expect(stopped.path.at(-1)?.stopped).toBe(true)
  })

  it('keeps task arming separate from delay ranges and stops before the last effect', () => {
    const data = template('cheer','en')
    expect(previewPath(data,new Map())).toMatchObject({ minWait:2, maxWait:6, interactions:1 })
    expect(previewPath(data,new Map(),'cheer')?.path.at(-1)?.stopped).toBe(true)
  })

  it('previews either configured branch without randomizing the draft', () => {
    const data = template('surprise','pl')
    expect(previewPath(data,new Map())?.path[2].step.id).toBe('celebrate')
    expect(previewPath(data,new Map([['pick',1]]))?.path[2].step).toMatchObject({
      interaction: { kind:'overlay', config: { text:'Dasz radę!', position:'top' } },
    })
    expect(previewPath(data,new Map([['pick',2]]))).toBeUndefined()
    expect(previewPath(data,new Map())?.path[2].step.id).toBe('celebrate')
  })

  it('ends a damaged path safely on a cycle, missing target, bad answer or duplicate ID', () => {
    const data = template('quiz','en')
    expect(previewPath(data,new Map([['question',22]]))).toBeUndefined()
    const first = data.nodes.find(n => n.type === 'trigger')!
    first.next = 'start'
    expect(previewPath(data,new Map())).toBeUndefined()
    first.next = 'missing'
    expect(previewPath(data,new Map())).toBeUndefined()
    first.next = 'question'
    data.nodes.push(first)
    expect(previewPath(data,new Map())).toBeUndefined()
  })
})
