# WPF 与 React 编辑器通信

双方只通过 WebView2 JSON 消息通信：

```json
{ "type": "message_type", "requestId": "optional", "payload": {} }
```

请求响应使用相同 `requestId`。C# 为每个待处理请求保存 `TaskCompletionSource<JsonElement>` 并设置十秒默认超时。编辑器发出 `editor_ready` 前，C# 发送消息会进入 FIFO 队列。无法解析的消息写入日志，不执行动态 JavaScript。

## React → WPF

- `editor_ready`：编辑器已安装消息监听器。
- `workflow_changed`：画布被修改，用于未保存状态。
- `node_selected`：单选节点及其 data；无单选时 payload 为 null。
- `context_menu_request`：请求宿主在画布右键位置打开原生 WPF 菜单，携带目标类型、目标 ID、只读状态、选中数量、节点数量与剪贴板状态。
- `node_context_menu`：请求宿主显示节点属性窗口，并携带当前节点信息。
- `canvas_stats_changed`：当前脚本的节点数量变化，用于更新“整理当前流程”菜单项的可用状态。
- `workflow_exported`：最新项目快照，响应导出请求。
- `workflow_imported`：工作流导入已通过前端校验并被接受，响应带确认的导入请求。
- `editor_readonly_set`：编辑器已接受只读状态，响应带确认的只读切换请求。
- `validation_requested`：保留给编辑器主动验证。
- `coordinate_picker_requested`：保留给 React 内属性 UI。

## WPF → React

- `initialize_editor`、`import_workflow`：载入完整项目。
- `request_import_workflow`：载入完整项目并等待 `workflow_imported` 确认；录制步骤追加到当前脚本后使用此请求原子刷新画布，避免宿主模型与画布失去同步。
- `request_workflow_export`：请求最新快照。
- `add_node`：按 nodeType 在视口中心创建节点。
- `update_node_data`：按 nodeId 合并名称、enabled 和 parameters。
- `highlight_node`、`mark_node_success`、`mark_node_error`、`clear_execution_state`：执行状态。
- `request_set_editor_readonly`：切换结构和属性数据的只读状态并等待 `editor_readonly_set` 确认；仍允许选择、缩放和平移。
- `context_menu_action`：执行用户从原生右键菜单选择的操作，payload 为 `target`、`targetId` 与 `action`，画布菜单的 `arrange` 用于整理当前流程。
- `canvas_action`：执行宿主发起的画布操作；当前用于顶部“脚本”菜单的 `arrange`（整理当前流程）。
- `update_canvas_appearance`：应用全局画布外观。payload 包含当前 `background`、`grid`、受控的 `imageUrl`、C# 权威下发的内置/自定义预设、资源映射、当前选中预设，以及深色和复杂背景语义。该消息只更新背景和网格层，不修改工作流文档，也不触发 `workflow_changed`。
- `canvas_preset_apply`、`canvas_grid_visibility`、`canvas_reset_appearance`：画布工具栏快捷入口请求宿主切换预设、切换网格显示或恢复默认；宿主立即应用并持久化后，再通过 `update_canvas_appearance` 回传权威状态。
- `open_canvas_appearance_settings`：打开全局设置并直接定位到「画布外观」页。

C# 使用 `CoreWebView2.PostWebMessageAsJson` 与 `CoreWebView2.WebMessageReceived`；React 使用 `window.chrome.webview.postMessage` 和 message 事件。协议不使用 `ExecuteScriptAsync`，也不拼接不可信脚本。

## 画布外观资源

画布外观保存在全局 `settings.json` 的 `canvasAppearance` 与 `canvasAppearanceCustomPresets` 字段，不写入 `.gflow`。内置预设仅在 C# 定义并由桥接下发。本地背景图片由 `CanvasBackgroundAssetStore` 验证 PNG、JPEG、WebP 的文件头、尺寸、文件大小及静态帧约束后，以随机 `assetId` 复制到应用数据目录的 `canvas-backgrounds` 子目录。WebView2 只为该目录建立 `canvas-assets.gameflow` 虚拟主机映射，不向编辑器暴露任意本地路径。清理只处理应用生成且未被当前外观或自定义预设引用的资源；图片缺失、损坏或消息无效时，背景层回退到纯色，网格配置保持独立。
