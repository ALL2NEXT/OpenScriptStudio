import assert from 'node:assert/strict'
import test from 'node:test'
import {
  defaultParameters,
  fromDocument,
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
