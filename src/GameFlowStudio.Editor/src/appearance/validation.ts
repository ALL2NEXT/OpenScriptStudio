import { DEFAULT_CANVAS_APPEARANCE, cloneCanvasAppearance } from './defaults.ts'
import type {
  CanvasAppearance,
  CanvasAppearancePayload,
  CanvasBackgroundType,
  CanvasGridType,
  CanvasImageFit,
} from './types.ts'

export const CANVAS_ASSET_ORIGIN = 'https://canvas-assets.gameflow'

const BACKGROUND_TYPES = new Set<CanvasBackgroundType>(['solid', 'gradient', 'image'])
const IMAGE_FITS = new Set<CanvasImageFit>(['cover', 'contain', 'tile', 'center'])
const GRID_TYPES = new Set<CanvasGridType>(['none', 'dots', 'lines', 'cross', 'majorMinor'])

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
      type: normalizeChoice(grid?.type, GRID_TYPES, defaults.grid.type),
      color: normalizeColor(grid?.color, defaults.grid.color),
      opacity: clampNumber(grid?.opacity, 0, 1, defaults.grid.opacity),
      gap: clampNumber(grid?.gap, 8, 160, defaults.grid.gap),
      adaptive: typeof grid?.adaptive === 'boolean' ? grid.adaptive : defaults.grid.adaptive,
    },
  }
}

export function normalizeCanvasAppearancePayload(input: unknown): {
  appearance: CanvasAppearance
  imageUrl: string | null
} {
  const appearance = normalizeCanvasAppearance(input)
  const root = readRecord(input)
  const imageUrl = appearance.background.type === 'image'
    ? normalizeCanvasImageUrl(root?.imageUrl, appearance.background.image.assetId)
    : null
  return { appearance, imageUrl }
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
    ) < 0.32
  }
  const rgb = parseHexRgb(background.color)
  return rgb ? relativeLuminance(rgb[0], rgb[1], rgb[2]) < 0.32 : false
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

export function toCanvasAppearancePayload(
  appearance: CanvasAppearance,
  imageUrl: string | null,
): CanvasAppearancePayload {
  return {
    ...cloneCanvasAppearance(appearance),
    imageUrl,
  }
}
