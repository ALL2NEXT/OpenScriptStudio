import assert from 'node:assert/strict'
import { readFileSync } from 'node:fs'
import { resolve } from 'node:path'
import test from 'node:test'
import { DEFAULT_CANVAS_APPEARANCE, cloneCanvasAppearance } from '../src/appearance/defaults.ts'
import {
  getAdaptiveGridMultiplier,
  getEffectiveGridGap,
  MAJOR_GRID_MULTIPLIER,
  MINIMUM_GRID_SCREEN_GAP,
} from '../src/appearance/grid.ts'
import {
  DARK_BACKGROUND_LUMINANCE_THRESHOLD,
  isDarkCanvasBackground,
  normalizeCanvasAppearance,
  normalizeCanvasAppearancePayload,
  normalizeCanvasImageUrl,
} from '../src/appearance/validation.ts'

interface ContractPreset {
  id: string
  name: string
  backgroundColor: string
  gridType: string
  gridColor: string
  gridOpacity: number
  gridGap: number
  adaptive: boolean
}

const contract = JSON.parse(
  readFileSync(resolve('..', '..', 'tests', 'canvas-appearance-contract.json'), 'utf8'),
) as {
  defaults: typeof DEFAULT_CANVAS_APPEARANCE
  rules: {
    majorGridMultiplier: number
    minimumGridScreenGap: number
    darkBackgroundLuminanceThreshold: number
    maximumCustomPresets: number
    maximumPresetNameLength: number
  }
  presets: ContractPreset[]
}

test('默认画布外观与共享跨端契约保持一致', () => {
  assert.deepEqual(DEFAULT_CANVAS_APPEARANCE, contract.defaults)
  assert.equal(MAJOR_GRID_MULTIPLIER, contract.rules.majorGridMultiplier)
  assert.equal(MINIMUM_GRID_SCREEN_GAP, contract.rules.minimumGridScreenGap)
  assert.equal(DARK_BACKGROUND_LUMINANCE_THRESHOLD, contract.rules.darkBackgroundLuminanceThreshold)
  assert.equal(DEFAULT_CANVAS_APPEARANCE.grid.lastType, 'dots')
})

test('六个内置预设由宿主下发且前端保持顺序与选中标识', () => {
  const presets = contract.presets.map(preset => ({
    id: preset.id,
    name: preset.name,
    description: '',
    appearance: {
      background: {
        ...cloneCanvasAppearance(DEFAULT_CANVAS_APPEARANCE).background,
        type: 'solid',
        color: preset.backgroundColor,
      },
      grid: {
        ...DEFAULT_CANVAS_APPEARANCE.grid,
        type: preset.gridType,
        lastType: preset.gridType === 'none' ? 'dots' : preset.gridType,
        color: preset.gridColor,
        opacity: preset.gridOpacity,
        gap: preset.gridGap,
        adaptive: preset.adaptive,
      },
    },
  }))

  const payload = normalizeCanvasAppearancePayload({
    ...DEFAULT_CANVAS_APPEARANCE,
    presets,
    customPresets: [],
    activePresetId: 'engineering',
    imageUrl: null,
  })

  assert.deepEqual(payload.presets.map(preset => preset.name), ['经典', '浅灰', '工程', '蓝图', '暗夜', '暖纸'])
  assert.equal(payload.activePresetId, 'engineering')
})

test('自定义配置不会被错误标记为预设', () => {
  const payload = normalizeCanvasAppearancePayload({
    ...DEFAULT_CANVAS_APPEARANCE,
    presets: contract.presets.map(preset => ({
      id: preset.id,
      name: preset.name,
      description: '',
      appearance: DEFAULT_CANVAS_APPEARANCE,
    })),
    customPresets: [{
      id: 'custom-team',
      name: '团队',
      description: '自定义预设',
      appearance: DEFAULT_CANVAS_APPEARANCE,
    }],
    activePresetId: 'not-a-preset',
  })

  assert.equal(payload.activePresetId, null)
})

test('主次网格经过桥接归一化后保持类型和自定义值', () => {
  const normalized = normalizeCanvasAppearance({
    ...DEFAULT_CANVAS_APPEARANCE,
    grid: { ...DEFAULT_CANVAS_APPEARANCE.grid, type: 'majorMinor', gap: 28 },
  })

  assert.equal(normalized.grid.type, 'majorMinor')
  assert.equal(normalized.grid.lastType, 'majorMinor')
  assert.equal(normalized.grid.gap, 28)
})

