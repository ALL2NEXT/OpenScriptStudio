import { DEFAULT_CANVAS_APPEARANCE, cloneCanvasAppearance, createDefaultCanvasAppearance } from './defaults.ts'
import type {
  CanvasAppearance,
  CanvasAppearancePreset,
  CanvasAppearanceState,
  CanvasBackgroundType,
  CanvasGridType,
  CanvasImageFit,
} from './types.ts'

export const CANVAS_ASSET_ORIGIN = 'https://canvas-assets.gameflow'
export const DARK_BACKGROUND_LUMINANCE_THRESHOLD = 0.32

const BACKGROUND_TYPES = new Set<CanvasBackgroundType>(['solid', 'gradient', 'image'])
const IMAGE_FITS = new Set<CanvasImageFit>(['cover', 'contain', 'tile', 'center'])
const GRID_TYPES = new Set<CanvasGridType>(['none', 'dots', 'lines', 'cross', 'majorMinor'])
const VISIBLE_GRID_TYPES = new Set<Exclude<CanvasGridType, 'none'>>(['dots', 'lines', 'cross', 'majorMinor'])

export function normalizeCanvasAppearance(input: unknown): CanvasAppearance {
  const defaults = cloneCanvasAppearance(DEFAULT_CANVAS_APPEARANCE)
  const root = readRecord(input)
  if (!root) return defaults

  const background = readRecord(root.background)
  const gradient = readRecord(background?.gradient)
  const image = readRecord(background?.image)
  const grid = readRecord(root.grid)

  const backgroundType = normalizeChoice(background?.type, BACKGROUND_TYPES, defaults.background.type)
  const assetId = normalizeAssetId(image?.assetId)
  const backgroundColor = normalizeColor(background?.color, defaults.background.color)
  const gridType = normalizeChoice(grid?.type, GRID_TYPES, defaults.grid.type)
  const storedLastType = normalizeChoice(
    grid?.lastType,
    VISIBLE_GRID_TYPES,
    defaults.grid.lastType,
  )
  const lastType = gridType === 'none' ? storedLastType : gridType

  return {
    background: {
      type: backgroundType === 'image' && !assetId ? 'solid' : backgroundType,
      color: backgroundType === 'image' && !assetId ? defaults.background.color : backgroundColor,
      gradient: {
        startColor: normalizeColor(gradient?.startColor, defaults.background.gradient.startColor),
        endColor: normalizeColor(gradient?.endColor, defaults.background.gradient.endColor),
        angle: normalizeAngle(gradient?.angle, defaults.background.gradient.angle),
      },
      image: {
        assetId,
        fit: normalizeChoice(image?.fit, IMAGE_FITS, defaults.background.image.fit),
        opacity: clampNumber(image?.opacity, 0, 1, defaults.background.image.opacity),
      },
    },
    grid: {
      type: gridType,
      lastType,
      color: normalizeColor(grid?.color, defaults.grid.color),
      opacity: clampNumber(grid?.opacity, 0, 1, defaults.grid.opacity),
      gap: clampNumber(grid?.gap, 8, 160, defaults.grid.gap),
      adaptive: typeof grid?.adaptive === 'boolean' ? grid.adaptive : defaults.grid.adaptive,
    },
  }
}

export function normalizeCanvasAppearancePayload(input: unknown): CanvasAppearanceState {
  const appearance = normalizeCanvasAppearance(input)
  const root = readRecord(input)
  const imageUrl = appearance.background.type === 'image'
    ? normalizeCanvasImageUrl(root?.imageUrl, appearance.background.image.assetId)
    : null
  const presets = normalizePresets(root?.presets, false)
  const customPresets = normalizePresets(root?.customPresets, true)
  const imageUrls = normalizeImageUrlMap(root?.imageUrls)
  const activePresetId = normalizeActivePresetId(root?.activePresetId, presets, customPresets)

  return {
    appearance,
    imageUrl,
    presets,
    customPresets,
    imageUrls,
    activePresetId,
    gridVisible: appearance.grid.type !== 'none',
    darkBackground: typeof root?.darkBackground === 'boolean'
      ? root.darkBackground
      : isDarkCanvasBackground(appearance),
    complexBackground: typeof root?.complexBackground === 'boolean'
      ? root.complexBackground
      : appearance.background.type !== 'solid',
  }
}

export function createInitialCanvasAppearanceState(): CanvasAppearanceState {
  const appearance = createDefaultCanvasAppearance()
  return {
    appearance,
    imageUrl: null,
    presets: [],
    customPresets: [],
    imageUrls: {},
    activePresetId: null,
    gridVisible: appearance.grid.type !== 'none',
    darkBackground: false,
    complexBackground: false,
  }
}

export function normalizeCanvasImageUrl(value: unknown, assetId: string): string | null {
  if (typeof value !== 'string' || !isValidAssetId(assetId)) return null
  try {
    const url = new URL(value)
    if (url.origin !== CANVAS_ASSET_ORIGIN
      || url.pathname !== `/${assetId}`
      || url.search.length > 0
      || url.hash.length > 0) return null
    return url.href
  } catch {
    return null
  }
}

