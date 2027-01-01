import type { CanvasAppearance } from './types'

export const DEFAULT_CANVAS_APPEARANCE: Readonly<CanvasAppearance> = {
  background: {
    type: 'solid',
    color: '#FFFFFF',
    gradient: {
      startColor: '#F7FAFC',
      endColor: '#DCE7F2',
      angle: 135,
    },
    image: {
      assetId: '',
      fit: 'cover',
      opacity: 1,
    },
  },
  grid: {
    type: 'dots',
    lastType: 'dots',
    color: '#CFD9E3',
    opacity: 0.55,
    gap: 22,
    adaptive: false,
  },
}

export function createDefaultCanvasAppearance(): CanvasAppearance {
  return cloneCanvasAppearance(DEFAULT_CANVAS_APPEARANCE)
}

export function cloneCanvasAppearance(appearance: CanvasAppearance): CanvasAppearance {
  return {
    background: {
      type: appearance.background.type,
      color: appearance.background.color,
      gradient: { ...appearance.background.gradient },
      image: { ...appearance.background.image },
    },
    grid: { ...appearance.grid },
  }
}
