import { useEffect, useRef, useState, type CSSProperties } from 'react'
import type {
  CanvasAppearancePreset,
  CanvasGrid,
} from '../appearance/types'
import { postBridgeMessage } from '../services/bridge'

interface CanvasAppearanceMenuProps {
  presets: CanvasAppearancePreset[]
  customPresets: CanvasAppearancePreset[]
  imageUrls: Record<string, string>
  activePresetId: string | null
  gridVisible: boolean
}

export function CanvasAppearanceMenu({
  presets,
  customPresets,
  imageUrls,
  activePresetId,
  gridVisible,
}: CanvasAppearanceMenuProps) {
  const [isOpen, setIsOpen] = useState(false)
  const rootRef = useRef<HTMLDivElement | null>(null)

  useEffect(() => {
    if (!isOpen) return
    const closeOnPointerDown = (event: PointerEvent) => {
      if (event.target instanceof Node && !rootRef.current?.contains(event.target))
        setIsOpen(false)
    }
    const closeOnEscape = (event: KeyboardEvent) => {
      if (event.key === 'Escape') setIsOpen(false)
    }
    document.addEventListener('pointerdown', closeOnPointerDown)
    document.addEventListener('keydown', closeOnEscape)
    return () => {
      document.removeEventListener('pointerdown', closeOnPointerDown)
      document.removeEventListener('keydown', closeOnEscape)
    }
  }, [isOpen])

  const applyPreset = (presetId: string) =>
    postBridgeMessage('canvas_preset_apply', { presetId })

  return (
    <div className="canvas-appearance-anchor" ref={rootRef}>
      <button
        type="button"
        className="canvas-view-appearance"
        onClick={() => setIsOpen(open => !open)}
        title="画布外观"
        aria-label="画布外观"
        aria-haspopup="dialog"
        aria-expanded={isOpen}>
        <span className="canvas-appearance-glyph" aria-hidden="true">&#xE790;</span>
      </button>
      {isOpen && (
        <div
          className="canvas-appearance-popover"
          role="dialog"
          aria-label="画布外观快捷设置"
          onPointerDown={event => event.stopPropagation()}>
          <div className="canvas-appearance-popover-title">画布外观</div>
          <div className="canvas-preset-grid" aria-label="背景预设">
            {presets.map(preset => (
              <PresetButton
                key={preset.id}
                preset={preset}
                imageUrls={imageUrls}
                selected={activePresetId === preset.id}
                onSelect={applyPreset}
              />
            ))}
          </div>
          {customPresets.length > 0 && (
            <>
              <div className="canvas-preset-section-title">自定义</div>
              <div className="canvas-preset-grid" aria-label="自定义背景预设">
                {customPresets.map(preset => (
                  <PresetButton
                    key={preset.id}
                    preset={preset}
                    imageUrls={imageUrls}
                    selected={activePresetId === preset.id}
                    onSelect={applyPreset}
                  />
                ))}
              </div>
            </>
          )}
          <label className="canvas-grid-toggle">
            <span>显示网格</span>
            <input
              type="checkbox"
              checked={gridVisible}
              onChange={event => postBridgeMessage('canvas_grid_visibility', { visible: event.target.checked })}
            />
          </label>
          <div className="canvas-appearance-actions">
            <button type="button" onClick={() => postBridgeMessage('canvas_reset_appearance')}>
              恢复默认
            </button>
            <button type="button" onClick={() => postBridgeMessage('open_canvas_appearance_settings')}>
              高级外观设置…
            </button>
          </div>
        </div>
      )}
    </div>
  )
}

interface PresetButtonProps {
  preset: CanvasAppearancePreset
  imageUrls: Record<string, string>
  selected: boolean
  onSelect: (presetId: string) => void
}

function PresetButton({ preset, imageUrls, selected, onSelect }: PresetButtonProps) {
  const background = preset.appearance.background
  const grid = preset.appearance.grid
  const previewUrl = background.type === 'image'
    ? imageUrls[background.image.assetId] ?? null
    : null
  const rootStyle: CSSProperties = {
    backgroundColor: background.color,
    backgroundImage: background.type === 'gradient'
      ? `linear-gradient(${background.gradient.angle}deg, ${background.gradient.startColor}, ${background.gradient.endColor})`
      : undefined,
  }
  const imageStyle: CSSProperties | null = previewUrl
    ? {
        backgroundImage: `url("${previewUrl}")`,
        backgroundPosition: 'center',
        backgroundRepeat: background.image.fit === 'tile' ? 'repeat' : 'no-repeat',
        backgroundSize: background.image.fit === 'cover'
          ? 'cover'
          : background.image.fit === 'contain'
            ? 'contain'
            : 'auto',
        opacity: background.image.opacity,
      }
    : null
  const gridSvg = buildGridSvg(grid)

  return (
    <button
      type="button"
      className={`canvas-preset-button${selected ? ' is-selected' : ''}`}
      onClick={() => onSelect(preset.id)}
      aria-pressed={selected}
      title={preset.name}>
      <span className="canvas-preset-thumbnail" style={rootStyle}>
        {imageStyle && <span className="canvas-preset-thumbnail-image" style={imageStyle} />}
        {gridSvg && (
          <span
            className="canvas-preset-thumbnail-grid"
            style={{ backgroundImage: `url("data:image/svg+xml,${encodeURIComponent(gridSvg)}")` }}
          />
        )}
        {selected && <span className="canvas-preset-check" aria-hidden="true">✓</span>}
      </span>
      <span className="canvas-preset-name">{preset.name}</span>
    </button>
  )
}

function buildGridSvg(grid: CanvasGrid): string | null {
  if (grid.type === 'none') return null
  const gap = Math.round(Math.max(8, Math.min(24, grid.gap * 0.6)) * 10) / 10
  const center = gap / 2
  const color = grid.color
  const marker = grid.type === 'dots'
    ? `<circle cx="${center}" cy="${center}" r="0.8" fill="${color}"/>`
    : grid.type === 'cross'
      ? `<path d="M${center - 2} ${center}H${center + 2} M${center} ${center - 2}V${center + 2}" fill="none" stroke="${color}" stroke-width="1"/>`
      : `<path d="M${center} 0V${gap} M0 ${center}H${gap}" fill="none" stroke="${color}" stroke-width="1"/>`

  if (grid.type === 'majorMinor') {
    const majorGap = gap * 5
    const majorCenter = majorGap / 2
    return `<svg xmlns="http://www.w3.org/2000/svg" width="96" height="64"><defs>`
      + `<pattern id="minor" width="${gap}" height="${gap}" patternUnits="userSpaceOnUse"><path d="M${center} 0V${gap} M0 ${center}H${gap}" fill="none" stroke="${color}" stroke-width="0.8"/></pattern>`
      + `<pattern id="major" width="${majorGap}" height="${majorGap}" patternUnits="userSpaceOnUse"><path d="M${majorCenter} 0V${majorGap} M0 ${majorCenter}H${majorGap}" fill="none" stroke="${color}" stroke-width="1.3"/></pattern>`
      + `</defs><rect width="100%" height="100%" fill="url(#minor)" opacity="${grid.opacity * 0.58}"/>`
      + `<rect width="100%" height="100%" fill="url(#major)" opacity="${grid.opacity}"/></svg>`
  }

  return `<svg xmlns="http://www.w3.org/2000/svg" width="96" height="64">`
    + `<defs><pattern id="grid" width="${gap}" height="${gap}" patternUnits="userSpaceOnUse">${marker}</pattern></defs>`
    + `<rect width="100%" height="100%" fill="url(#grid)" opacity="${grid.opacity}"/></svg>`
}