export function isDarkCanvasBackground(appearance: CanvasAppearance): boolean {
  const background = appearance.background
  if (background.type === 'gradient') {
    const start = parseHexRgb(background.gradient.startColor)
    const end = parseHexRgb(background.gradient.endColor)
    if (!start || !end) return false
    return relativeLuminance(
      (start[0] + end[0]) / 2,
      (start[1] + end[1]) / 2,
      (start[2] + end[2]) / 2,
    ) < DARK_BACKGROUND_LUMINANCE_THRESHOLD
  }
  const rgb = parseHexRgb(background.color)
  return rgb ? relativeLuminance(rgb[0], rgb[1], rgb[2]) < DARK_BACKGROUND_LUMINANCE_THRESHOLD : false
}

export function normalizeColor(value: unknown, fallback: string): string {
  if (typeof value !== 'string') return fallback
  const trimmed = value.trim()
  const candidate = trimmed.startsWith('#') ? trimmed : `#${trimmed}`
  return /^#[0-9a-fA-F]{6}$/.test(candidate) ? candidate.toUpperCase() : fallback
}

export function isValidAssetId(value: unknown): value is string {
  return typeof value === 'string'
    && value.length > 0
    && value.length <= 96
    && /^[a-zA-Z0-9][a-zA-Z0-9._-]*$/.test(value)
    && !value.includes('..')
}

function normalizePresets(value: unknown, custom: boolean): CanvasAppearancePreset[] {
  if (!Array.isArray(value)) return []
  const result: CanvasAppearancePreset[] = []
  const ids = new Set<string>()
  for (const item of value) {
    if (result.length >= 32) break
    const record = readRecord(item)
    if (!record || typeof record.id !== 'string') continue
    const id = record.id.trim()
    if (!id || ids.has(id) || (custom && !isValidCustomPresetId(id))) continue
    const name = typeof record.name === 'string' && record.name.trim()
      ? record.name.trim().slice(0, 40)
      : '未命名预设'
    ids.add(id)
    result.push({
      id,
      name,
      description: typeof record.description === 'string' ? record.description : '',
      appearance: normalizeCanvasAppearance(record.appearance),
    })
  }
  return result
}

function normalizeImageUrlMap(value: unknown): Record<string, string> {
  const record = readRecord(value)
  if (!record) return {}
  const result: Record<string, string> = {}
  for (const [assetId, url] of Object.entries(record)) {
    const normalized = normalizeCanvasImageUrl(url, assetId)
    if (normalized) result[assetId] = normalized
  }
  return result
}

function normalizeActivePresetId(
  value: unknown,
  presets: CanvasAppearancePreset[],
  customPresets: CanvasAppearancePreset[],
): string | null {
  if (typeof value !== 'string') return null
  return [...presets, ...customPresets].some(preset => preset.id === value) ? value : null
}

function isValidCustomPresetId(value: string): boolean {
  return /^custom-[a-zA-Z0-9-]{1,65}$/.test(value)
}

function normalizeAssetId(value: unknown): string {
  return isValidAssetId(value) ? value.trim() : ''
}

function normalizeAngle(value: unknown, fallback: number): number {
  if (typeof value !== 'number' || !Number.isFinite(value)) return fallback
  const normalized = ((value % 360) + 360) % 360
  return Math.round(normalized * 100) / 100
}

function clampNumber(value: unknown, minimum: number, maximum: number, fallback: number): number {
  if (typeof value !== 'number' || !Number.isFinite(value)) return fallback
  return Math.min(maximum, Math.max(minimum, value))
}

function normalizeChoice<T extends string>(value: unknown, choices: Set<T>, fallback: T): T {
  if (typeof value !== 'string') return fallback
  const candidate = value.trim().toLowerCase()
  for (const choice of choices) {
    if (choice.toLowerCase() === candidate) return choice
  }
  return fallback
}

function parseHexRgb(value: string): [number, number, number] | null {
  if (!/^#[0-9a-fA-F]{6}$/.test(value)) return null
  return [
    Number.parseInt(value.slice(1, 3), 16) / 255,
    Number.parseInt(value.slice(3, 5), 16) / 255,
    Number.parseInt(value.slice(5, 7), 16) / 255,
  ]
}

function relativeLuminance(red: number, green: number, blue: number): number {
  const linear = (channel: number) =>
    channel <= 0.04045 ? channel / 12.92 : ((channel + 0.055) / 1.055) ** 2.4
  return 0.2126 * linear(red) + 0.7152 * linear(green) + 0.0722 * linear(blue)
}

function readRecord(value: unknown): Record<string, unknown> | null {
  return typeof value === 'object' && value !== null && !Array.isArray(value)
    ? value as Record<string, unknown>
    : null
}
