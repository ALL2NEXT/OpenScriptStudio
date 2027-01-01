import { DEFAULT_CANVAS_APPEARANCE, cloneCanvasAppearance } from './defaults.ts'
import type { CanvasAppearance, CanvasAppearancePreset, CanvasGridType } from './types.ts'

function createPreset(
  id: string,
  name: string,
  description: string,
  backgroundColor: string,
  gridType: CanvasGridType,
  gridColor: string,
  gridOpacity: number,
  gridGap: number,
  adaptive: boolean,
): CanvasAppearancePreset {
  const appearance = cloneCanvasAppearance(DEFAULT_CANVAS_APPEARANCE)
  appearance.background.type = 'solid'
  appearance.background.color = backgroundColor
  appearance.grid = {
    type: gridType,
    color: gridColor,
    opacity: gridOpacity,
    gap: gridGap,
    adaptive,
  }
  return { id, name, description, appearance }
}

export const CANVAS_APPEARANCE_PRESETS: readonly CanvasAppearancePreset[] = [
  createPreset('default', '默认', '应用默认的经典点阵画布', '#FFFFFF', 'dots', '#CFD9E3', 0.55, 22, false),
  createPreset('classic-dots', '经典点阵', '简洁、低干扰的默认画布', '#FFFFFF', 'dots', '#CFD9E3', 0.55, 22, false),
  createPreset('light-gray-dots', '浅灰点阵', '柔和的中性灰画布', '#F8F9FB', 'dots', '#B6BEC9', 0.7, 24, true),
  createPreset('engineering-grid', '工程方格', '主次分明的精细网格', '#F5F6F8', 'majorMinor', '#CDD3DA', 0.78, 24, true),
  createPreset('dark-blueprint', '深色蓝图', '低亮度工程蓝图', '#192532', 'majorMinor', '#354A60', 0.86, 28, true),
  createPreset('dark-dots', '深色点阵', '克制的深色点阵', '#24262B', 'dots', '#51555F', 0.78, 24, true),
  createPreset('warm-paper', '暖色纸张', '温润的纸张质感', '#EAE6DD', 'dots', '#C4BAA9', 0.66, 24, true),
  createPreset('minimal-solid', '纯色极简', '专注内容的纯净底色', '#F0F2F5', 'none', '#CFD9E3', 0.55, 22, false),
]

export function getPresetById(id: string): CanvasAppearance | null {
  const preset = CANVAS_APPEARANCE_PRESETS.find(candidate => candidate.id === id)
  return preset ? cloneCanvasAppearance(preset.appearance) : null
}
