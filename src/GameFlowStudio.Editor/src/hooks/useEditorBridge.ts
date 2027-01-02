import { flushSync } from 'react-dom'
import { useEffect, useLayoutEffect, useRef } from 'react'
import { postBridgeMessage, subscribeBridge } from '../services/bridge'
import type { BridgeMessage, EditorScriptDocument, NodeDataUpdate, NodeType } from '../types/workflow'
import { isEditorScriptDocument, isNodeDataUpdate, isNodeType, readRecord } from '../types/workflowGuards'

export type EditorContextMenuTarget = 'canvas' | 'node' | 'edge' | 'group'
export type EditorCanvasAction = 'zoomIn' | 'zoomOut' | 'resetZoom' | 'fitView' | 'arrange'
export type EditorContextMenuAction =
  | 'cut'
  | 'copy'
  | 'paste'
  | 'delete'
  | 'selectAll'
  | 'invert'
  | 'group'
  | 'arrange'
  | 'properties'
  | 'toggleGroup'
  | 'ungroup'

export interface EditorContextMenuCommand {
  target: EditorContextMenuTarget
  targetId: string | null
  action: EditorContextMenuAction
}

interface EditorBridgeHandlers {
  exportDocument: () => EditorScriptDocument
  importDocument: (document: EditorScriptDocument) => void
  currentProjectId: () => string
  currentScriptId: () => string
  addNode: (nodeType: NodeType) => void
  updateNodeData: (nodeId: string, data: NodeDataUpdate) => void
  updateExecutionStatus: (nodeId: string, status: 'running' | 'success' | 'error') => void
  clearExecutionState: () => void
  setReadOnly: (readOnly: boolean) => void
  updateCanvasAppearance: (payload: unknown) => void
  executeContextMenuAction: (command: EditorContextMenuCommand) => void
  executeCanvasAction: (action: EditorCanvasAction) => void
}

export function useEditorBridge(handlers: EditorBridgeHandlers): void {
  const handlersRef = useRef(handlers)
  useLayoutEffect(() => {
    handlersRef.current = handlers
  }, [handlers])

  useEffect(() => {
    const unsubscribe = subscribeBridge((message: BridgeMessage) => flushSync(() => routeMessage(message, handlersRef.current)))
    postBridgeMessage('editor_ready')
    return unsubscribe
  }, [])
}

