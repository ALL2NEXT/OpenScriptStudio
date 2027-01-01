# OpenScript Studio 架构

## 数据所有权

项目采用单一权威来源：

```text
ProjectSession（Desktop）
├── Project
│   ├── ProjectMetadata
│   ├── Script[]
│   │   ├── ScriptIdentity
│   │   ├── Workflow（执行数据）
│   │   └── ScriptLayout（编辑器数据）
│   └── ProjectAsset[]
├── IProjectAssetStore（原始二进制）
├── FilePath
├── ActiveScriptId
├── Revision
├── SavedRevision
└── EditingState
```

- `Project` 是可保存、可移动的纯数据对象，不持有编辑会话状态。
- 每个 `Script` 独立持有执行设置、变量、节点、连线和布局，不存在项目级活动脚本节点视图。
- `Workflow` 只包含执行语义；`ScriptLayout` 只包含坐标、尺寸、卡片组、折叠和视口。二者通过稳定节点 ID 关联。
- `ProjectSession` 是 Desktop 中项目业务数据的权威来源。是否未保存只由 `Revision != SavedRevision` 判断。
- React Flow 只持有当前脚本的临时交互状态；提交时返回完整的 `EditorScriptDocument`。
- Runtime 只接收冻结的 `ExecutionSnapshot`，不依赖 `ProjectSession`、项目文件路径或编辑器数据。

## 工程和依赖

| 工程 | 职责 | 主要依赖 |
| --- | --- | --- |
| Contracts | 项目模型、会话、执行快照、验证与服务接口 | .NET 基础库 |
| Protocol | Runtime Named Pipe 消息与编辑器通信边界 | Contracts |
| Storage | OSS ZIP 容器、资源池、原子保存、备份和恢复 | Contracts |
| Workflow | 执行计划、工作流验证、节点执行、检测器 | Contracts |
| Automation | Windows 键鼠、窗口、截图与坐标 | Contracts |
| Infrastructure | OCR、OpenCV 图片解码、DI 组合 | Contracts / Workflow / Automation / Storage |
| Runtime | 独立执行进程、Named Pipe、运行事件和日志 | Protocol / Contracts / Storage / Workflow / Automation / Infrastructure |
| Desktop | WPF、WebView2、项目会话编排、拾取、录制和运行控制 | Protocol / Contracts / Storage |
| Editor | React Flow 当前脚本文档交互 | 浏览器 API |

核心模型不依赖 UI；Storage 不依赖 Desktop、React 或 Runtime；WorkflowRunner 不依赖 ZIP 文件格式、Desktop 或 React Flow；Runtime 不依赖 WPF、WebView2 或 React Flow。

## 编辑数据流

1. Desktop 创建或打开 `.oss`，得到 `ProjectSession` 和项目资源池。
2. Desktop 将当前脚本的 `Workflow + ScriptLayout` 转换为 `EditorScriptDocument` 发送给 WebView2。
3. React Flow 只修改当前脚本文档，通过 `document_changed` 通知宿主；导出时返回同一协议版本、项目 ID、脚本 ID 和修订号。
4. 宿主校验脚本与项目身份后，将返回数据写回对应脚本，并更新 `ProjectSession.Revision`。
5. 切换脚本、保存、运行、复制和录制都先显式提交当前编辑器修改，再针对指定脚本 ID 操作。执行状态消息携带脚本 ID，旧脚本消息会被编辑器忽略。

## 保存数据流

```text
提交当前编辑器修改
  -> 冻结 Project 修订版本和资源池快照
  -> 在目标目录创建临时文件
  -> 写入 manifest / scripts / layout / assets
  -> 关闭并刷新文件
  -> 重新打开并完成结构和哈希验证
  -> File.Replace 原子替换，上一版本保留为 .oss.bak
  -> 更新 SavedRevision
```

保存期间继续发生的编辑只会增加 `Revision`，不会错误地把新修订标记为已保存。相同目标路径的保存由进程内信号量串行化；一个路径同时只允许一个编辑会话持有写所有权，不同会话保存同一路径会被拒绝。

自动恢复写入 `%LOCALAPPDATA%/OpenScriptStudio/recovery` 下的独立 OSS 文件及元数据，不覆盖正式项目。下次打开正式项目时，只有恢复快照确实晚于正式文件才会被选用。

## 执行数据流

```text
ProjectSession
  -> 提交当前编辑器修改并冻结 Revision
  -> ExecutionSnapshotBuilder 收集起始脚本、跨脚本跳转闭包和实际引用的二进制资源
  -> Named Pipe 发送 load_snapshot
  -> Runtime 复制快照到自己的内存
  -> WorkflowValidator 验证流程和执行依赖
  -> WorkflowExecutionPlan 建立按稳定 ID 的图索引
  -> WorkflowRunner 接收执行计划、起始脚本和 WorkflowRunContext
  -> 内存执行并发布进度、日志和状态
```

`ExecutionSnapshot` 不包含布局和编辑会话状态。图片检测只通过 `IAssetResolver` 从快照获取二进制内容，不读取项目或外部图片路径。运行中修改、保存、删除脚本或替换资源都不会改变已加载快照。

Runtime 也可以直接读取 `.oss` 生成相同快照，或通过 `--project <file.oss> --run` 独立执行。

## 三层验证

1. **文件结构验证**：ZIP 容器、安全限制、条目路径、重复条目、JSON 深度/类型、必要文件和资源哈希。
2. **项目完整性验证**：脚本/节点/连线/布局/分组/资源索引的引用与 ID 唯一性。允许保存缺少开始/结束节点、参数错误等草稿。
3. **执行验证**：开始/结束节点、孤立节点、环路、节点参数、分支句柄、跨脚本兼容、窗口规则和快照资源可用性。失败只阻止运行，不影响编辑和保存。

## 录制和桌面交互

窗口选择、坐标/颜色/区域拾取、截图编码和全局输入录制继续位于 Desktop。截图直接编码为 PNG 内存字节并写入当前会话的资源池，图像节点只保存 `imageAssetId`，不再保存 AppData 模板路径。录制结果由共享的 `RecordedScriptFactory` 生成 `Script`，布局位置写入 `ScriptLayout`。
