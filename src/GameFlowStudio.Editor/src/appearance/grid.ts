import type { CanvasGrid } from './types.ts'

export const MINIMUM_GRID_SCREEN_GAP = 16
export const MAJOR_GRID_MULTIPLIER = 5

export function getAdaptiveGridMultiplier(gap: number, zoom: number, adaptive: boolean): number {
  if (!adaptive || !Number.isFinite(gap) || gap <= 0 || !Number.isFinite(zoom) || zoom <= 0) return 1
  let multiplier = 1
  while (gap * zoom * multiplier < MINIMUM_GRID_SCREEN_GAP && multiplier < 64)
    multiplier *= 2
  return multiplier
}

export function getEffectiveGridGap(grid: CanvasGrid, zoom: number): number {
  return grid.gap * getAdaptiveGridMultiplier(grid.gap, zoom, grid.adaptive)
}