function routeMessage(message: BridgeMessage, handlers: EditorBridgeHandlers): void {
  switch (message.type) {
    case 'load_script_document': case 'request_load_script_document': {
      const isRequest = message.type === 'request_load_script_document'
      if (!isEditorScriptDocument(message.payload)) {
        if (isRequest && message.requestId)
          postBridgeMessage('script_document_loaded', { success: false, error: 'invalid script document' }, message.requestId)
        return reject(message.type, 'invalid script document')
      }
      if (isRequest && !message.requestId) return reject(message.type, 'missing request id')
      try {
        handlers.importDocument(message.payload)
        if (isRequest && message.requestId)
          postBridgeMessage('script_document_loaded', { success: true, scriptId: message.payload.scriptId }, message.requestId)
      } catch (error) {
        if (isRequest && message.requestId) {
          postBridgeMessage('script_document_loaded', {
            success: false,
            error: error instanceof Error ? error.message : String(error),
          }, message.requestId)
        }
        reportError(message.type, error)
      }
      break
    }
    case 'request_export_script_document': {
      if (!message.requestId) return reject(message.type, 'missing request id')
      const payload = readRecord(message.payload)
      if (payload?.projectId !== handlers.currentProjectId() || payload.scriptId !== handlers.currentScriptId()
        || !Number.isSafeInteger(payload.revision)) {
        postBridgeMessage('export_script_document', null, message.requestId)
        return reject(message.type, 'stale export request')
      }
      postBridgeMessage('export_script_document', { ...handlers.exportDocument(), revision: payload.revision }, message.requestId)
      break
    }
    case 'add_node': {
      const payload = readRecord(message.payload)
      if (!payload || !isNodeType(payload.nodeType)) return reject(message.type, 'invalid node type')
      try {
        handlers.addNode(payload.nodeType)
      } catch (error) {
        reportError(message.type, error)
      }
      break
    }
    case 'update_node_data': {
      const payload = readRecord(message.payload)
      if (payload?.projectId !== handlers.currentProjectId() || payload.scriptId !== handlers.currentScriptId()
        || !isNonEmptyString(payload.nodeId) || !isNodeDataUpdate(payload.data))
        return reject(message.type, 'invalid node update')
      handlers.updateNodeData(payload.nodeId, payload.data)
      break
    }
    case 'highlight_node': routeExecutionStatus(message, handlers, 'running'); break
    case 'mark_node_success': routeExecutionStatus(message, handlers, 'success'); break
    case 'mark_node_error': routeExecutionStatus(message, handlers, 'error'); break
    case 'clear_execution_state': handlers.clearExecutionState(); break
    case 'request_set_editor_readonly': {
      if (!message.requestId) return reject(message.type, 'missing request id')
      const payload = readRecord(message.payload)
      if (!payload || typeof payload.readOnly !== 'boolean') {
        postBridgeMessage('editor_readonly_set', { success: false, error: 'invalid read-only state' }, message.requestId)
        return reject(message.type, 'invalid read-only state')
      }
      handlers.setReadOnly(payload.readOnly)
      postBridgeMessage('editor_readonly_set', { success: true, readOnly: payload.readOnly }, message.requestId)
      break
    }
    case 'context_menu_action': {
      const payload = readRecord(message.payload)
      if (!payload
        || !isContextMenuTarget(payload.target)
        || !isContextMenuAction(payload.action)
        || (payload.targetId !== null && !isNonEmptyString(payload.targetId)))
        return reject(message.type, 'invalid context menu command')
      handlers.executeContextMenuAction({
        target: payload.target,
        targetId: payload.targetId,
        action: payload.action,
      })
      break
    }
    case 'canvas_action': {
      const payload = readRecord(message.payload)
      if (!payload || !isCanvasAction(payload.action))
        return reject(message.type, 'invalid canvas action')
      handlers.executeCanvasAction(payload.action)
      break
    }
    case 'update_canvas_appearance':
      handlers.updateCanvasAppearance(message.payload)
      break
  }
}

function routeExecutionStatus(
  message: BridgeMessage,
  handlers: EditorBridgeHandlers,
  status: 'running' | 'success' | 'error',
): void {
  const payload = readRecord(message.payload)
  if (!payload || !isNonEmptyString(payload.nodeId)) return reject(message.type, 'invalid node id')
  if (isNonEmptyString(payload.scriptId) && payload.scriptId !== handlers.currentScriptId())
    return reject(message.type, 'stale script id')
  handlers.updateExecutionStatus(payload.nodeId, status)
}

function reject(type: string, reason: string): void {
  console.warn(`[editor bridge] Ignored "${type}": ${reason}.`)
}

function reportError(type: string, error: unknown): void {
  const message = error instanceof Error ? error.message : String(error)
  console.error(`[editor bridge] Failed to handle "${type}": ${message}`)
  postBridgeMessage('editor_error', { type, message })
}

function isNonEmptyString(value: unknown): value is string {
  return typeof value === 'string' && value.trim().length > 0
}

function isContextMenuTarget(value: unknown): value is EditorContextMenuTarget {
  return value === 'canvas' || value === 'node' || value === 'edge' || value === 'group'
}

function isContextMenuAction(value: unknown): value is EditorContextMenuAction {
  return value === 'cut'
    || value === 'copy'
    || value === 'paste'
    || value === 'delete'
    || value === 'selectAll'
    || value === 'invert'
    || value === 'group'
    || value === 'arrange'
    || value === 'properties'
    || value === 'toggleGroup'
    || value === 'ungroup'
}

function isCanvasAction(value: unknown): value is EditorCanvasAction {
  return value === 'zoomIn'
    || value === 'zoomOut'
    || value === 'resetZoom'
    || value === 'fitView'
    || value === 'arrange'
}
