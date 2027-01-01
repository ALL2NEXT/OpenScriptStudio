import { useCallback, useMemo, useState } from 'react'
import { createDefaultCanvasAppearance } from '../appearance/defaults'
import { normalizeCanvasAppearancePayload } from '../appearance/validation'
import type { CanvasAppearance } from '../appearance/types'

interface CanvasAppearanceState {
  appearance: CanvasAppearance
  imageUrl: string | null
}

export interface CanvasAppearanceController extends CanvasAppearanceState {
  updateAppearance: (payload: unknown) => void
}

export function useCanvasAppearance(): CanvasAppearanceController {
  const [state, setState] = useState<CanvasAppearanceState>(() => ({
    appearance: createDefaultCanvasAppearance(),
    imageUrl: null,
  }))

  const updateAppearance = useCallback((payload: unknown) => {
    setState(normalizeCanvasAppearancePayload(payload))
  }, [])

  return useMemo(() => ({ ...state, updateAppearance }), [state, updateAppearance])
}
