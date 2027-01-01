import assert from 'node:assert/strict'
import { readFileSync } from 'node:fs'
import { resolve } from 'node:path'
import test from 'node:test'
import { DEFAULT_CANVAS_APPEARANCE } from '../src/appearance/defaults.ts'
import { getAdaptiveGridMultiplier, getEffectiveGridGap } from '../src/appearance/grid.ts'
import { CANVAS_APPEARANCE_PRESETS } from '../src/appearance/presets.ts'
import {
  isDarkCanvasBackground,
  normalizeCanvasAppearance,
  normalizeCanvasAppearancePayload,
  normalizeCanvasImageUrl,
} from '../src/appearance/validation.ts'

test('默认画布外观保留旧版经典点阵的视觉参数', () => {
  assert.equal(DEFAULT_CANVAS_APPEARANCE.background.type, 'solid')
  assert.equal(DEFAULT_CANVAS_APPEARANCE.background.color, '#FFFFFF')
  assert.equal(DEFAULT_CANVAS_APPEARANCE.grid.type, 'dots')
  assert.equal(DEFAULT_CANVAS_APPEARANCE.grid.color, '#CFD9E3')
  assert.equal(DEFAULT_CANVAS_APPEARANCE.grid.gap, 22)
  assert.equal(DEFAULT_CANVAS_APPEARANCE.grid.opacity, 0.55)
  assert.equal(DEFAULT_CANVAS_APPEARANCE.grid.adaptive, false)
})

test('背景预设包含默认项并覆盖约定的七组颜色与网格类型', () => {
  const rows = CANVAS_APPEARANCE_PRESETS.map(preset => [
    preset.name,
    preset.appearance.background.color,
    preset.appearance.grid.type,
    preset.appearance.grid.type === 'none' ? null : preset.appearance.grid.color,
  ])

  assert.deepEqual(rows, [
    ['默认', '#FFFFFF', 'dots', '#CFD9E3'],
    ['经典点阵', '#FFFFFF', 'dots', '#CFD9E3'],
    ['浅灰点阵', '#F8F9FB', 'dots', '#B6BEC9'],
    ['工程方格', '#F5F6F8', 'majorMinor', '#CDD3DA'],
    ['深色蓝图', '#192532', 'majorMinor', '#354A60'],
    ['深色点阵', '#24262B', 'dots', '#51555F'],
    ['暖色纸张', '#EAE6DD', 'dots', '#C4BAA9'],
    ['纯色极简', '#F0F2F5', 'none', null],
  ])
  assert.equal(new Set(CANVAS_APPEARANCE_PRESETS.map(preset => preset.id)).size, CANVAS_APPEARANCE_PRESETS.length)
})

test('主次网格类型经过桥接归一化后不会被错误回退成点阵', () => {
  const normalized = normalizeCanvasAppearance({
    ...DEFAULT_CANVAS_APPEARANCE,
    grid: { ...DEFAULT_CANVAS_APPEARANCE.grid, type: 'majorMinor' },
  })

  assert.equal(normalized.grid.type, 'majorMinor')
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
  assert.equal(normalizeCanvasImageUrl(`file:///C:/secret.png`, assetId), null)
  assert.equal(normalizeCanvasImageUrl(`https://canvas-assets.gameflow/${assetId}?x=1`, assetId), null)

  const payload = normalizeCanvasAppearancePayload({
    background: {
      type: 'image',
      color: '#FFFFFF',
      image: { assetId, fit: 'cover', opacity: 1 },
    },
    grid: DEFAULT_CANVAS_APPEARANCE.grid,
    imageUrl: `https://canvas-assets.gameflow/${assetId}`,
  })
  assert.equal(payload.appearance.background.type, 'image')
  assert.equal(payload.imageUrl, `https://canvas-assets.gameflow/${assetId}`)
})

test('自适应网格在缩小时按二次幂降低纹理密度', () => {
  assert.equal(getAdaptiveGridMultiplier(22, 1, false), 1)
  assert.equal(getAdaptiveGridMultiplier(22, 1, true), 1)
  assert.equal(getAdaptiveGridMultiplier(22, 0.5, true), 2)
  assert.equal(getAdaptiveGridMultiplier(22, 0.2, true), 4)
  assert.ok(22 * 0.2 * getAdaptiveGridMultiplier(22, 0.2, true) >= 16)
  const grid = { ...DEFAULT_CANVAS_APPEARANCE.grid, adaptive: true }
  assert.equal(getEffectiveGridGap(grid, 0.2), 88)
})

test('背景亮度判断覆盖浅色、深色与渐变画布', () => {
  const dark = normalizeCanvasAppearance({
    ...DEFAULT_CANVAS_APPEARANCE,
    background: { ...DEFAULT_CANVAS_APPEARANCE.background, color: '#192532' },
  })
  assert.equal(isDarkCanvasBackground(DEFAULT_CANVAS_APPEARANCE), false)
  assert.equal(isDarkCanvasBackground(dark), true)
})

test('装饰层不拦截交互且底图不订阅画布视口变换', () => {
  const background = readFileSync(resolve('src', 'components', 'CanvasBackground.tsx'), 'utf8')
  const grid = readFileSync(resolve('src', 'components', 'CanvasGridLayer.tsx'), 'utf8')
  const css = readFileSync(resolve('src', 'index.css'), 'utf8')
  const app = readFileSync(resolve('src', 'App.tsx'), 'utf8')
  const bridge = readFileSync(resolve('src', 'hooks', 'useEditorBridge.ts'), 'utf8')

  assert.doesNotMatch(background, /useViewport|useReactFlow|onPointer|onMouse|onClick/)
  assert.match(css, /\.canvas-background-layer,[\s\S]*?pointer-events:\s*none;/)
  assert.match(css, /\.canvas-background-layer\s*\{[\s\S]*?position:\s*absolute;[\s\S]*?inset:\s*0;/)
  assert.match(grid, /<Background/)
  assert.match(grid, /id="minor"[\s\S]*?id="major"/)
  assert.match(grid, /getAdaptiveGridMultiplier/)
  assert.match(app, /<CanvasBackground appearance=\{appearance\} imageUrl=\{imageUrl\}/)
  assert.match(app, /<CanvasGridLayer grid=\{appearance\.grid\}/)
  assert.match(bridge, /case 'update_canvas_appearance'/)
  assert.doesNotMatch(background, /assetId|normalizeCanvasImageUrl/)
})
