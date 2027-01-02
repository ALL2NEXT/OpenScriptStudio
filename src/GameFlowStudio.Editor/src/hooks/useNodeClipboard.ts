import { useCallback, useEffect, useRef, useState } from 'react'
import type { Edge } from '@xyflow/react'
import { postBridgeMessage, subscribeBridge } from '../services/bridge'
import { readRecord } from '../types/workflowGuards'
import { nextNodeId, type GameFlowNode } from '../types/workflow'
import type { useEditorScriptDocument } from './useEditorScriptDocument'

interface Clipboard {
  id: string
  projectId: string
  scriptId: string
  nodes: GameFlowNode[]
  edges: Edge[]
  assetIds: string[]
}

export function useNodeClipboard({
  nodes, edges, setNodes, setEdges, readOnly, markChanged, projectId, scriptId,
}: ReturnType<typeof useEditorScriptDocument>) {
  const clipboard = useRef<Clipboard | null>(null)
  const [hasCopiedNodes, setHasCopiedNodes] = useState(false)

  const copyNodes = useCallback((nodeIds: string[]) => {
    if (readOnly) return
    const ids = new Set(nodeIds)
    const selected = nodes.filter(node => !node.data.group && ids.has(node.id))
    if (!selected.length) return
    const assetIds = [...new Set(selected.flatMap(node => Object.entries(node.data.parameters)
      .flatMap(([key, value]) => /AssetId$/i.test(key) && typeof value === 'string' && value ? [value] : [])))]
    const id = crypto.randomUUID()
    clipboard.current = {
      id, projectId, scriptId, assetIds,
      nodes: structuredClone(selected),
      edges: edges.filter(edge => ids.has(edge.source) && ids.has(edge.target)),
    }
    postBridgeMessage('copy_node_assets', { clipboardId: id, projectId, assetIds })
    setHasCopiedNodes(true)
  }, [edges, nodes, projectId, readOnly, scriptId])

  const applyPaste = useCallback((copy: Clipboard, assets: Record<string, unknown>) => {
    if (readOnly) return
    const ids = new Map(copy.nodes.map(node => [node.id, nextNodeId()]))
    const pasted = copy.nodes.map(({ id, position, data }): GameFlowNode => {
      const parameters = structuredClone(data.parameters)
      for (const [key, value] of Object.entries(parameters)) {
        if (/AssetId$/i.test(key) && typeof value === 'string' && typeof assets[value] === 'string')
          parameters[key] = assets[value]
      }
      if (data.nodeType === 'jump') {
        const action = parameters.actionId
        if (parameters.scriptId === copy.scriptId && typeof action === 'string' && ids.has(action)) {
          parameters.scriptId = scriptId
          parameters.actionId = ids.get(action)
        } else if (projectId !== copy.projectId) {
          parameters.scriptId = ''
          parameters.actionId = ''
        }
      }
      return {
        id: ids.get(id)!, type: 'gameNode', selected: true,
        position: { x: position.x + 32, y: position.y + 32 },
        data: { nodeType: data.nodeType, displayName: data.displayName, enabled: data.enabled, parameters },
      }
    })
    const links = copy.edges.map(edge => ({
      ...edge, id: `edge-${crypto.randomUUID()}`, selected: false,
      source: ids.get(edge.source)!, target: ids.get(edge.target)!,
    }))
    setNodes(current => [...current.map(node => ({ ...node, selected: false })), ...pasted])
    setEdges(current => [...current, ...links])
    markChanged()
  }, [markChanged, projectId, readOnly, scriptId, setEdges, setNodes])

  const pasteNodes = useCallback(() => {
    const copy = clipboard.current
    if (readOnly || !copy) return
    if (!copy.assetIds.length) return applyPaste(copy, {})
    postBridgeMessage('paste_node_assets', { clipboardId: copy.id, projectId, scriptId })
  }, [applyPaste, projectId, readOnly, scriptId])

  useEffect(() => subscribeBridge(message => {
    if (message.type !== 'node_assets_ready') return
    const payload = readRecord(message.payload)
    const assets = readRecord(payload?.assetIds)
    const copy = clipboard.current
    if (copy && assets && payload?.clipboardId === copy.id
      && payload.projectId === projectId && payload.scriptId === scriptId) applyPaste(copy, assets)
  }), [applyPaste, projectId, scriptId])

  useEffect(() => {
    const keyHandler = (event: KeyboardEvent) => {
      if (readOnly || !event.ctrlKey) return
      if (event.key.toLowerCase() === 'c') copyNodes(nodes.filter(node => node.selected).map(node => node.id))
      if (event.key.toLowerCase() === 'v' && clipboard.current) {
        event.preventDefault()
        pasteNodes()
      }
    }
    window.addEventListener('keydown', keyHandler)
    return () => window.removeEventListener('keydown', keyHandler)
  }, [copyNodes, nodes, pasteNodes, readOnly])

  return { copyNodes, pasteNodes, hasCopiedNodes }
}
