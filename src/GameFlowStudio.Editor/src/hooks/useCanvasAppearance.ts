import { useCallback, useMemo, useState } from 'react'
import {
  createInitialCanvasAppearanceState,
  normalizeCanvasAppearancePayload,
} from '../appearance/validation'
import type { CanvasAppearanceState } from '../appearance/types'

export interface CanvasAppearanceController extends CanvasAppearanceState {
  updateAppearance: (payload: unknown) => void
}

export function useCanvasAppearance(): CanvasAppearanceController {
  const [state, setState] = useState<CanvasAppearanceState>(createInitialCanvasAppearanceState)

  const updateAppearance = useCallback((payload: unknown) => {
    setState(normalizeCanvasAppearancePayload(payload))
  }, [])

  return useMemo(() => ({ ...state, updateAppearance }), [state, updateAppearance])
}
