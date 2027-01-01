import type { Edge, Node, Viewport } from '@xyflow/react'

export const nodeTypes = [
  'start', 'mouseClick', 'mouseMove', 'mouseDrag', 'mouseScroll', 'keyPress', 'textInput', 'wait',
  'colorCondition', 'imageCondition', 'ocrCondition', 'jump', 'runProgram', 'closeProgram',
  'minimizeWindow', 'arrangeWindows', 'setWindowResolution', 'end',
] as const

export type NodeType = (typeof nodeTypes)[number]
export type ExecutionStatus = 'none' | 'running' | 'success' | 'error'

export interface PersistedNodeData {
  displayName: string
  enabled: boolean
  parameters: Record<string, unknown>
}

export type NodeDataUpdate = Partial<PersistedNodeData>

export interface EditorNodeData extends PersistedNodeData, Record<string, unknown> {
  nodeType: NodeType
  executionStatus?: ExecutionStatus
  group?: CanvasGroup
}

export type GameFlowNode = Node<EditorNodeData, 'gameNode' | 'groupNode'>

export interface CanvasGroup {
  id: string
  name: string
  nodeIds: string[]
  position: { x: number; y: number }
  size: { width: number; height: number }
  collapsed: boolean
}

export interface PersistedEdge {
  id: string
  source: string
  sourceHandle: string
  target: string
  targetHandle: string
}

export interface WindowScope {
  enabled: boolean
  matchPattern: string
  excludePattern: string
  executionMode: 'serial' | 'pseudoParallel' | 'parallel'
}

export interface ExecutionSettings {
  windowScope: WindowScope
  interactionMode: 'foreground' | 'background'
  defaultNodeDelayMs: number
}

export interface PersistedNode {
  id: string
  type: NodeType
  data: PersistedNodeData
}

export interface EditorWorkflow {
  settings: ExecutionSettings
  variables: Record<string, { type: 'string' | 'number' | 'boolean'; value: unknown }>
  nodes: PersistedNode[]
  edges: PersistedEdge[]
}

export interface NodeLayout {
  x: number
  y: number
  width?: number
  height?: number
}

export interface EditorScriptLayout {
  nodes: Record<string, NodeLayout>
  groups: CanvasGroup[]
  viewport: Viewport | null
}

export interface EditorScriptDocument {
  protocolVersion: 1
  projectId: string
  revision: number
  scriptId: string
  scriptName: string
  workflow: EditorWorkflow
  layout: EditorScriptLayout
}

export interface BridgeMessage<T = unknown> { type: string; requestId?: string; payload?: T }

export function nextNodeId(): string {
  return `node-${crypto.randomUUID()}`
}

export const nodeLabels: Record<NodeType, string> = {
  colorCondition: '色判断', imageCondition: '图判断', ocrCondition: '文本判断',
  jump: '跳转',
  start: '开始', mouseClick: '点击', mouseMove: '鼠标移动', mouseDrag: '鼠标拖动', mouseScroll: '鼠标滑动', keyPress: '键盘按键',
  textInput: '输入文本', wait: '等待', runProgram: '启动程序', closeProgram: '关闭程序',
  minimizeWindow: '最小化窗口', arrangeWindows: '窗口整理',
  setWindowResolution: '设置窗口分辨率', end: '结束',
}

export const defaultParameters: Record<NodeType, Record<string, unknown>> = {
  colorCondition: { coordinateMode: 'followScript', x: 0, y: 0, width: 1, height: 1, targetColor: '#FFFFFF', tolerance: 10, minMatchRatio: 1 },
  imageCondition: { imageSearchMode: 'fixed', coordinateMode: 'followScript', imageMatchEngine: 'custom', imageAssetId: '', x: 0, y: 0, tolerance: 10, matchThreshold: 0.95 },
  ocrCondition: { textSearchMode: 'fixed', coordinateMode: 'followScript', ocrEngine: 'gemini', x: 0, y: 0, width: 1, height: 1, targetText: '', matchThreshold: 0.8 },
  jump: { scriptId: '', actionId: '' },
  start: {}, end: {},
  mouseClick: { coordinateMode: 'followScript', x: 500, y: 300, button: 'left', clickCount: 1, intervalMs: 100 },
  mouseMove: { coordinateMode: 'followScript', x: 500, y: 300, durationMs: 0 },
  mouseDrag: { coordinateMode: 'followScript', startX: 500, startY: 300, endX: 700, endY: 300, button: 'left', durationMs: 500 },
  mouseScroll: { coordinateMode: 'followScript', x: 500, y: 300, delta: 120 },
  keyPress: { key: 'A', durationMs: 50, repeatCount: 1, intervalMs: 100 },
  textInput: { text: 'Hello OpenScript', intervalMs: 30 },
  wait: { durationMs: 1000 },
  runProgram: { path: '', arguments: '' },
  closeProgram: { titlePattern: '.*' },
  minimizeWindow: { titlePattern: '.*' },
  arrangeWindows: { titlePattern: '.*', x: 0, y: 0, offsetY: 20 },
  setWindowResolution: { titlePattern: '.*', width: 1280, height: 720 },
}