test('关闭网格后保留上次类型，重新启用时可恢复参数', () => {
  const hidden = normalizeCanvasAppearance({
    ...DEFAULT_CANVAS_APPEARANCE,
    grid: {
      ...DEFAULT_CANVAS_APPEARANCE.grid,
      type: 'none',
      lastType: 'cross',
      gap: 42,
      opacity: 0.8,
      adaptive: true,
    },
  })

  assert.equal(hidden.grid.type, 'none')
  assert.equal(hidden.grid.lastType, 'cross')
  assert.equal(hidden.grid.gap, 42)
  assert.equal(hidden.grid.opacity, 0.8)
  assert.equal(hidden.grid.adaptive, true)
})

test('外观校验会钳制范围并回退无效类型、颜色与资源标识', () => {
  const normalized = normalizeCanvasAppearance({
    background: {
      type: 'image',
      color: 'invalid',
      gradient: { startColor: '#abc', endColor: '#123456', angle: -90 },
      image: { assetId: '../outside.png', fit: 'stretch', opacity: -5 },
    },
    grid: {
      type: 'unknown',
      lastType: 'unknown',
      color: 'cfd9e3',
      opacity: 3,
      gap: 1,
      adaptive: true,
    },
  })

  assert.equal(normalized.background.type, 'solid')
  assert.equal(normalized.background.color, '#FFFFFF')
  assert.equal(normalized.background.gradient.startColor, '#F7FAFC')
  assert.equal(normalized.background.gradient.endColor, '#123456')
  assert.equal(normalized.background.gradient.angle, 270)
  assert.equal(normalized.background.image.assetId, '')
  assert.equal(normalized.background.image.fit, 'cover')
  assert.equal(normalized.background.image.opacity, 0)
  assert.equal(normalized.grid.type, 'dots')
  assert.equal(normalized.grid.lastType, 'dots')
  assert.equal(normalized.grid.color, '#CFD9E3')
  assert.equal(normalized.grid.opacity, 1)
  assert.equal(normalized.grid.gap, 8)
  assert.equal(normalized.grid.adaptive, true)
})

test('图片资源仅接受受控虚拟主机与匹配的资源标识', () => {
  const assetId = 'canvas-0123456789abcdef0123456789abcdef.png'
  assert.equal(
    normalizeCanvasImageUrl(`https://canvas-assets.gameflow/${assetId}`, assetId),
    `https://canvas-assets.gameflow/${assetId}`,
  )
  assert.equal(normalizeCanvasImageUrl(`https://example.com/${assetId}`, assetId), null)
  assert.equal(normalizeCanvasImageUrl('file:///C:/secret.png', assetId), null)
  assert.equal(normalizeCanvasImageUrl(`https://canvas-assets.gameflow/${assetId}?x=1`, assetId), null)

  const payload = normalizeCanvasAppearancePayload({
    background: {
      type: 'image',
      color: '#FFFFFF',
      image: { assetId, fit: 'cover', opacity: 1 },
    },
    grid: DEFAULT_CANVAS_APPEARANCE.grid,
    imageUrl: `https://canvas-assets.gameflow/${assetId}`,
    imageUrls: {
      [assetId]: `https://canvas-assets.gameflow/${assetId}`,
      '../outside.png': 'file:///outside.png',
    },
  })
  assert.equal(payload.appearance.background.type, 'image')
  assert.equal(payload.imageUrl, `https://canvas-assets.gameflow/${assetId}`)
  assert.deepEqual(payload.imageUrls, { [assetId]: `https://canvas-assets.gameflow/${assetId}` })
})

test('自适应网格在极端缩放下按二次幂降低纹理密度', () => {
  assert.equal(getAdaptiveGridMultiplier(22, 1, false), 1)
  assert.equal(getAdaptiveGridMultiplier(22, 1, true), 1)
  assert.equal(getAdaptiveGridMultiplier(22, 0.5, true), 2)
  assert.equal(getAdaptiveGridMultiplier(22, 0.2, true), 4)
  assert.equal(getAdaptiveGridMultiplier(22, 0.01, true), 64)
  assert.ok(22 * 0.2 * getAdaptiveGridMultiplier(22, 0.2, true) >= MINIMUM_GRID_SCREEN_GAP)
  const grid = { ...DEFAULT_CANVAS_APPEARANCE.grid, adaptive: true }
  assert.equal(getEffectiveGridGap(grid, 0.2), 88)
})

