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
  lastType: Exclude<CanvasGridType, 'none'>
  color: string
  opacity: number
  gap: number
  adaptive: boolean
}

export interface CanvasAppearance {
  background: CanvasBackground
  grid: CanvasGrid
}

export interface CanvasAppearancePreset {
  id: string
  name: string
  description: string
  appearance: CanvasAppearance
}

export interface CanvasAppearancePayload extends CanvasAppearance {
  imageUrl?: string | null
  presets?: CanvasAppearancePreset[]
  customPresets?: CanvasAppearancePreset[]
  imageUrls?: Record<string, string>
  activePresetId?: string | null
  gridVisible?: boolean
  darkBackground?: boolean
  complexBackground?: boolean
}

export interface CanvasAppearanceState {
  appearance: CanvasAppearance
  imageUrl: string | null
  presets: CanvasAppearancePreset[]
  customPresets: CanvasAppearancePreset[]
  imageUrls: Record<string, string>
  activePresetId: string | null
  gridVisible: boolean
  darkBackground: boolean
  complexBackground: boolean
}
