import assert from 'node:assert/strict'
import { readFileSync, readdirSync } from 'node:fs'
import { resolve } from 'node:path'
import test from 'node:test'

test('可选择只读文本的动态 Text 绑定必须显式使用 OneWay', () => {
  const viewsDirectory = resolve('..', 'GameFlowStudio.Desktop', 'Views')
  const selectableBinding = /<controls:SelectableTextBlock\b[^>]*\bText="\{Binding[^"]*}"[^>]*\/?>/g

  for (const fileName of readdirSync(viewsDirectory).filter(name => name.endsWith('.xaml'))) {
    const xaml = readFileSync(resolve(viewsDirectory, fileName), 'utf8')
    for (const tag of xaml.matchAll(selectableBinding)) {
      assert.match(
        tag[0],
        /\bMode\s*=\s*OneWay\b/,
        `${fileName} 中 SelectableTextBlock 的动态 Text 绑定必须显式设置 Mode=OneWay：${tag[0]}`,
      )
    }
  }
})

test('前后台模式只在脚本属性中提供且不显示提示', () => {
  const mainWindow = readFileSync(
    resolve('..', 'GameFlowStudio.Desktop', 'Views', 'MainWindow.xaml'),
    'utf8',
  )
  const propertiesUi = readFileSync(
    resolve('..', 'GameFlowStudio.Desktop', 'Views', 'PropertiesWindow.xaml'),
    'utf8',
  )

  assert.equal(
    [...propertiesUi.matchAll(/SelectedValue="\{Binding InteractionModeParameter\.Value,/g)].length,
    0,
  )
  assert.equal(
    [...propertiesUi.matchAll(/ItemsSource="\{Binding InteractionModeOptions\}"/g)].length,
    0,
  )
  assert.equal(
    [...propertiesUi.matchAll(/ItemsSource="\{Binding ScriptInteractionModes\}"/g)].length,
    1,
  )
  assert.equal(
    [...propertiesUi.matchAll(/SelectedValue="\{Binding ScriptInteractionMode, Mode=TwoWay\}"/g)].length,
    1,
  )
  assert.doesNotMatch(propertiesUi, /InteractionModeHint/)
  assert.doesNotMatch(mainWindow, /ScriptInteractionModes|ScriptOperationFlow/)
})

test('脚本属性按前后台模式提供对应的操作流程', () => {
  const desktopDirectory = resolve('..', 'GameFlowStudio.Desktop')
  const propertiesWindow = readFileSync(resolve(desktopDirectory, 'Views', 'PropertiesWindow.xaml'), 'utf8')
  const helpWindow = readFileSync(resolve(desktopDirectory, 'Views', 'HelpWindow.xaml'), 'utf8')
  const mainViewModel = readFileSync(resolve(desktopDirectory, 'ViewModels', 'MainViewModel.cs'), 'utf8')
  const operationFlowUi = `${propertiesWindow}\n${helpWindow}\n${mainViewModel}`

  assert.match(propertiesWindow, /Text="操作流程"/)
  const operationFlowPanel = propertiesWindow.match(
    /<StackPanel Visibility="\{Binding ScriptWindowScopeEnabled, Converter=\{StaticResource BoolVisibility\}\}" Margin="0,10,0,0">[\s\S]*?Text="操作流程"[\s\S]*?<\/StackPanel>/,
  )?.[0]
  assert.ok(operationFlowPanel, '选择整个屏幕时应隐藏操作流程设置')
  assert.doesNotMatch(operationFlowUi, /前台串行方式|窗口优先|动作优先/)
  assert.match(mainViewModel, /_scriptOperationFlow = WindowExecutionMode\.Serial/)
  assert.equal(
    [...mainViewModel.matchAll(/new\(WindowExecutionMode\.(?:PseudoParallel|Serial|Parallel),/g)].length,
    3,
  )
  assert.match(mainViewModel, /new\(WindowExecutionMode\.PseudoParallel, "伪并行"/)
  assert.match(mainViewModel, /new\(WindowExecutionMode\.Serial, "串行"/)
  assert.match(mainViewModel, /new\(WindowExecutionMode\.Parallel, "并行"/)
  assert.match(
    mainViewModel,
    /ScriptInteractionMode == ScriptInteractionModeValue\.Background\s*\? BackgroundOperationFlowModes\s*:\s*ForegroundOperationFlowModes/,
  )
  assert.match(
    mainViewModel,
    /if \(interactionMode == ScriptInteractionModeValue\.Background\)\s*\r?\n\s*return WindowExecutionMode\.Parallel/,
  )
  assert.equal(
    [...propertiesWindow.matchAll(/ItemsSource="\{Binding OperationFlowModes\}"/g)].length,
    1,
  )
  assert.equal(
    [...propertiesWindow.matchAll(/SelectedValue="\{Binding ScriptOperationFlow, Mode=TwoWay\}"/g)].length,
    1,
  )
  assert.match(helpWindow, /串行（前台）/)
  assert.match(helpWindow, /伪并行（前台）/)
  assert.match(helpWindow, /并行（后台）/)
})

test('脚本选择作用域先包含窗口再排除不需要的目标', () => {
  const desktopDirectory = resolve('..', 'GameFlowStudio.Desktop')
  const mainWindow = readFileSync(resolve(desktopDirectory, 'Views', 'MainWindow.xaml'), 'utf8')
  const propertiesWindow = readFileSync(resolve(desktopDirectory, 'Views', 'PropertiesWindow.xaml'), 'utf8')
  const helpWindow = readFileSync(resolve(desktopDirectory, 'Views', 'HelpWindow.xaml'), 'utf8')
  const mainViewModel = readFileSync(resolve(desktopDirectory, 'ViewModels', 'MainViewModel.cs'), 'utf8')
  const scriptMatchingUi = `${mainWindow}\n${propertiesWindow}\n${mainViewModel}`

  assert.match(propertiesWindow, /Title="属性"/)
  assert.match(propertiesWindow, /Text="脚本 ID："/)
  assert.match(propertiesWindow, /Text="动作 ID："/)
  assert.match(propertiesWindow, /Text="\{Binding ActiveScriptId, Mode=OneWay\}"/)
  assert.match(propertiesWindow, /Text="\{Binding SelectedNode\.Id, Mode=OneWay\}"/)
  assert.equal(
    [...propertiesWindow.matchAll(/Text="\{Binding ActiveScriptId, Mode=OneWay\}"/g)].length,
    1,
  )
  assert.equal(
    [...propertiesWindow.matchAll(/Text="\{Binding SelectedNode\.Id, Mode=OneWay\}"/g)].length,
    1,
  )
  assert.equal(
    [...propertiesWindow.matchAll(/Text="\{Binding (?:ActiveScriptName|DisplayName), UpdateSourceTrigger=PropertyChanged\}"/g)].length,
    3,
  )
  assert.match(propertiesWindow, /Text="选择作用域"/)
  assert.match(propertiesWindow, /Content="整个屏幕"/)
  assert.match(propertiesWindow, /Content="正则匹配窗口"/)
  assert.match(
    propertiesWindow,
    /Visibility="\{Binding ScriptWindowScopeEnabled, Converter=\{StaticResource BoolVisibility\}\}"/,
  )
  assert.equal(
    [...propertiesWindow.matchAll(/Text="\{Binding ScriptWindowMatchPattern, UpdateSourceTrigger=PropertyChanged\}"/g)].length,
    1,
  )
  assert.equal(
    [...propertiesWindow.matchAll(/Text="\{Binding ScriptWindowExcludePattern, UpdateSourceTrigger=PropertyChanged\}"/g)].length,
    1,
  )
  assert.match(propertiesWindow, /Text="规定要操作哪些窗口"/)
  assert.match(propertiesWindow, /Text="从正则匹配结果中排除不需要的匹配目标，留空表示不排除"/)
  assert.match(mainViewModel, /ActiveScript\.WindowScope\.MatchPattern = value/)
  assert.match(mainViewModel, /ActiveScript\.WindowScope\.ExcludePattern = value/)
  assert.doesNotMatch(scriptMatchingUi, /ScriptWindowTitlePattern|Text="窗口范围"|Text="匹配模式"|Text="运行方式"|窗口标题正则（正则匹配窗口）/)
  assert.match(helpWindow, /先使用“正则匹配”/)
  assert.match(helpWindow, /再使用“排除正则匹配”/)
  assert.match(helpWindow, /全部被排除时运行失败/)
  assert.match(helpWindow, /包含与排除规则都须一致/)
  assert.match(helpWindow, /不能重新加入被脚本排除的目标/)
})

test('日志与帮助使用原生 WPF 窗口控件', () => {
  const desktopDirectory = resolve('..', 'GameFlowStudio.Desktop')
  const mainWindow = readFileSync(resolve(desktopDirectory, 'Views', 'MainWindow.xaml'), 'utf8')
  const mainWindowCode = readFileSync(resolve(desktopDirectory, 'Views', 'MainWindow.xaml.cs'), 'utf8')
  const propertiesWindow = readFileSync(resolve(desktopDirectory, 'Views', 'PropertiesWindow.xaml'), 'utf8')
  const helpWindow = readFileSync(resolve(desktopDirectory, 'Views', 'HelpWindow.xaml'), 'utf8')
  const logWindow = readFileSync(resolve(desktopDirectory, 'Views', 'LogWindow.xaml'), 'utf8')

  assert.doesNotMatch(mainWindow, /LogsPopup|PropertiesPopup|FloatingPanelStyle/)
  assert.match(mainWindowCode, /new LogWindow/)
  assert.match(mainWindowCode, /new PropertiesWindow/)
  assert.match(logWindow, /<ListBox\b[\s\S]*?ItemsSource="\{Binding Logs\}"/)
  assert.match(logWindow, /<StatusBar\b/)
  assert.match(propertiesWindow, /<Window\b[\s\S]*?Title="属性"/)
  assert.doesNotMatch(propertiesWindow, /AllowsTransparency|CornerRadius="8|DropShadowEffect|FloatingPanelStyle/)

  assert.match(helpWindow, /<TabControl Grid\.Row="0">/)
  assert.match(helpWindow, /<GroupBox Header="/)
  assert.doesNotMatch(helpWindow, /HelpTabControlStyle|HelpCardStyle|ControlTemplate|CornerRadius/)
})

test('顶部工具栏保持单行并保持编辑、运行、系统入口的顺序', () => {
  const mainWindow = readFileSync(
    resolve('..', 'GameFlowStudio.Desktop', 'Views', 'MainWindow.xaml'),
    'utf8',
  )
  const toolbarStart = mainWindow.indexOf('<Border DockPanel.Dock="Top"')
  const canvasStart = mainWindow.indexOf(
    '<Border Background="{DynamicResource EditorCanvasBackgroundBrush}"',
  )
  assert.ok(toolbarStart >= 0 && canvasStart > toolbarStart)
  const toolbar = mainWindow.slice(toolbarStart, canvasStart)

  assert.match(toolbar, /Height="46"/)
  assert.doesNotMatch(toolbar, /Grid\.RowDefinitions/)
  assert.equal([...toolbar.matchAll(/MinWidth="76"/g)].length, 2)

  const order = [
    'Header="项目"',
    'Header="脚本"',
    'Header="添加操作"',
    'Header="逻辑类"',
    'AutomationProperties.Name="运行操作"',
    'Width="74"',
    'AutomationProperties.Name="应用操作"',
  ].map((marker) => toolbar.indexOf(marker))
  assert.ok(order.every((position) => position >= 0))
  assert.deepEqual(order, [...order].sort((left, right) => left - right))
  assert.match(
    toolbar,
    /Header="添加操作"[\s\S]*?Header="逻辑类"[\s\S]*?Header="基础类"[\s\S]*?Header="键盘"[\s\S]*?Header="鼠标操作"[\s\S]*?Header="窗口与程序"/,
  )
})
