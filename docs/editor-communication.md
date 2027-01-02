# WPF 与 React 编辑器通信

双方只通过 WebView2 JSON 消息通信。宿主是项目业务数据的权威来源，React Flow 只持有当前脚本文档的临时交互状态。

通用信封：

```json
{ "type": "message_type", "requestId": "optional", "payload": {} }
```

请求响应使用相同 `requestId`。宿主在编辑器发送 `editor_ready` 前按 FIFO 缓存消息；不执行动态 JavaScript。

## EditorScriptDocument

```json
{
  "protocolVersion": 1,
  "projectId": "project-...",
  "revision": 12,
  "scriptId": "script-...",
  "scriptName": "主流程",
  "workflow": {
    "settings": {
      "windowScope": {
        "enabled": false,
        "matchPattern": ".*",
        "excludePattern": "",
        "executionMode": "serial"
      },
      "interactionMode": "foreground",
      "defaultNodeDelayMs": 2000
    },
    "variables": {},
    "nodes": [],
    "edges": []
  },
  "layout": {
    "nodes": {},
    "groups": [],
    "viewport": null
  }
}
```

`workflow.nodes` 不包含 `position`。React Flow 节点只在编辑器适配边界内由 `workflow` 和 `layout` 组合得到，导出时重新拆分。

## React → WPF

- `editor_ready`：监听器已安装。
- `document_changed`：payload 为 `{ projectId, scriptId, revision }`，宿主据此更新修订号和安排自动恢复。
- `node_selected`：payload 为 `null` 或包含 `scriptId`、`nodeId`、`nodeType`、`data` 的单选信息。
- `node_context_menu`：请求属性窗口，包含当前 `scriptId` 和节点信息。
- `context_menu_request`：请求原生 WPF 右键菜单。
- `canvas_stats_changed`：当前脚本节点数量。
- `export_script_document`：响应导出请求的新 `EditorScriptDocument`。
- `script_document_loaded`：响应载入请求的 `{ success, error?, scriptId? }`。
- `editor_readonly_set`：确认只读切换。
- `editor_error`：报告前端处理错误。
- `canvas_preset_apply`、`canvas_grid_visibility`、`canvas_reset_appearance`、`open_canvas_appearance_settings`：画布外观快捷操作。

## WPF → React

- `load_script_document`：无条件载入指定脚本文档。
- `request_load_script_document`：原子载入并等待 `script_document_loaded` 确认；切换脚本、粘贴、录制前使用。
- `request_export_script_document`：携带目标项目 ID、脚本 ID 和宿主请求时的修订号。编辑器核对两个 ID 并回显请求修订号，宿主按请求 ID 匹配响应并检查会话、脚本和修订号。
- `add_node`、`update_node_data`：修改当前编辑器脚本。
- `highlight_node`、`mark_node_success`、`mark_node_error`：payload 包含 `scriptId` 和 `nodeId`；编辑器忽略非当前脚本的消息。
- `clear_execution_state`：清理节点运行高亮。
- `request_set_editor_readonly`：切换结构与属性编辑的只读状态。
- `context_menu_action`、`canvas_action`：执行宿主菜单/画布命令。
- `update_canvas_appearance`：应用全局画布外观。全局外观只保存在 `settings.json`，不写入项目。

宿主在保存、运行、复制、删除脚本和切换脚本前都显式提交当前编辑器内容。旧脚本的异步消息由 `projectId + scriptId` 校验隔离。


## 提交与复制

导入时未指定的节点宽高可省略或为 `null`。编辑器保留真实连线，折叠分组时仅在渲染层投影端点。导出时宿主只接收节点、真实连线和布局。脚本设置和变量由宿主维护，回传的旧值不会覆盖它们。

复制节点时，编辑器发送 `copy_node_assets`，携带 `clipboardId`、`projectId` 和去重的 `assetIds`。宿主在内存中保留这一份剪贴板资源。粘贴含资源的节点时，编辑器发送 `paste_node_assets`，携带剪贴板、目标项目和脚本 ID。宿主复用同项目中仍存在的资源，或复制到目标资源池，随后以 `node_assets_ready` 返回相同的三个 ID 和 `assetIds` 映射。编辑器核对 ID 后重建选区内部连线与跳转。跨项目跳转指向选区之外时会清空目标，需重新指定后运行。
