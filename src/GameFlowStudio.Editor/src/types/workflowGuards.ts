import { nodeTypes, type EditorScriptDocument, type NodeDataUpdate, type NodeType } from './workflow'

const nodeTypeSet = new Set<NodeType>(nodeTypes)

export function isNodeType(value: unknown): value is NodeType {
  return typeof value === 'string' && nodeTypeSet.has(value as NodeType)
}

export function isEditorScriptDocument(value: unknown): value is EditorScriptDocument {
  if (!isRecord(value)
    || value.protocolVersion !== 1
    || !isNonEmptyString(value.projectId)
    || !isNonNegativeInteger(value.revision)
    || !isNonEmptyString(value.scriptId)
    || !isNonEmptyString(value.scriptName)
    || !isEditorWorkflow(value.workflow)
    || !isEditorLayout(value.layout)) return false

  const nodeIds = new Set<string>()
  for (const node of value.workflow.nodes) {
    if (nodeIds.has(node.id)) return false
    nodeIds.add(node.id)
  }
  const edgeIds = new Set<string>()
  for (const edge of value.workflow.edges) {
    if (edgeIds.has(edge.id) || !nodeIds.has(edge.source) || !nodeIds.has(edge.target)) return false
    edgeIds.add(edge.id)
  }
  for (const nodeId of Object.keys(value.layout.nodes)) if (!nodeIds.has(nodeId)) return false
  for (const group of value.layout.groups) {
    if (!group.nodeIds.every(nodeId => nodeIds.has(nodeId))) return false
  }
  return true
}

export function isNodeDataUpdate(value: unknown): value is NodeDataUpdate {
  if (!isRecord(value)) return false
  if ('displayName' in value && typeof value.displayName !== 'string') return false
  if ('enabled' in value && typeof value.enabled !== 'boolean') return false
  if ('parameters' in value && !isRecord(value.parameters)) return false
  return Object.keys(value).every(key => key === 'displayName' || key === 'enabled' || key === 'parameters')
}

export function readRecord(value: unknown): Record<string, unknown> | null {
  return isRecord(value) ? value : null
}

function isEditorWorkflow(value: unknown): value is EditorScriptDocument['workflow'] {
  if (!isRecord(value) || !isExecutionSettings(value.settings) || !isVariables(value.variables)
    || !Array.isArray(value.nodes) || !Array.isArray(value.edges)) return false
  if (!value.nodes.every(isPersistedNode) || !value.edges.every(isWorkflowEdge)) return false
  return true
}

function isExecutionSettings(value: unknown): boolean {
  if (!isRecord(value) || !isRecord(value.windowScope)) return false
  const scope = value.windowScope
  return typeof scope.enabled === 'boolean'
    && typeof scope.matchPattern === 'string'
    && typeof scope.excludePattern === 'string'
    && (scope.executionMode === 'serial' || scope.executionMode === 'pseudoParallel' || scope.executionMode === 'parallel')
    && (value.interactionMode === 'foreground' || value.interactionMode === 'background')
    && isNonNegativeInteger(value.defaultNodeDelayMs)
}

function isVariables(value: unknown): boolean {
  if (!isRecord(value)) return false
  return Object.values(value).every(variable =>
    isRecord(variable)
    && (variable.type === 'string' || variable.type === 'number' || variable.type === 'boolean')
    && Object.hasOwn(variable, 'value'))
}

function isPersistedNode(value: unknown): boolean {
  return isRecord(value)
    && isNonEmptyString(value.id)
    && isNodeType(value.type)
    && isRecord(value.data)
    && typeof value.data.displayName === 'string'
    && typeof value.data.enabled === 'boolean'
    && isRecord(value.data.parameters)
    && !Object.hasOwn(value, 'position')
}

function isWorkflowEdge(value: unknown): boolean {
  return isRecord(value)
    && isNonEmptyString(value.id)
    && isNonEmptyString(value.source)
    && isNonEmptyString(value.sourceHandle)
    && isNonEmptyString(value.target)
    && isNonEmptyString(value.targetHandle)
}

function isEditorLayout(value: unknown): value is EditorScriptDocument['layout'] {
  if (!isRecord(value) || !isRecord(value.nodes) || !Array.isArray(value.groups)) return false
  if (value.viewport !== null && value.viewport !== undefined
    && (!isRecord(value.viewport)
      || !isFiniteNumber(value.viewport.x)
      || !isFiniteNumber(value.viewport.y)
      || !isFiniteNumber(value.viewport.zoom)
      || value.viewport.zoom <= 0)) return false
  for (const layout of Object.values(value.nodes)) {
    if (!isRecord(layout) || !isFiniteNumber(layout.x) || !isFiniteNumber(layout.y)) return false
    if ('width' in layout && layout.width !== undefined && !isFiniteNumber(layout.width)) return false
    if ('height' in layout && layout.height !== undefined && !isFiniteNumber(layout.height)) return false
  }
  return value.groups.every(isCanvasGroup)
}

function isCanvasGroup(value: unknown): boolean {
  return isRecord(value)
    && isNonEmptyString(value.id)
    && typeof value.name === 'string'
    && Array.isArray(value.nodeIds)
    && value.nodeIds.every(isNonEmptyString)
    && isRecord(value.position)
    && isFiniteNumber(value.position.x)
    && isFiniteNumber(value.position.y)
    && isRecord(value.size)
    && isFiniteNumber(value.size.width)
    && isFiniteNumber(value.size.height)
    && typeof value.collapsed === 'boolean'
    && !Object.hasOwn(value, 'externalEdges')
}

function isRecord(value: unknown): value is Record<string, unknown> {
  return typeof value === 'object' && value !== null && !Array.isArray(value)
}

function isNonEmptyString(value: unknown): value is string {
  return typeof value === 'string' && value.trim().length > 0
}

function isFiniteNumber(value: unknown): value is number {
  return typeof value === 'number' && Number.isFinite(value)
}

function isNonNegativeInteger(value: unknown): value is number {
  return typeof value === 'number' && Number.isInteger(value) && value >= 0
}
