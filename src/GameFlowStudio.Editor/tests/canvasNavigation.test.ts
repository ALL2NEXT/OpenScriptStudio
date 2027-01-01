import assert from 'node:assert/strict'
import { readFileSync } from 'node:fs'
import { resolve } from 'node:path'
import test from 'node:test'

test('画布缩放与适应视图位于右下角紧凑工具条，整理流程位于原生菜单', () => {
  const desktopDirectory = resolve('..', 'GameFlowStudio.Desktop')
  const editor = readFileSync(resolve('src', 'App.tsx'), 'utf8')
  const bridge = readFileSync(resolve('src', 'hooks', 'useEditorBridge.ts'), 'utf8')
  const css = readFileSync(resolve('src', 'index.css'), 'utf8')
  const mainWindow = readFileSync(resolve(desktopDirectory, 'Views', 'MainWindow.xaml'), 'utf8')
  const mainWindowCode = readFileSync(resolve(desktopDirectory, 'Views', 'MainWindow.xaml.cs'), 'utf8')

  assert.doesNotMatch(editor, /<Controls\b|ControlButton|organize-control-button/)
  assert.doesNotMatch(css, /react-flow__controls|organize-control-button/)
  assert.match(editor, /className="canvas-view-controls"/)
  assert.match(editor, /executeCanvasAction\('zoomOut'\)/)
  assert.match(editor, /executeCanvasAction\('resetZoom'\)/)
  assert.match(editor, /executeCanvasAction\('zoomIn'\)/)
  assert.match(editor, /executeCanvasAction\('fitView'\)/)
  assert.match(editor, /useViewport\(\)/)
  assert.match(editor, /postBridgeMessage\('canvas_stats_changed'/)
  assert.match(css, /\.canvas-view-controls\s*\{[\s\S]*?right: 12px;[\s\S]*?bottom: 12px;/)

  assert.doesNotMatch(mainWindow, /<StatusBar DockPanel\.Dock="Bottom"|CanvasStatusText|ZoomInCanvasCommand|FitCanvasViewCommand/)

  assert.match(bridge, /case 'canvas_action'/)
  assert.match(bridge, /'zoomIn'[\s\S]*?'zoomOut'[\s\S]*?'resetZoom'[\s\S]*?'fitView'[\s\S]*?'arrange'/)
  assert.match(mainWindowCode, /"整理当前流程", _viewModel\.ArrangeCanvasCommand/)
  assert.match(mainWindowCode, /AddEditorMenuItem\(menu\.Items, "整理流程", target, targetId, "arrange", !readOnly && nodeCount >= 2\)/)
})
