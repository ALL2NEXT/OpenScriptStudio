import { useCallback, useEffect, useMemo, useRef, useState, type CSSProperties, type MouseEvent as ReactMouseEvent, type PointerEvent as ReactPointerEvent } from 'react'
import {
  ReactFlow, ReactFlowProvider, useReactFlow, useViewport,
  type Connection, type Edge, type NodeMouseHandler, type OnSelectionChangeParams,
} from '@xyflow/react'
import { CanvasBackground } from './components/CanvasBackground'
import { CanvasAppearanceMenu } from './components/CanvasAppearanceMenu'
import { EditorErrorBoundary } from './components/EditorErrorBoundary'
import { CanvasGridLayer } from './components/CanvasGridLayer'
import {
  useEditorBridge,
  type EditorCanvasAction,
  type EditorContextMenuCommand,
  type EditorContextMenuTarget,
} from './hooks/useEditorBridge'
import { useCanvasAppearance } from './hooks/useCanvasAppearance'
import { useNodeClipboard } from './hooks/useNodeClipboard'
import { useEditorScriptDocument } from './hooks/useEditorScriptDocument'
import { GameNodeView } from './nodes/GameNode'
import { GroupNodeView } from './nodes/GroupNode'
import { postBridgeMessage } from './services/bridge'
import { displayEdges, type GameFlowNode } from './types/workflow'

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
  const document = useEditorScriptDocument()
  const { nodes, edges, scriptId, selectNodes, selectAllNodes, invertNodeSelection, groupNodes, toggleGroup, ungroup, deleteNodes, deleteEdges, arrangeNodes } = document
  const flow = useReactFlow<GameFlowNode, Edge>()
  const { zoom } = useViewport()
  const {
    appearance,
    imageUrl,
    updateAppearance,
    presets,
    customPresets,
    imageUrls,
    activePresetId,
    gridVisible,
    darkBackground,
    complexBackground,
  } = useCanvasAppearance()
  const nodeTypes = useMemo(() => ({ gameNode: GameNodeView, groupNode: GroupNodeView }), [])
  const renderEdges = useMemo(() => displayEdges(nodes, edges), [nodes, edges])
  const { copyNodes, pasteNodes, hasCopiedNodes } = useNodeClipboard(document)
  const selectedNodeIds = useMemo(() => nodes.filter(node => node.selected && !node.data.group).map(node => node.id), [nodes])
  const actionNodeCount = useMemo(() => nodes.filter(node => !node.data.group).length, [nodes])
  const [selectionBox, setSelectionBox] = useState<SelectionBox | null>(null)
  const rightSelection = useRef<RightSelectionState | null>(null)
  const canvasAppearanceClass = [
    darkBackground ? 'canvas-appearance-dark' : '',
    complexBackground ? 'canvas-appearance-complex' : '',
  ].filter(Boolean).join(' ') || undefined
  const canvasSurfaceStyle = {
    '--canvas-bg': appearance.background.color,
    '--canvas-grid': appearance.grid.color,
  } as CSSProperties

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
      nodeCount: actionNodeCount,
    })
  }, [actionNodeCount, document.readOnly, hasCopiedNodes])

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
      case 'arrange':
        if (target === 'canvas') arrangeNodes()
        break
      case 'properties': {
        if (target !== 'node' || !targetId) return
        const node = nodes.find(item => item.id === targetId)
        if (!node) return
        selectNodes([node.id])
        postBridgeMessage('node_context_menu', {
          scriptId,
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
    arrangeNodes, copyNodes, deleteEdges, deleteNodes, document.readOnly, groupNodes, invertNodeSelection, nodes, pasteNodes,
    scriptId, selectAllNodes, selectNodes, selectedNodeIds, toggleGroup, ungroup,
  ])

  const executeCanvasAction = useCallback((action: EditorCanvasAction) => {
    switch (action) {
      case 'zoomIn':
        void flow.zoomIn({ duration: 150 })
        break
      case 'zoomOut':
        void flow.zoomOut({ duration: 150 })
        break
      case 'resetZoom':
        void flow.zoomTo(1, { duration: 150 })
        break
      case 'fitView':
        void flow.fitView({ padding: .1, minZoom: .2, maxZoom: 1, duration: 220 })
        break
      case 'arrange':
        arrangeNodes()
        break
    }
  }, [arrangeNodes, flow])

  const bridgeHandlers = useMemo(() => ({
    exportDocument: document.exportDocument,
    importDocument: document.importDocument,
    currentProjectId: () => document.projectId,
    currentScriptId: () => scriptId,
    addNode: document.addNode,
    updateNodeData: document.updateNodeData,
    updateExecutionStatus: document.updateExecutionStatus,
    clearExecutionState: document.clearExecutionState,
    setReadOnly: document.setReadOnly,
    updateCanvasAppearance: updateAppearance,
    executeContextMenuAction,
    executeCanvasAction,
  }), [document.projectId, document.addNode, document.clearExecutionState, document.exportDocument, document.importDocument, document.setReadOnly, document.updateExecutionStatus, document.updateNodeData, executeCanvasAction, executeContextMenuAction, scriptId, updateAppearance])

  useEditorBridge(bridgeHandlers)

  const zoomPercent = Math.round(zoom * 100)
  useEffect(() => {
    postBridgeMessage('canvas_stats_changed', { nodeCount: actionNodeCount })
  }, [actionNodeCount])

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
    if (!source || !target || source.data.group || target.data.group || source.id === target.id) return false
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
    postBridgeMessage('node_selected', selection
      ? { ...selection, scriptId }
      : null)
  }, [scriptId])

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
    if (target?.closest('.react-flow__node, .react-flow__edge, .canvas-view-controls, .empty-hint')) return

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
      className={canvasAppearanceClass}
      style={canvasSurfaceStyle}
      onNodesChange={document.onNodesChange} onEdgesChange={document.onEdgesChange}
      onConnect={document.onConnect} isValidConnection={isValidConnection} onSelectionChange={onSelectionChange}
      onNodeContextMenu={onNodeContextMenu} onEdgeContextMenu={onEdgeContextMenu} onPaneContextMenu={onPaneContextMenu}
      nodesDraggable={!document.readOnly} nodesConnectable={!document.readOnly} edgesReconnectable={!document.readOnly}
      onBeforeDelete={async ({ nodes: removed, edges: links }) => ({
        nodes: removed,
        edges: links.filter(edge => edge.selected || !removed.some(node =>
          node.data.group && (edge.source === node.id || edge.target === node.id))),
      })}
      onMoveEnd={event => { if (event && !document.readOnly) document.markChanged() }}
      deleteKeyCode={document.readOnly ? null : ['Backspace', 'Delete']}
      proOptions={{ hideAttribution: true }}
      minZoom={.2} maxZoom={1.5}>
      <CanvasBackground appearance={appearance} imageUrl={imageUrl} />
      <CanvasGridLayer grid={appearance.grid} />
    </ReactFlow>
    <div className="canvas-view-controls" role="toolbar" aria-label="画布视图控制">
      <span className="canvas-view-summary">
        {actionNodeCount} 个节点 · 已选 {selectedNodeIds.length}
      </span>
      <span className="canvas-view-divider" aria-hidden="true" />
      <button type="button" onClick={() => executeCanvasAction('zoomOut')} title="缩小画布" aria-label="缩小画布">−</button>
      <button type="button" className="canvas-view-zoom" onClick={() => executeCanvasAction('resetZoom')} title="恢复到 100%" aria-label="恢复画布缩放比例">{zoomPercent}%</button>
      <button type="button" onClick={() => executeCanvasAction('zoomIn')} title="放大画布" aria-label="放大画布">+</button>
      <span className="canvas-view-divider" aria-hidden="true" />
      <button type="button" className="canvas-view-fit" onClick={() => executeCanvasAction('fitView')} title="将全部流程适应到可视区域">适应画布</button>
      <span className="canvas-view-divider" aria-hidden="true" />
      <CanvasAppearanceMenu
        presets={presets}
        customPresets={customPresets}
        imageUrls={imageUrls}
        activePresetId={activePresetId}
        gridVisible={gridVisible}
      />
    </div>
    {selectionBox && <div className="right-selection-box" style={selectionBox} aria-hidden="true" />}
  </div>
}

export default function App() {
  return <EditorErrorBoundary><ReactFlowProvider><EditorCanvas /></ReactFlowProvider></EditorErrorBoundary>
}
