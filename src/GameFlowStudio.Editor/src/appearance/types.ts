export type CanvasBackgroundType = 'solid' | 'gradient' | 'image'
export type CanvasImageFit = 'cover' | 'contain' | 'tile' | 'center'
export type CanvasGridType = 'none' | 'dots' | 'lines' | 'cross' | 'majorMinor'

export interface CanvasGradient {
  startColor: string
  endColor: string
  angle: number
}

export interface CanvasImage {
  assetId: string
  fit: CanvasImageFit
  opacity: number
}

export interface CanvasBackground {
  type: CanvasBackgroundType
  color: string
  gradient: CanvasGradient
  image: CanvasImage
}

export interface CanvasGrid {
  type: CanvasGridType
  color: string
  opacity: number
  gap: number
  adaptive: boolean
}

export interface CanvasAppearance {
  background: CanvasBackground
  grid: CanvasGrid
}

export interface CanvasAppearancePayload extends CanvasAppearance {
  imageUrl?: string | null
}

export interface CanvasAppearancePreset {
  id: string
  name: string
  description: string
  appearance: CanvasAppearance
}
