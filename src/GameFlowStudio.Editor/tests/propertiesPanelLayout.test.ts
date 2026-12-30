import assert from 'node:assert/strict'
import { readFileSync } from 'node:fs'
import { resolve } from 'node:path'
import test from 'node:test'

test('node properties open beside the clicked node without a fixed toolbar button', () => {
  const desktopDirectory = resolve('..', 'GameFlowStudio.Desktop')
  const mainWindow = readFileSync(resolve(desktopDirectory, 'Views', 'MainWindow.xaml'), 'utf8')
  const mainWindowCode = readFileSync(resolve(desktopDirectory, 'Views', 'MainWindow.xaml.cs'), 'utf8')
  const editor = readFileSync(resolve('src', 'App.tsx'), 'utf8')

  assert.doesNotMatch(mainWindow, /x:Name="PropertiesButton"/)
  assert.match(
    mainWindow,
    /<Popup x:Name="PropertiesPopup"[\s\S]*?Placement="Relative"[\s\S]*?PlacementTarget="\{Binding ElementName=EditorWebView\}"/,
  )
  assert.match(editor, /getBoundingClientRect\(\)/)
  assert.match(editor, /postBridgeMessage\('node_context_menu', \{[\s\S]*?anchor: contextMenu\.anchor/)
  assert.match(mainWindowCode, /private void PositionPropertiesPopup\(\)/)
  assert.match(mainWindowCode, /nameof\(MainViewModel\.PropertiesPanelAnchor\)/)
  assert.match(mainWindow, /Cursor="SizeAll"[\s\S]*?PreviewMouseLeftButtonDown="PropertiesHeaderPreviewMouseLeftButtonDown"/)
  assert.match(mainWindow, /LostMouseCapture="PropertiesHeaderLostMouseCapture"/)
  assert.match(mainWindowCode, /private void PropertiesHeaderPreviewMouseMove\(/)
  assert.match(mainWindowCode, /private void MovePropertiesPopup\(double left, double top\)/)
})
