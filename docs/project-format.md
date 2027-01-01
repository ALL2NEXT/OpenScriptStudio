# OSS 项目文件格式 1

OpenScript Studio 项目使用 `.oss` 扩展名。文件是标准 ZIP 容器；结构化数据是 UTF-8 JSON，二进制资源以原始字节保存。不使用 SQLite、私有压缩格式或 Base64 资源存储。

```text
项目名称.oss
├── manifest.json
├── scripts/
│   └── {scriptId}/
│       ├── workflow.json
│       └── layout.json
└── assets/
    ├── index.json
    └── blobs/
        └── {sha256}.{format}
```

ZIP 条目路径始终使用 `/`，不允许绝对路径、`..`、`.`、反斜杠、空路径、重复条目或未列出的路径。格式版本从 `1` 开始，只接受当前格式。

## manifest.json

只保存项目级元数据、固定格式标识及脚本顺序：

```json
{
  "format": "OpenScriptStudio",
  "formatVersion": 1,
  "projectId": "project-...",
  "projectName": "项目名",
  "createdAt": "2027-01-01T00:00:00Z",
  "updatedAt": "2027-01-01T00:00:00Z",
  "scripts": [
    { "id": "script-...", "name": "主流程" }
  ]
}
```

项目文件不保存活动脚本、编辑器选择、运行状态或日志。

## workflow.json

每个脚本目录中的 `workflow.json` 只保存执行数据：

```json
{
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
  "variables": {
    "counter": { "type": "number", "value": 0 }
  },
  "nodes": [
    {
      "id": "node-...",
      "type": "start",
      "data": {
        "displayName": "开始",
        "enabled": true,
        "parameters": {}
      }
    }
  ],
  "edges": [
    {
      "id": "edge-...",
      "source": "node-...",
      "sourceHandle": "output",
      "target": "node-...",
      "targetHandle": "input"
    }
  ]
}
```

`workflow.json` 不得包含节点坐标、画布尺寸、`viewport`、卡片组或折叠状态。节点之间通过稳定节点 ID 和端口标识连接。跨脚本跳转参数 `scriptId` / `actionId` 使用稳定脚本 ID 与目标节点 ID。

图片判断节点使用 `imageAssetId` 引用项目资源。该字段不是文件路径：

```json
{
  "id": "node-...",
  "type": "imageCondition",
  "data": {
    "displayName": "图判断",
    "enabled": true,
    "parameters": {
      "coordinateMode": "absolute",
      "imageAssetId": "asset-...",
      "x": 10,
      "y": 20,
      "tolerance": 10,
      "matchThreshold": 0.95,
      "imageMatchEngine": "custom"
    }
  }
}
```

## layout.json

`layout.json` 只保存编辑器数据：

```json
{
  "nodes": {
    "node-...": { "x": 48, "y": 120, "width": 180, "height": 72 }
  },
  "groups": [
    {
      "id": "group-...",
      "name": "卡片组",
      "nodeIds": ["node-..."],
      "position": { "x": 20, "y": 80 },
      "size": { "width": 420, "height": 260 },
      "collapsed": true
    }
  ],
  "viewport": { "x": 0, "y": 0, "zoom": 1 }
}
```

- `layout.nodes`、分组成员必须引用同一脚本中存在的节点。
- 一个节点最多属于一个卡片组。
- 卡片组只影响编辑器显示；分组折叠后的展示连线由真实执行连线推导，不持久化第二套连线。
- 文件中的布局缺失节点时按 `(0, 0)` 补齐；包含不存在的节点会被项目完整性验证拒绝。

## assets/index.json 与 assets/blobs

```json
{
  "assets": [
    {
      "id": "asset-...",
      "name": "登录按钮",
      "type": "imageTemplate",
      "contentHash": "64-char-lowercase-sha256",
      "format": "png",
      "sizeBytes": 12345,
      "width": 128,
      "height": 32
    }
  ]
}
```

- `id` 是逻辑资源身份；`contentHash` 是二进制内容身份。
- 实际二进制路径由二者之外的索引字段推导：`assets/blobs/{contentHash}.{format}`。
- 索引不得保存 `blobPath` 或本地绝对路径。
- 多个逻辑资源可共享同一内容哈希，但 ZIP 中只写一份二进制。
- 替换资源保留逻辑 ID，只更新内容哈希、格式、大小和尺寸。
- 支持 PNG、JPEG、WebP、BMP；格式通过文件内容识别并规范化。

## 安全限制

| 项目 | 上限 |
| --- | --- |
| 压缩包文件 | 1 GiB |
| 解压后总大小 | 2 GiB |
| ZIP 条目数量 | 20,000 |
| 单个 JSON 条目 | 16 MiB |
| 单个二进制资源 | 128 MiB |
| 图片单边尺寸 | 32,768 像素 |
| 图片像素总量 | 100,000,000 |
| JSON 深度 | 64 |
| 单条异常压缩比 | 1,000 |

打开项目只读取和验证数据，不执行其中任何脚本或程序。
