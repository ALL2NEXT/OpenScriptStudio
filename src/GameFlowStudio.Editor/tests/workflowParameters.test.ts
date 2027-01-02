import { isEditorScriptDocument } from '../src/types/workflowGuards.ts'
import assert from 'node:assert/strict'
import test from 'node:test'
import {
  defaultParameters,
  fromDocument, displayEdges, toDocument,
  nodeTypes,
  type EditorScriptDocument,
  type NodeType,
} from '../src/types/workflow.ts'

function nodeDocument(type: NodeType, parameters: Record<string, unknown>): EditorScriptDocument {
  return {
    protocolVersion: 1,
    projectId: 'test',
    revision: 1,
    scriptId: 'script-test',
    scriptName: 'test',
    workflow: {
      settings: {
        windowScope: { enabled: false, matchPattern: '.*', excludePattern: '', executionMode: 'serial' },
        interactionMode: 'foreground',
        defaultNodeDelayMs: 0,
      },
      variables: {},
      nodes: [{
        id: 'node',
        type,
        data: { displayName: type, enabled: true, parameters },
      }],
      edges: [],
    },
    layout: {
      nodes: { node: { x: 10, y: 20 } },
      groups: [],
      viewport: null,
    },
  }
}

test('节点加载时合并默认参数且已有值优先', () => {
  for (const type of Object.keys(defaultParameters) as NodeType[]) {
    const defaults = defaultParameters[type]
    const overriddenName = Object.keys(defaults)[0]
    const existing = overriddenName
      ? { [overriddenName]: '已有值', customParameter: type }
      : { customParameter: type }
    const graph = fromDocument(nodeDocument(type, existing))
    const parameters = graph.nodes[0].data.parameters

    for (const [name, value] of Object.entries(defaults)) {
      assert.deepEqual(parameters[name], name === overriddenName ? '已有值' : value, `${type}.${name}`)
    }
    assert.equal(parameters.customParameter, type)
  }
})

test('节点目录不再包含节点级窗口作用域', () => {
  assert.equal((nodeTypes as readonly string[]).includes('windowScope'), false)
  assert.equal(Object.hasOwn(defaultParameters, 'windowScope'), false)
})

test('Desktop nullable dimensions are accepted and omitted from React Flow', () => {
  const doc = nodeDocument('wait', {})
  Object.assign(doc.layout.nodes.node, { width: null, height: null })
  assert.equal(isEditorScriptDocument(doc), true)
  assert.equal(fromDocument(doc).nodes[0].width, undefined)
  Object.assign(doc.layout.nodes.node, { width: '10' })
  assert.equal(isEditorScriptDocument(doc), false)
})

test('collapsed groups project edges without rewriting internal links or branch handles', () => {
  const doc = nodeDocument('colorCondition', {})
  const node = doc.workflow.nodes[0]
  doc.workflow.nodes.push({ ...node, id: 'second' }, { ...node, id: 'outside' })
  doc.layout.groups.push({
    id: 'g', name: 'group', collapsed: true, nodeIds: ['node', 'second'],
    position: { x: 0, y: 0 }, size: { width: 300, height: 200 },
  })
  doc.workflow.edges = [
    { id: 'internal', source: 'node', sourceHandle: 'true', target: 'second', targetHandle: 'input' },
    { id: 'external', source: 'node', sourceHandle: 'false', target: 'outside', targetHandle: 'input' },
  ]
  const { nodes, edges } = fromDocument(doc)
  const projected = displayEdges(nodes, edges)
  assert.equal(projected.length, 1)
  assert.equal(projected[0].source, 'g')
  assert.equal(projected[0].sourceHandle, 'output')
  nodes[0].position = { x: 70, y: 80 }
  const saved = toDocument(doc, nodes, edges)
  assert.deepEqual(saved.workflow.edges, doc.workflow.edges)
  assert.deepEqual(saved.layout.groups[0].position, nodes[0].position)
  saved.layout.groups[0].collapsed = false
  assert.equal(displayEdges(fromDocument(saved).nodes, edges).length, 2)
})