test('背景亮度判断覆盖浅色、深色与渐变画布', () => {
  const dark = normalizeCanvasAppearance({
    ...DEFAULT_CANVAS_APPEARANCE,
    background: { ...DEFAULT_CANVAS_APPEARANCE.background, color: '#192532' },
  })
  const darkGradient = normalizeCanvasAppearance({
    ...DEFAULT_CANVAS_APPEARANCE,
    background: {
      ...DEFAULT_CANVAS_APPEARANCE.background,
      type: 'gradient',
      gradient: { startColor: '#111111', endColor: '#222222', angle: 135 },
    },
  })
  assert.equal(isDarkCanvasBackground(DEFAULT_CANVAS_APPEARANCE), false)
  assert.equal(isDarkCanvasBackground(dark), true)
  assert.equal(isDarkCanvasBackground(darkGradient), true)
})

test('快捷入口使用宿主预设与轻量消息并保留语义颜色变量', () => {
  const menu = readFileSync(resolve('src', 'components', 'CanvasAppearanceMenu.tsx'), 'utf8')
  const css = readFileSync(resolve('src', 'index.css'), 'utf8')
  const app = readFileSync(resolve('src', 'App.tsx'), 'utf8')
  const bridge = readFileSync(resolve('src', 'hooks', 'useEditorBridge.ts'), 'utf8')
  const mainViewModel = readFileSync(
    resolve('..', 'GameFlowStudio.Desktop', 'ViewModels', 'MainViewModel.cs'),
    'utf8',
  )

  assert.match(menu, /canvas_preset_apply/)
  assert.match(menu, /canvas_grid_visibility/)
  assert.match(menu, /canvas_reset_appearance/)
  assert.match(menu, /open_canvas_appearance_settings/)
  assert.match(menu, /activePresetId === preset\.id/)
  assert.match(app, /<CanvasAppearanceMenu/)
  assert.match(bridge, /case 'update_canvas_appearance'/)
  assert.match(mainViewModel, /case "canvas_preset_apply"/)
  assert.match(mainViewModel, /case "canvas_grid_visibility"/)
  assert.match(mainViewModel, /case "canvas_reset_appearance"/)
  assert.match(mainViewModel, /case "open_canvas_appearance_settings"/)
  assert.match(mainViewModel, /PersistCanvasAppearanceChangeAsync/)
  for (const variable of [
    '--canvas-bg',
    '--canvas-grid',
    '--canvas-edge',
    '--canvas-edge-selected',
    '--canvas-handle',
    '--canvas-selection',
    '--canvas-selection-border',
  ]) assert.match(css, new RegExp(variable))
})

test('装饰层不拦截交互且快捷菜单不触发工作流变更', () => {
  const background = readFileSync(resolve('src', 'components', 'CanvasBackground.tsx'), 'utf8')
  const grid = readFileSync(resolve('src', 'components', 'CanvasGridLayer.tsx'), 'utf8')
  const menu = readFileSync(resolve('src', 'components', 'CanvasAppearanceMenu.tsx'), 'utf8')
  const css = readFileSync(resolve('src', 'index.css'), 'utf8')
  const app = readFileSync(resolve('src', 'App.tsx'), 'utf8')

  assert.doesNotMatch(background, /useViewport|useReactFlow|onPointer|onMouse|onClick/)
  assert.doesNotMatch(menu, /document_changed|markChanged|document_changed/)
  assert.match(css, /\.canvas-background-layer,[\s\S]*?pointer-events:\s*none;/)
  assert.match(css, /\.canvas-background-layer\s*\{[\s\S]*?position:\s*absolute;[\s\S]*?inset:\s*0;/)
  assert.match(css, /\.canvas-appearance-complex \.react-flow__edge-path/)
  assert.match(grid, /<Background/)
  assert.match(grid, /id="minor"[\s\S]*?id="major"/)
  assert.match(grid, /getAdaptiveGridMultiplier/)
  assert.match(app, /<CanvasBackground appearance=\{appearance\} imageUrl=\{imageUrl\}/)
  assert.match(app, /<CanvasGridLayer grid=\{appearance\.grid\}/)
})
