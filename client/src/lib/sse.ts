/**
 * Minimal SSE reader over fetch.
 *
 * The browser's EventSource can only issue GET requests, but the assessment contract
 * (spec 10.2) is a POST carrying the system prompt in the body, so the frames are parsed
 * by hand here rather than changing the contract to fit the built-in API.
 */
export interface SseHandlers {
  onEvent: (event: string, data: unknown) => void
  onClose?: () => void
}

export async function streamAssessment(
  systemPrompt: string,
  handlers: SseHandlers,
  signal: AbortSignal,
): Promise<void> {
  const response = await fetch('/api/assess', {
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify({ systemPrompt }),
    signal,
  })

  if (!response.ok) {
    const message = await response
      .json()
      .then((payload: { error?: string }) => payload.error)
      .catch(() => undefined)

    throw new Error(message ?? `The server responded with ${response.status}.`)
  }

  if (!response.body) {
    throw new Error('This browser gave us no readable stream to follow.')
  }

  const reader = response.body.getReader()
  const decoder = new TextDecoder()
  let buffer = ''

  try {
    for (;;) {
      const { done, value } = await reader.read()

      if (done) {
        break
      }

      buffer += decoder.decode(value, { stream: true })

      // Frames are separated by a blank line; anything after the last one is a partial
      // frame that has to wait for the next chunk.
      let separator = buffer.indexOf('\n\n')

      while (separator !== -1) {
        const frame = buffer.slice(0, separator)
        buffer = buffer.slice(separator + 2)
        dispatch(frame, handlers)
        separator = buffer.indexOf('\n\n')
      }
    }
  } finally {
    reader.releaseLock()
    handlers.onClose?.()
  }
}

function dispatch(frame: string, handlers: SseHandlers): void {
  let eventName = 'message'
  const dataLines: string[] = []

  for (const line of frame.split('\n')) {
    if (line.startsWith('event:')) {
      eventName = line.slice(6).trim()
    } else if (line.startsWith('data:')) {
      dataLines.push(line.slice(5).trim())
    }
  }

  if (dataLines.length === 0) {
    return
  }

  try {
    handlers.onEvent(eventName, JSON.parse(dataLines.join('\n')))
  } catch {
    // A frame we cannot parse is worth skipping, not worth killing the stream over.
  }
}
