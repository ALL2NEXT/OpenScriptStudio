import assert from 'node:assert/strict'
import { readFileSync } from 'node:fs'
import { resolve } from 'node:path'
import test from 'node:test'

test('editor context menu is delegated to the native WPF ContextMenu', () => {
  const desktopDirectory = resolve('..', 'GameFlowStudio.Desktop')
  const mainWindow = readFileSync(resolve(desktopDirectory, 'Views', 'MainWindow.xaml'), 'utf8')
  const mainWindowCode = readFileSync(resolve(desktopDirectory, 'Views', 'MainWindow.xaml.cs'), 'utf8')
  const editor = readFileSync(resolve('src', 'App.tsx'), 'utf8')
  const css = readFileSync(resolve('src', 'index.css'), 'utf8')

  assert.doesNotMatch(mainWindow, /PropertiesPopup|node-context-menu/)
  assert.doesNotMatch(editor, /className="node-context-menu"|setContextMenu\(/)
  assert.doesNotMatch(css, /\.node-context-menu/)
  assert.match(editor, /postBridgeMessage\('context_menu_request'/)
  assert.match(editor, /executeContextMenuAction/)
  assert.match(mainWindowCode, /new ContextMenu/)
  assert.match(mainWindowCode, /Placement = PlacementMode\.MousePoint/)
  assert.match(mainWindowCode, /private void AddEditorMenuItem\(/)
  assert.match(mainWindowCode, /await _editor\.SendAsync\("context_menu_action"/)
})

test('node properties use a standard resizable WPF window', () => {
  const desktopDirectory = resolve('..', 'GameFlowStudio.Desktop')
  const mainWindowCode = readFileSync(resolve(desktopDirectory, 'Views', 'MainWindow.xaml.cs'), 'utf8')
  const propertiesWindow = readFileSync(resolve(desktopDirectory, 'Views', 'PropertiesWindow.xaml'), 'utf8')

  assert.match(propertiesWindow, /<Window\b[\s\S]*?Title="属性"/)
  assert.match(propertiesWindow, /ResizeMode="CanResizeWithGrip"/)
  assert.doesNotMatch(propertiesWindow, /AllowsTransparency|FloatingPanelStyle|DropShadowEffect|CornerRadius="8/)
  assert.doesNotMatch(propertiesWindow, /PreviewMouseLeftButtonDown="PropertiesHeader/)
  assert.match(mainWindowCode, /new PropertiesWindow/)
  assert.match(mainWindowCode, /private void ShowPropertiesWindow\(\)/)
  assert.match(mainWindowCode, /private void HidePropertiesWindow\(\)/)
})
