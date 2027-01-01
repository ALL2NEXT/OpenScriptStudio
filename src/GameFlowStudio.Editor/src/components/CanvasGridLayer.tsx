import { useCallback } from 'react'
import { Background, BackgroundVariant, useStore } from '@xyflow/react'
import { getAdaptiveGridMultiplier, MAJOR_GRID_MULTIPLIER } from '../appearance/grid'
import type { CanvasGrid } from '../appearance/types'

interface CanvasGridLayerProps {
  grid: CanvasGrid
}

export function CanvasGridLayer({ grid }: CanvasGridLayerProps) {
  const multiplier = useStore(useCallback(
    state => getAdaptiveGridMultiplier(grid.gap, state.transform[2], grid.adaptive),
    [grid.adaptive, grid.gap],
  ))

  if (grid.type === 'none') return null

  const gap = grid.gap * multiplier
  const common = {
    gap,
    color: 'var(--canvas-grid)',
    className: 'canvas-grid-layer',
  }

  if (grid.type === 'majorMinor') {
    return (
      <>
        <Background
          {...common}
          id="minor"
          variant={BackgroundVariant.Lines}
          lineWidth={0.8}
          style={{ opacity: grid.opacity * 0.58 }}
        />
        <Background
          {...common}
          id="major"
          variant={BackgroundVariant.Lines}
          gap={gap * MAJOR_GRID_MULTIPLIER}
          lineWidth={1.25}
          style={{ opacity: grid.opacity }}
        />
      </>
    )
  }

  const variant = grid.type === 'dots'
    ? BackgroundVariant.Dots
    : grid.type === 'cross'
      ? BackgroundVariant.Cross
      : BackgroundVariant.Lines

  return (
    <Background
      {...common}
      id={grid.type}
      variant={variant}
      size={grid.type === 'dots' ? 1.2 : grid.type === 'cross' ? Math.min(6, Math.max(4, gap * 0.18)) : undefined}
      lineWidth={1}
      style={{ opacity: grid.opacity }}
    />
  )
}
