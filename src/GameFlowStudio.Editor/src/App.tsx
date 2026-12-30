import { useCallback, useEffect, useMemo, useRef, useState, type MouseEvent as ReactMouseEvent, type PointerEvent as ReactPointerEvent } from 'react'
import {
  Background, BackgroundVariant, ControlButton, Controls, ReactFlow, ReactFlowProvider, useReactFlow,
  type Connection, type Edge, type NodeMouseHandler, type OnSelectionChangeParams,
} from '@xyflow/react'
import { EditorErrorBoundary } from './components/EditorErrorBoundary'
import { useEditorBridge, type EditorContextMenuCommand, type EditorContextMenuTarget } from './hooks/useEditorBridge'
import { useNodeClipboard } from './hooks/useNodeClipboard'
import { useWorkflowDocument } from './hooks/useWorkflowDocument'
import { GameNodeView } from './nodes/GameNode'
import { GroupNodeView } from './nodes/GroupNode'
import { postBridgeMessage } from './services/bridge'
import type { GameFlowNode } from './types/workflow'

interface RightSelectionState {
  pointerId: number
  startX: number
  startY: number
  bounds: DOMRect
}

interface SelectionBox {
  left: number
  top: number
  width: number
  height: number
}

function EditorCanvas() {
  const document = useWorkflowDocument()
  const { nodes, edges, selectNodes, selectAllNodes, invertNodeSelection, groupNodes, toggleGroup, ungroup, deleteNodes, deleteEdges } = document
  const flow = useReactFlow<GameFlowNode, Edge>()
  const nodeTypes = useMemo(() => ({ gameNode: GameNodeView, groupNode: GroupNodeView }), [])
  const renderEdges = useMemo(() => edges.map(edge => ({ ...edge, style: { ...edge.style, strokeWidth: 2 } })), [edges])
  const { copyNodes, pasteNodes, hasCopiedNodes } = useNodeClipboard(document.nodes, document.setNodes, document.readOnly, document.markChanged)
  const selectedNodeIds = useMemo(() => nodes.filter(node => node.selected && !node.data.group).map(node => node.id), [nodes])
  const [selectionBox, setSelectionBox] = useState<SelectionBox | null>(null)
  const rightSelection = useRef<RightSelectionState | null>(null)

  const requestContextMenu = useCallback((
    target: EditorContextMenuTarget,
    targetId: string | null,
    selectedCount: number,
  ) => {
    postBridgeMessage('context_menu_request', {
      target,
      targetId,
      readOnly: document.readOnly,
      selectedCount,
      hasCopiedNodes,
    })
  }, [document.readOnly, hasCopiedNodes])

  const executeContextMenuAction = useCallback(({ target, targetId, action }: EditorContextMenuCommand) => {
    if (document.readOnly && action !== 'properties') return

    switch (action) {
      case 'cut': {
        const ids = target === 'node' && targetId
          ? (nodes.find(node => node.id === targetId)?.selected && selectedNodeIds.length > 0 ? selectedNodeIds : [targetId])
          : target === 'canvas' ? selectedNodeIds : []
        if (ids.length === 0) return
        copyNodes(ids)
        deleteNodes(ids)
        break
      }
      case 'copy': {
        const ids = target === 'node' && targetId ? [targetId] : target === 'canvas' ? selectedNodeIds : []
        if (ids.length > 0) copyNodes(ids)
        break
      }
      case 'paste':
        if (target === 'canvas') pasteNodes()
        break
      case 'delete':
        if (target === 'canvas' && selectedNodeIds.length > 0) deleteNodes(selectedNodeIds)
        else if (target === 'node' && targetId) deleteNodes([targetId])
        else if (target === 'edge' && targetId) deleteEdges([targetId])
        break
      case 'selectAll':
        if (target === 'canvas') selectAllNodes()
        break
      case 'invert':
        if (target === 'canvas') invertNodeSelection()
        break
      case 'group':
        if (target === 'canvas' || target === 'node') groupNodes(selectedNodeIds)
        break
      case 'properties': {
        if (target !== 'node' || !targetId) return
        const node = nodes.find(item => item.id === targetId)
        if (!node) return
        selectNodes([node.id])
        postBridgeMessage('node_context_menu', {
          nodeId: node.id,
          nodeType: node.data.nodeType,
          data: node.data,
        })
        break
      }
      case 'toggleGroup':
        if (target === 'group' && targetId) toggleGroup(targetId)
        break
      case 'ungroup':
        if (target === 'group' && targetId) ungroup(targetId)
        break
    }
  }, [
    copyNodes, deleteEdges, deleteNodes, document.readOnly, groupNodes, invertNodeSelection, nodes, pasteNodes,
    selectAllNodes, selectNodes, selectedNodeIds, toggleGroup, ungroup,
  ])

  const bridgeHandlers = useMemo(() => ({
    exportDocument: document.exportDocument,
    importDocument: document.importDocument,
    addNode: document.addNode,
    updateNodeData: document.updateNodeData,
    updateExecutionStatus: document.updateExecutionStatus,
    clearExecutionState: document.clearExecutionState,
    setReadOnly: document.setReadOnly,
    executeContextMenuAction,
  }), [document.addNode, document.clearExecutionState, document.exportDocument, document.importDocument, document.setReadOnly, document.updateExecutionStatus, document.updateNodeData, executeContextMenuAction])

  useEditorBridge(bridgeHandlers)

  useEffect(() => {
    const onPointerMove = (event: PointerEvent) => {
      const active = rightSelection.current
      if (!active || active.pointerId !== event.pointerId) return
      event.preventDefault()
      const currentX = event.clientX - active.bounds.left
      const currentY = event.clientY - active.bounds.top
      const startX = active.startX - active.bounds.left
      const startY = active.startY - active.bounds.top
      setSelectionBox({
        left: Math.min(startX, currentX),
        top: Math.min(startY, currentY),
        width: Math.abs(currentX - startX),
        height: Math.abs(currentY - startY),
      })
    }

    const onPointerUp = (event: PointerEvent) => {
      const active = rightSelection.current
      if (!active || active.pointerId !== event.pointerId) return
      event.preventDefault()
      rightSelection.current = null
      setSelectionBox(null)

      const left = Math.min(active.startX, event.clientX)
      const top = Math.min(active.startY, event.clientY)
      const width = Math.abs(event.clientX - active.startX)
      const height = Math.abs(event.clientY - active.startY)
      if (width < 4 || height < 4) return

      const start = flow.screenToFlowPosition({ x: left, y: top })
      const end = flow.screenToFlowPosition({ x: left + width, y: top + height })
      const selected = flow.getIntersectingNodes({ x: start.x, y: start.y, width: end.x - start.x, height: end.y - start.y }, false)
        .filter(node => !node.data.group)
      selectNodes(selected.map(node => node.id))
    }

    window.addEventListener('pointermove', onPointerMove, { passive: false })
    window.addEventListener('pointerup', onPointerUp, { passive: false })
    window.addEventListener('pointercancel', onPointerUp, { passive: false })
    return () => {
      window.removeEventListener('pointermove', onPointerMove)
      window.removeEventListener('pointerup', onPointerUp)
      window.removeEventListener('pointercancel', onPointerUp)
    }
  }, [flow, selectNodes])

  const isValidConnection = useCallback((connection: Connection | Edge) => {
    const source = nodes.find(node => node.id === connection.source)
    const target = nodes.find(node => node.id === connection.target)
    if (!source || !target || source.id === target.id) return false
    if ((!source.data.group && source.data.nodeType === 'end')
      || (!target.data.group && target.data.nodeType === 'start')) return false
    const currentEdgeId = 'id' in connection ? connection.id : undefined
    return !edges.some(edge =>
      edge.id !== currentEdgeId
      && edge.source === connection.source
      && edge.sourceHandle === connection.sourceHandle,
    )
  }, [edges, nodes])

  const onSelectionChange = useCallback(({ nodes }: OnSelectionChangeParams<GameFlowNode, Edge>) => {
    const realNodes = nodes.filter(node => !node.data.group)
    const selection = realNodes.length === 1 ? { nodeId: realNodes[0].id, nodeType: realNodes[0].data.nodeType, data: realNodes[0].data } : null
    postBridgeMessage('node_selected', selection)
  }, [])

  const onNodeContextMenu: NodeMouseHandler<GameFlowNode> = useCallback((event, node) => {
    event.preventDefault()
    event.stopPropagation()
    if (node.data.group) {
      requestContextMenu('group', node.id, 0)
      return
    }
    const selectedCount = node.selected ? selectedNodeIds.length : 1
    if (!node.selected) selectNodes([node.id])
    requestContextMenu('node', node.id, selectedCount)
  }, [requestContextMenu, selectNodes, selectedNodeIds.length])

  const onEdgeContextMenu = useCallback((event: ReactMouseEvent, edge: Edge) => {
    event.preventDefault()
    event.stopPropagation()
    requestContextMenu('edge', edge.id, 0)
  }, [requestContextMenu])

  const onEditorPointerDownCapture = useCallback((event: ReactPointerEvent<HTMLDivElement>) => {
    if (event.button !== 2 || event.pointerType !== 'mouse') return
    const target = event.target instanceof Element ? event.target : null
    if (target?.closest('.react-flow__node, .react-flow__edge, .react-flow__controls, .flow-toolbar, .empty-hint')) return

    event.preventDefault()
    event.stopPropagation()
    rightSelection.current = {
      pointerId: event.pointerId,
      startX: event.clientX,
      startY: event.clientY,
      bounds: event.currentTarget.getBoundingClientRect(),
    }
    const bounds = rightSelection.current.bounds
    setSelectionBox({ left: event.clientX - bounds.left, top: event.clientY - bounds.top, width: 0, height: 0 })
  }, [])

  const onPaneContextMenu = useCallback((event: ReactMouseEvent | globalThis.MouseEvent) => {
    event.preventDefault()
    requestContextMenu('canvas', null, selectedNodeIds.length)
  }, [requestContextMenu, selectedNodeIds.length])

  return <div className="editor" onPointerDownCapture={onEditorPointerDownCapture} onContextMenu={event => event.preventDefault()}>
    {document.nodes.length === 0 && <div className="empty-hint"><div><strong>暂无节点</strong><br />从顶部工具栏添加操作卡片</div></div>}
    <ReactFlow
      nodes={document.nodes} edges={renderEdges} nodeTypes={nodeTypes}
      onNodesChange={document.onNodesChange} onEdgesChange={document.onEdgesChange}
      onConnect={document.onConnect} isValidConnection={isValidConnection} onSelectionChange={onSelectionChange}
      onNodeContextMenu={onNodeContextMenu} onEdgeContextMenu={onEdgeContextMenu} onPaneContextMenu={onPaneContextMenu}
      nodesDraggable={!document.readOnly} nodesConnectable={!document.readOnly} edgesReconnectable={!document.readOnly}
      deleteKeyCode={document.readOnly ? null : ['Backspace', 'Delete']}
      proOptions={{ hideAttribution: true }}
      minZoom={.2} maxZoom={1.5}>
      <Background variant={BackgroundVariant.Dots} gap={22} size={1.2} color="var(--canvas-grid)" />
      <Controls showInteractive={false} position="top-left">
        <ControlButton className="organize-control-button" onClick={document.arrangeNodes} disabled={document.readOnly || document.nodes.length < 2} aria-label="紧凑整理流程" title="紧凑整理并聚焦流程">
          <svg viewBox="0 0 24 24" aria-hidden="true" focusable="false">
            <rect x="3" y="3" width="6" height="5" rx="1" />
            <rect x="15" y="3" width="6" height="5" rx="1" />
            <rect x="9" y="16" width="6" height="5" rx="1" />
            <path d="M9 5.5h6M6 8v4c0 .8.7 1.5 1.5 1.5h4.5M18 8v4c0 .8-.7 1.5-1.5 1.5H12" />
          </svg>
        </ControlButton>
      </Controls>
    </ReactFlow>
    {selectionBox && <div className="right-selection-box" style={selectionBox} aria-hidden="true" />}
  </div>
}

export default function App() {
  return <EditorErrorBoundary><ReactFlowProvider><EditorCanvas /></ReactFlowProvider></EditorErrorBoundary>
}