function normalizedParameters(node: PersistedNode): Record<string, unknown> {
  return { ...defaultParameters[node.type], ...node.data.parameters }
}

export interface WorkflowGraph {
  nodes: GameFlowNode[]
  edges: Edge[]
}

export function fromDocument(document: EditorScriptDocument): WorkflowGraph {
  const groups = document.layout.groups ?? []
  const groupByNode = new Map(groups.flatMap(group => group.nodeIds.map(nodeId => [nodeId, group] as const)))
  const graphNodes: GameFlowNode[] = document.workflow.nodes.map(node => {
    const group = groupByNode.get(node.id)
    const position = document.layout.nodes[node.id] ?? { x: 0, y: 0 }
    return {
      id: node.id,
      type: 'gameNode',
      position: { x: position.x, y: position.y },
      width: position.width,
      height: position.height,
      hidden: group?.collapsed ?? false,
      data: {
        nodeType: node.type,
        displayName: node.data.displayName,
        enabled: node.data.enabled,
        parameters: normalizedParameters(node),
      },
    }
  })
  const groupNodes: GameFlowNode[] = groups.map(group => ({
    id: group.id,
    type: 'groupNode',
    position: { ...group.position },
    selectable: true,
    zIndex: -1,
    data: {
      nodeType: 'start',
      displayName: group.name,
      enabled: true,
      parameters: {},
      group,
    },
  }))
  return {
    nodes: [...groupNodes, ...graphNodes],
    edges: document.workflow.edges.flatMap(edge => {
      const sourceGroup = groupByNode.get(edge.source)
      const targetGroup = groupByNode.get(edge.target)
      if (sourceGroup?.collapsed && sourceGroup.id === targetGroup?.id) return []
      return [{
        ...edge,
        source: sourceGroup?.collapsed ? sourceGroup.id : edge.source,
        target: targetGroup?.collapsed ? targetGroup.id : edge.target,
        type: 'smoothstep',
      }]
    }),
  }
}

export function toDocument(
  source: EditorScriptDocument,
  nodes: GameFlowNode[],
  edges: Edge[],
  viewport?: Viewport,
): EditorScriptDocument {
  const groups = source.layout.groups ?? []
  const groupById = new Map(groups.map(group => [group.id, group] as const))
  const realEdges: PersistedEdge[] = edges.map(edge => ({
    id: edge.id,
    source: resolveGroupEndpoint(edge.source, groupById, 'source'),
    sourceHandle: edge.sourceHandle ?? 'output',
    target: resolveGroupEndpoint(edge.target, groupById, 'target'),
    targetHandle: edge.targetHandle ?? 'input',
  }))
  const realNodes = nodes.filter(node => !node.data.group)
  const nodeLayouts: EditorScriptLayout['nodes'] = {}
  for (const node of realNodes) {
    nodeLayouts[node.id] = {
      x: node.position.x,
      y: node.position.y,
      ...(typeof node.width === 'number' && Number.isFinite(node.width) ? { width: node.width } : {}),
      ...(typeof node.height === 'number' && Number.isFinite(node.height) ? { height: node.height } : {}),
    }
  }
  return {
    ...source,
    workflow: {
      ...source.workflow,
      nodes: realNodes.map(node => ({
        id: node.id,
        type: node.data.nodeType,
        data: {
          displayName: node.data.displayName,
          enabled: node.data.enabled,
          parameters: { ...node.data.parameters },
        },
      })),
      edges: realEdges,
    },
    layout: {
      nodes: nodeLayouts,
      groups,
      viewport: viewport ?? source.layout.viewport,
    },
  }
}

function resolveGroupEndpoint(
  nodeId: string,
  groups: Map<string, CanvasGroup>,
  side: 'source' | 'target',
): string {
  const group = groups.get(nodeId)
  if (!group || group.nodeIds.length === 0) return nodeId
  return side === 'source' ? group.nodeIds[group.nodeIds.length - 1] : group.nodeIds[0]
}
