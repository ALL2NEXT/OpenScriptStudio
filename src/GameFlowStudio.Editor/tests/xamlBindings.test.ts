import assert from 'node:assert/strict'
import { existsSync, readFileSync, readdirSync } from 'node:fs'
import { resolve } from 'node:path'
import test from 'node:test'

test('全局原生资源精简并移除废弃控件和样式', () => {
  const desktopDirectory = resolve('..', 'GameFlowStudio.Desktop')
  const viewsDirectory = resolve(desktopDirectory, 'Views')
  const app = readFileSync(resolve(desktopDirectory, 'App.xaml'), 'utf8')
  const mainWindowCode = readFileSync(resolve(viewsDirectory, 'MainWindow.xaml.cs'), 'utf8')
  const viewFiles = readdirSync(viewsDirectory).filter(name => name.endsWith('.xaml'))
  const viewXaml = viewFiles
    .map(name => readFileSync(resolve(viewsDirectory, name), 'utf8'))
    .join('\n')
  const desktopUi = `${app}\n${viewXaml}\n${mainWindowCode}`
  const buttonStyle = app.match(/<Style TargetType="Button">[\s\S]*?<\/Style>/)?.[0]

  assert.ok(buttonStyle, '应保留全局 Button 的基础样式')
  assert.doesNotMatch(buttonStyle, /Template|FocusVisualStyle|Background|Foreground|BorderBrush|Cursor/)
  assert.match(buttonStyle, /Margin|Padding|MinHeight/)
  assert.match(app, /SystemColors\./)
  assert.match(app, /SystemFonts\.MessageFontFamily/)
  assert.doesNotMatch(app, /#[0-9A-Fa-f]{3,8}/)
  assert.doesNotMatch(app, /ControlTemplate/)
  assert.doesNotMatch(
    desktopUi,
    /SelectableTextBlock|xmlns:controls|PaneHeaderButton|StepButtonStyle|VerticalGridSplitter|HorizontalGridSplitter|TopToolbarButtonStyle|TopToolbarRunButtonStyle|TopToolbarDangerButtonStyle|TopToolbarSeparatorStyle|MenuIconHeaderTemplate/,
  )
  assert.equal(existsSync(resolve(desktopDirectory, 'Controls', 'SelectableTextBlock.cs')), false)
})

test('启动时自动打开默认项目，命令行项目优先', () => {
  const desktopDirectory = resolve('..', 'GameFlowStudio.Desktop')
  const mainWindowCode = readFileSync(resolve(desktopDirectory, 'Views', 'MainWindow.xaml.cs'), 'utf8')
  const mainViewModel = readFileSync(resolve(desktopDirectory, 'ViewModels', 'MainViewModel.cs'), 'utf8')

  assert.match(mainWindowCode, /if \(!string\.IsNullOrWhiteSpace\(StartupProjectPath\)\)[\s\S]*?LoadStartupProjectAsync\(StartupProjectPath\)[\s\S]*?else[\s\S]*?LoadDefaultProjectAsync\(\)/)
  assert.match(mainViewModel, /samples", "default-project\.oss"/)
  assert.match(mainViewModel, /LoadProjectAsync\(path, rememberPath: false, markDirty: false\)/)
})

test('无需复制的文本使用 TextBlock，复制内容使用原生只读 TextBox', () => {
  const desktopDirectory = resolve('..', 'GameFlowStudio.Desktop')
  const viewsDirectory = resolve(desktopDirectory, 'Views')
  const app = readFileSync(resolve(desktopDirectory, 'App.xaml'), 'utf8')
  const propertiesWindow = readFileSync(resolve(viewsDirectory, 'PropertiesWindow.xaml'), 'utf8')
  const logWindow = readFileSync(resolve(viewsDirectory, 'LogWindow.xaml'), 'utf8')

  assert.match(app, /<Style x:Key="ReadOnlyTextBoxStyle" TargetType="TextBox"/)
  assert.match(app, /<Setter Property="IsReadOnly" Value="True"\s*\/>/)
  assert.equal([...propertiesWindow.matchAll(/Style="\{StaticResource ReadOnlyTextBoxStyle\}"/g)].length, 2)
  assert.match(
    propertiesWindow,
    /Style="\{StaticResource ReadOnlyTextBoxStyle\}"\s+Text="\{Binding ActiveScriptId, Mode=OneWay\}"/,
  )
  assert.match(
    propertiesWindow,
    /Style="\{StaticResource ReadOnlyTextBoxStyle\}"\s+Text="\{Binding SelectedNode\.Id, Mode=OneWay\}"/,
  )
  assert.equal([...logWindow.matchAll(/Style="\{StaticResource ReadOnlyTextBoxStyle\}"/g)].length, 1)
  assert.match(
    logWindow,
    /Style="\{StaticResource ReadOnlyTextBoxStyle\}"\s+Text="\{Binding Path=DisplayText, Mode=OneWay\}"/,
  )
})

test('顶部菜单使用原生图标、标题与分隔符并保持现有布局', () => {
  const desktopDirectory = resolve('..', 'GameFlowStudio.Desktop')
  const mainWindow = readFileSync(resolve(desktopDirectory, 'Views', 'MainWindow.xaml'), 'utf8')
  const mainWindowCode = readFileSync(resolve(desktopDirectory, 'Views', 'MainWindow.xaml.cs'), 'utf8')
  const menuIconStyle = mainWindow.match(/<Style x:Key="MenuIconStyle"[\s\S]*?<\/Style>/)?.[0]
  const createMenuIcon = mainWindowCode.match(
    /private static TextBlock CreateMenuIcon\(string icon\)[\s\S]*?\n {4}\}/,
  )?.[0]

  assert.doesNotMatch(mainWindow, /ControlTemplate|HeaderTemplate|MenuIconHeaderTemplate|TopToolbarSeparatorStyle/)
  assert.ok(menuIconStyle, '应定义统一的菜单图标样式')
  assert.match(menuIconStyle, /<Setter Property="Width" Value="16"\/>/)
  assert.match(menuIconStyle, /<Setter Property="Height" Value="16"\/>/)
  assert.match(menuIconStyle, /<Setter Property="FontSize" Value="13"\/>/)
  assert.match(menuIconStyle, /<Setter Property="HorizontalAlignment" Value="Center"\/>/)
  assert.match(menuIconStyle, /<Setter Property="VerticalAlignment" Value="Center"\/>/)
  assert.match(menuIconStyle, /<Setter Property="TextAlignment" Value="Center"\/>/)
  assert.match(menuIconStyle, /Value="SubmenuHeader"[\s\S]*?<TranslateTransform Y="2"\/>/)
  assert.match(menuIconStyle, /Value="SubmenuItem"[\s\S]*?<TranslateTransform Y="2"\/>/)
  assert.equal([...menuIconStyle.matchAll(/<TranslateTransform Y="-2"\/>/g)].length, 1)
  assert.equal([...menuIconStyle.matchAll(/<TranslateTransform Y="2"\/>/g)].length, 2)
  assert.ok([...mainWindow.matchAll(/<MenuItem\.Icon>/g)].length >= 20)
  assert.match(mainWindow, /<Separator\/>/)
  assert.equal([...mainWindow.matchAll(/<Separator Width="20"/g)].length, 2)
  assert.equal([...mainWindow.matchAll(/<RotateTransform Angle="90"\/>/g)].length, 2)
  assert.match(mainWindowCode, /Icon = CreateMenuIcon\(icon\)/)
  assert.match(mainWindowCode, /menuItem\.Icon = CreateMenuIcon\(item\.Icon\)/)
  assert.ok(createMenuIcon, '应保留统一的动态菜单图标工厂方法')
  assert.match(createMenuIcon, /SetResourceReference\(FrameworkElement\.StyleProperty, "MenuIconStyle"\)/)
  assert.doesNotMatch(createMenuIcon, /FontFamily|FontSize|Width|Height|VerticalAlignment|RenderTransform/)
  assert.doesNotMatch(mainWindowCode, /Tag = icon/)
})

test('宿主界面仅保留拾取覆盖层所需的透明硬编码颜色', () => {
  const desktopDirectory = resolve('..', 'GameFlowStudio.Desktop')
  const viewsDirectory = resolve(desktopDirectory, 'Views')
  const viewFiles = readdirSync(viewsDirectory).filter(name => name.endsWith('.xaml'))
  const hardcodedColors = new Set<string>()

  for (const fileName of viewFiles) {
    const xaml = readFileSync(resolve(viewsDirectory, fileName), 'utf8')
    for (const match of xaml.matchAll(/#[0-9A-Fa-f]{3,8}\b/g))
      hardcodedColors.add(match[0].toUpperCase())
  }

  assert.deepEqual([...hardcodedColors].sort(), ['#01000000', '#18000000'])
  assert.match(readFileSync(resolve(viewsDirectory, 'ColorPickerWindow.xaml'), 'utf8'), /MagnifierImage/)
  assert.match(readFileSync(resolve(viewsDirectory, 'CoordinatePickerWindow.xaml'), 'utf8'), /CoordinateText/)
  assert.match(readFileSync(resolve(viewsDirectory, 'RectanglePickerWindow.xaml'), 'utf8'), /SelectionRectangle/)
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
  assert.match(mainViewModel, /ActiveScript\.Workflow\.Settings\.WindowScope\.MatchPattern = value/)
  assert.match(mainViewModel, /ActiveScript\.Workflow\.Settings\.WindowScope\.ExcludePattern = value/)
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

test('顶部工具栏保持单行并保持调试、运行器、状态和系统入口的顺序', () => {
  const desktopDirectory = resolve('..', 'GameFlowStudio.Desktop')
  const mainWindow = readFileSync(resolve(desktopDirectory, 'Views', 'MainWindow.xaml'), 'utf8')
  const mainViewModel = readFileSync(
    resolve(desktopDirectory, 'ViewModels', 'MainViewModel.cs'),
    'utf8',
  )
  const runtimeViewModel = readFileSync(
    resolve(desktopDirectory, 'ViewModels', 'RuntimeViewModel.cs'),
    'utf8',
  )
  const helpWindow = readFileSync(resolve(desktopDirectory, 'Views', 'HelpWindow.xaml'), 'utf8')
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
    'Header="调试运行"',
    'Header="切换到运行器"',
    'Header="{Binding PauseResumeText}"',
    'Header="停止"',
    'Header="录制"',
    'Width="74"',
    'AutomationProperties.Name="应用操作"',
    'Header="设置"',
    'Header="日志"',
    'Header="帮助"',
  ].map((marker) => toolbar.indexOf(marker))
  assert.ok(order.every((position) => position >= 0))
  assert.deepEqual(order, [...order].sort((left, right) => left - right))
  assert.match(
    toolbar,
    /Header="添加操作"[\s\S]*?Header="逻辑类"[\s\S]*?Header="基础类"[\s\S]*?Header="键盘"[\s\S]*?Header="鼠标操作"[\s\S]*?Header="窗口与程序"/,
  )

  const runnerMenu = toolbar.match(/<MenuItem Header="切换到运行器"[\s\S]*?<\/MenuItem>/)?.[0]
  const pauseResumeMenu = toolbar.match(
    /<MenuItem Header="\{Binding PauseResumeText\}"[\s\S]*?<\/MenuItem>/,
  )?.[0]
  assert.ok(runnerMenu, '应保留切换到运行器入口')
  assert.match(runnerMenu, /Command="\{Binding SwitchToRunnerCommand\}"/)
  assert.match(runnerMenu, /Text="&#xE8A7;"/)
  assert.ok(pauseResumeMenu, '暂停和继续应合并为单个动态菜单项')
  assert.match(pauseResumeMenu, /Command="\{Binding PauseResumeCommand\}"/)
  assert.match(pauseResumeMenu, /Text="\{Binding PauseResumeGlyph, Mode=OneWay\}"/)
  assert.doesNotMatch(
    toolbar,
    /Header="编辑器运行"|Header="独立运行"|Header="暂停"|Header="继续"|RuntimeLaunchCommand|\{Binding PauseCommand\}|\{Binding ResumeCommand\}/,
  )
  assert.equal([...toolbar.matchAll(/Command="\{Binding PauseResumeCommand\}"/g)].length, 1)

  assert.match(mainViewModel, /public ICommand SwitchToRunnerCommand/)
  assert.match(
    mainViewModel,
    /public string PauseResumeText => _runtimeState == WorkflowExecutionState\.Paused \? "继续" : "暂停"/,
  )
  assert.match(
    mainViewModel,
    /public string PauseResumeGlyph => _runtimeState == WorkflowExecutionState\.Paused \? "\\uE768" : "\\uE769"/,
  )
  assert.match(
    mainViewModel,
    /PauseResumeCommand = CreateAsyncCommand\(_ => TogglePauseResumeAsync\(\), _ => _runtimeState is WorkflowExecutionState\.Running or WorkflowExecutionState\.Paused\)/,
  )
  const togglePauseResume = mainViewModel.match(
    /private Task TogglePauseResumeAsync\(\) =>[\s\S]*?Task\.CompletedTask,\s*\}?;/,
  )?.[0]
  assert.ok(togglePauseResume, '暂停/继续命令应按状态复用现有运行时接口')
  assert.match(togglePauseResume, /WorkflowExecutionState\.Running => _runtime\.PauseRunAsync\(\)/)
  assert.match(togglePauseResume, /WorkflowExecutionState\.Paused => _runtime\.ResumeRunAsync\(\)/)
  const switchToRunner = mainViewModel.match(
    /private async Task SwitchToRunnerAsync\(\)[\s\S]*?\n {4}private Task TogglePauseResumeAsync/,
  )?.[0]
  assert.ok(switchToRunner, '应保留切换到运行器的现有启动流程')
  assert.match(switchToRunner, /_runtimeLauncher\.LaunchAsync\(_session\.FilePath, _session\.FilePath, ActiveScriptId, CancellationToken\.None\)/)
  assert.doesNotMatch(switchToRunner, /StartRunAsync|ToggleRuntimeCommand/)
  assert.match(runtimeViewModel, /ToggleRuntimeCommand = new RelayCommand/)
  assert.match(runtimeViewModel, /await _runtime\.StartRunAsync\(_runId, SelectedScript\.Id\)/)
  assert.doesNotMatch(
    mainViewModel,
    /RuntimeLaunchCommand|\bPauseCommand\b|\bResumeCommand\b|LaunchRuntimeAsync/,
  )
  const applyRuntimeState = mainViewModel.match(
    /private void ApplyRuntimeState\(WorkflowExecutionState state\)[\s\S]*?\n {4}\}/,
  )?.[0]
  assert.ok(applyRuntimeState)
  assert.match(applyRuntimeState, /Raise\(nameof\(PauseResumeText\)\)/)
  assert.match(applyRuntimeState, /Raise\(nameof\(PauseResumeGlyph\)\)/)

  assert.match(helpWindow, /“调试运行”用于编辑阶段排查流程/)
  assert.match(helpWindow, /“切换到运行器”用于进入独立运行界面/)
  assert.match(helpWindow, /不会自动开始执行脚本/)
  assert.match(helpWindow, /暂停后同一按钮会切换为“继续”/)
  assert.doesNotMatch(helpWindow, /编辑器运行|轻量运行窗口|顶部“暂停、继续、停止”/)
})
