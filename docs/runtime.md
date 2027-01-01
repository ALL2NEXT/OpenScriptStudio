# Runtime 执行进程

Runtime 位于 `core/GameFlowStudio.Runtime`，目标框架为 `net10.0-windows`，不依赖 WPF、WebView2 或 React。

## 启动模式

Desktop 管理的 Worker：

```text
OpenScriptStudio.Runtime.exe --managed --pipe <pipe-name> --token <random-token>
```

独立执行 `.oss`：

```text
OpenScriptStudio.Runtime.exe --project "C:\path\project.oss"
OpenScriptStudio.Runtime.exe --project "C:\path\project.oss" --script script-id --run
```

独立模式读取 OSS，构建 ExecutionSnapshot，调用同一个执行验证器和 WorkflowRunner。`--run` 时在内存中执行；Ctrl+C 请求取消并返回 `130`。

Pipe 模式必须同时提供 `--pipe` 和 `--token`。没有 `--managed` 时为外部 Worker 模式；可选 `--project <file.oss>` 在接收连接前加载快照，`--run` 会在加载后尝试验证并执行指定脚本。

## 快照生命周期

1. Desktop 提交编辑器修改并冻结项目修订。
2. `ExecutionSnapshotBuilder` 收集起始脚本、跨脚本跳转依赖闭包和实际引用的二进制资源。
3. Desktop 通过 JSON 帧发送 `load_snapshot`；Runtime 立即克隆到自己的内存。
4. `validate` 只验证快照和指定起始脚本，不接触编辑器项目。
5. `start_run` 再次验证并创建 `WorkflowExecutionPlan`、`WorkflowRunContext` 和 `ExecutionSnapshotAssetResolver`。
6. Runtime 运行期间持续持有该快照；编辑、保存、删除脚本或替换项目资源不会影响它。
7. 运行完成、失败或停止后快照仍可查询，直到下一次加载或进程退出。

WorkflowRunner 显式接收 `(WorkflowExecutionPlan, WorkflowRunContext, CancellationToken)`。每个窗口轨道和执行实例拥有独立的变量、窗口句柄和节点状态。运行变量由脚本变量初始值复制得到，不写回项目。

## 故障与重连

- 管道断开不会取消活动任务；Runtime 在本机继续执行并保留有界事件日志。
- Desktop 重连时重新认证，先取 `get_run_snapshot`，再按序号恢复增量事件。
- 同一输入和脚本 ID 的快照在 Worker 重启后会重新加载；旧运行被报告为中断，不会自动重放桌面操作。
- Desktop 每 5 秒发送心跳，响应超时 3 秒。单次超时只记录，连续三次才重启其拥有的 Worker。
- 正常关闭发送 `shutdown` 并等待进程退出；超时后只终止自己启动的 Worker。
- 托管 Worker 若长时间未完成首次认证，会自行退出；Desktop 消失后 Worker 在宽限期结束后停止孤立任务并退出。
