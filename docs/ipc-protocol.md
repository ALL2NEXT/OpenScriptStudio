# Runtime IPC 协议 2.0

## 传输

Desktop 与 Runtime 通过一个本地 `NamedPipeServerStream/ClientStream` 通信。帧格式是 4 字节小端有符号长度 + UTF-8 JSON；最大帧为 512 MiB，以容纳携带原始二进制资源的 ExecutionSnapshot。写入由信号量串行化。

```json
{
  "protocolVersion": "2.0",
  "messageId": "guid",
  "replyTo": null,
  "kind": "Command",
  "type": "load_snapshot",
  "payload": {},
  "sequence": 0
}
```

`kind` 为 `Command`、`Response` 或 `Event`。请求必须有唯一 `messageId`；响应通过 `replyTo` 关联。事件序号在 Runtime 进程内严格递增。

## 启动与认证

1. Desktop 生成随机管道名和 256 位令牌。
2. 以 `--managed --pipe <name> --token <token>` 启动 Runtime。
3. Runtime 使用 `PipeOptions.CurrentUserOnly` 创建单实例管道。
4. 每个新连接都在五秒内发送 `initialize`，包含令牌、桌面 PID 和协议版本。
5. Runtime 使用固定时间比较验证令牌，并要求协议版本为 `2.0`。认证按连接生效。

## 命令

| 命令 | Payload | 结果 |
| --- | --- | --- |
| `initialize` | token, protocolVersion, desktopProcessId | 协商版本、Runtime PID、ready |
| `load_snapshot` | ExecutionSnapshot, optional scriptId | 项目/快照/修订号、起始脚本、脚本信息 |
| `load_project_file` | `.oss` filePath, optional scriptId | 在 Runtime 内读取 OSS 并生成相同快照 |
| `validate` | optional scriptId | 是否有效及错误列表 |
| `start_run` | runId, optional scriptId | 是否接受 |
| `pause_run` / `resume_run` / `stop_run` | none | 当前状态 |
| `get_status` | none | 状态、runId、当前节点 |
| `get_logs` | optional afterSequence | 缓冲日志 |
| `get_run_snapshot` | none | 节点状态、进度、事件序号、日志 |
| `get_events` | afterSequence | 增量事件及历史截断标志 |
| `ping` | none | PID、状态、runId、事件序号、最近进度时间 |
| `shutdown` | none | 优雅关闭 |

`load_snapshot` 与 `load_project_file` 在读取期间保留加载状态，拒绝并发启动。活动运行时不允许替换快照。重复 `start_run` 使用同一 `runId` 时是幂等的。

## ExecutionSnapshot

```json
{
  "projectId": "project-...",
  "projectName": "项目",
  "snapshotId": "snapshot-...",
  "revision": 12,
  "startScriptId": "script-...",
  "capturedAt": "2027-01-01T00:00:00Z",
  "scripts": [
    {
      "id": "script-...",
      "name": "主流程",
      "settings": {},
      "variables": {},
      "nodes": [],
      "edges": []
    }
  ],
  "assets": [
    {
      "assetId": "asset-...",
      "format": "png",
      "contentHash": "...",
      "content": "base64 transport representation of raw bytes"
    }
  ]
}
```

快照对象不包含布局、文件路径、编辑会话或外部资源路径。JSON 管道中的 Base64 只是二进制传输编码；磁盘上的 `.oss` 始终保存原始二进制。

## 事件和恢复

Runtime 发布 `worker_ready`、`state_changed`、`node_started`、`node_completed`、`node_failed`、`progress_changed`、`log_received`、`run_completed`、`run_failed`。事件包含 `runId` 和 `sequence`，节点事件包含 `scriptId` 与节点 ID。

Runtime 保留最近 4,096 条事件。历史被截断时 `get_events` 返回 `historyTruncated=true`，客户端必须用 `get_run_snapshot` 重建状态。连接断开不会取消运行；重连后 Desktop 重新认证并恢复状态，Worker 意外重启时使用最近一次仍持有的快照重新加载。
