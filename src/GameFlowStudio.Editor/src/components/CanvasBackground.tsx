import { useEffect, useState, type CSSProperties } from 'react'
import type { CanvasAppearance } from '../appearance/types'

interface CanvasBackgroundProps {
  appearance: CanvasAppearance
  imageUrl: string | null
}

export function CanvasBackground({ appearance, imageUrl }: CanvasBackgroundProps) {
  const background = appearance.background
  const isImage = background.type === 'image'
  const [loadedUrl, setLoadedUrl] = useState<string | null>(null)
  const [failedUrl, setFailedUrl] = useState<string | null>(null)

  useEffect(() => {
    if (!isImage || !imageUrl) return
    let active = true
    const image = new Image()
    image.onload = () => {
      if (active) setLoadedUrl(imageUrl)
    }
    image.onerror = () => {
      if (active) setFailedUrl(imageUrl)
    }
    image.src = imageUrl
    return () => {
      active = false
      image.onload = null
      image.onerror = null
    }
  }, [imageUrl, isImage])

  const imageAvailable = isImage && imageUrl !== null && loadedUrl === imageUrl && failedUrl !== imageUrl
  const baseStyle: CSSProperties = background.type === 'gradient'
    ? {
        backgroundColor: background.color,
        backgroundImage: `linear-gradient(${background.gradient.angle}deg, ${background.gradient.startColor}, ${background.gradient.endColor})`,
      }
    : { backgroundColor: background.color }

  const imageStyle: CSSProperties | null = imageAvailable && imageUrl
    ? {
        backgroundImage: `url("${imageUrl}")`,
        backgroundPosition: 'center',
        backgroundRepeat: background.image.fit === 'tile' ? 'repeat' : 'no-repeat',
        backgroundSize: background.image.fit === 'cover'
          ? 'cover'
          : background.image.fit === 'contain'
            ? 'contain'
            : 'auto',
        opacity: background.image.opacity,
      }
    : null

  return (
    <div className="canvas-background-layer" style={baseStyle} aria-hidden="true" data-background-type={background.type}>
      {imageStyle && <div className="canvas-background-image" style={imageStyle} data-image-fallback={failedUrl === imageUrl ? 'true' : undefined} />}
    </div>
  )
}
