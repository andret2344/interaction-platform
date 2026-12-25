import { clipped } from './graph'

interface Point { x: number, y: number }

// Keep the horizontal positions in the file. Only a deliberate move writes new coordinates.
const across = 1.4
const down = 0.49
export function onCanvas({ x, y }: Point, vertical: boolean): Point {
  return vertical ? { x:y * across, y:x * down } : { x, y }
}
export function inFile({ x, y }: Point, vertical: boolean): Point {
  return { x:clipped(vertical ? y / down : x), y:clipped(vertical ? x / across : y) }
}

/** Estimate the scale of a fit in each reading direction, using the step card and tool row bounds. */
export function preferVertical(nodes: Point[], width: number, height: number) {
  if (!nodes.length || !width || !height) return false
  const dx = nodes.map(n => n.x), dy = nodes.map(n => n.y)
  const spanX = Math.max(...dx) - Math.min(...dx)
  const spanY = Math.max(...dy) - Math.min(...dy)
  const scale = (w: number, h: number) => Math.min((width-28)/(w+186), (height-86)/(h+86))
  const horizontal = scale(spanX,spanY)
  return horizontal < 1 && scale(spanY * across,spanX * down) > horizontal * 1.08
}
