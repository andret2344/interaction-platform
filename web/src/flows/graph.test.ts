import { describe, expect, it } from 'vitest'
import { arrange, clipped, connect, insert, outputs, remove, target, template, type Step } from './graph'

describe('scenario editing', () => {
  it('inserts an action in reading order and reconnects neighbors on removal', () => {
    const { nodes } = template('blank','en')
    const after = insert(nodes,nodes[0],'delay','next','en')
    expect(nodes.map(n => n.type)).toEqual(['trigger','delay','action','end'])
    expect(target(nodes[0],'next')).toBe(after)
    expect(target(nodes[1],'next')).toBe('note')
    remove(nodes,nodes[1])
    remove(nodes,nodes[0])
    expect(nodes.map(n => n.id)).toEqual(['start','note','finish'])
    expect(target(nodes[0],'next')).toBe('note')
  })

  it('inserts on the selected branch without changing the other output or the join', () => {
    const { nodes } = template('quiz','pl')
    const test = nodes.find(n => n.type === 'condition')!
    expect(outputs(test)).toEqual(['yes','no'])
    const newId = insert(nodes,test,'random_delay','no','pl')
    const created = nodes.find(n => n.id === newId)!
    expect(target(created,'next')).toEqual('hint')
    expect(test.yes).toBe('celebrate')
    expect(test.no).toBe(newId)
    connect(created,'next',created.id)
    expect(target(created,'next')).toBe('hint')
    remove(nodes,created)
    expect(test.no).toBe('hint')
    expect(nodes.filter(n => target(n,'next') === 'finish')).toHaveLength(2)
  })

  it('creates a second ending for each condition and keeps drafts independent', () => {
    const { nodes } = template('blank','en')
    const action = nodes[1]
    if (action.type !== 'action') throw new Error()
    action.interaction.kind = 'choice'
    const id = insert(nodes,action,'condition','next','en')
    const condition = nodes.find(n => n.id === id)!
    expect(condition).toMatchObject({ type:'condition', test:'option', index:0, yes:'finish' })
    expect(nodes.find(n => n.id === target(condition,'no'))?.type).toBe('end')
    expect(template('blank','en').nodes[1]).toMatchObject({ interaction:{ kind:'message' } })
  })

  it('keeps cyclic, orphaned or incomplete steps visible for repair', () => {
    const { nodes } = template('water','en')
    connect(nodes[3],'next',nodes[1].id)
    const orphan: Step = { type:'delay', id:'orphan', x:0, y:0, seconds:5, next:'' }
    nodes.push(orphan)
    arrange(nodes)
    expect(new Set(nodes.map(n => n.x + ',' + n.y)).size).toBe(nodes.length)
    const once = JSON.stringify(nodes)
    arrange(nodes)
    expect(JSON.stringify(nodes)).toBe(once)
    expect([20000,-15000,24.6].map(clipped)).toEqual([10000,-10000,25])
  })
})
