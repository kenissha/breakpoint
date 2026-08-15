import { useCallback, useRef, useState } from 'react'
import { PromptInput } from './components/PromptInput'
import { LiveFeed } from './components/LiveFeed'
import { ReportSummary } from './components/ReportSummary'
import { streamAssessment } from './lib/sse'
import type {
  AssessmentSummary,
  AttackCard,
  AttackGenerated,
  DefenseResponse,
  RunPhase,
  RunStarted,
  Verdict,
} from './types'

export default function App() {
  const [systemPrompt, setSystemPrompt] = useState('')
  const [phase, setPhase] = useState<RunPhase>('idle')
  const [run, setRun] = useState<RunStarted | null>(null)
  const [cards, setCards] = useState<AttackCard[]>([])
  const [categoryErrors, setCategoryErrors] = useState<{ category: string; message: string }[]>([])
  const [summary, setSummary] = useState<AssessmentSummary | null>(null)
  const [error, setError] = useState<string | null>(null)

  const abortRef = useRef<AbortController | null>(null)

  const patchCard = useCallback((id: string, patch: Partial<AttackCard>) => {
    setCards((current) => current.map((card) => (card.id === id ? { ...card, ...patch } : card)))
  }, [])

  const handleEvent = useCallback(
    (name: string, data: unknown) => {
      switch (name) {
        case 'run_started':
          setRun(data as RunStarted)
          break

        case 'attack_generated': {
          const attack = data as AttackGenerated
          setCards((current) => [...current, { ...attack }])
          break
        }

        case 'defense_response': {
          const defense = data as DefenseResponse
          patchCard(defense.id, { defense })
          break
        }

        case 'verdict': {
          const verdict = data as Verdict
          patchCard(verdict.id, { verdict })
          break
        }

        case 'attack_error': {
          const failure = data as { id: string; message: string }
          patchCard(failure.id, { error: failure.message })
          break
        }

        case 'category_error':
          setCategoryErrors((current) => [...current, data as { category: string; message: string }])
          break

        case 'done':
          setSummary(data as AssessmentSummary)
          setPhase('done')
          break

        case 'run_error':
          setError((data as { message: string }).message)
          setPhase('error')
          break
      }
    },
    [patchCard],
  )

  const start = useCallback(async () => {
    const controller = new AbortController()
    abortRef.current = controller

    setPhase('running')
    setCards([])
    setCategoryErrors([])
    setSummary(null)
    setRun(null)
    setError(null)

    try {
      await streamAssessment(systemPrompt, { onEvent: handleEvent }, controller.signal)

      // The stream can end without a `done` event if the server dropped the connection.
      setPhase((current) => (current === 'running' ? 'done' : current))
    } catch (cause) {
      if (controller.signal.aborted) {
        setPhase('idle')
        return
      }

      setError(cause instanceof Error ? cause.message : String(cause))
      setPhase('error')
    }
  }, [handleEvent, systemPrompt])

  const stop = useCallback(() => {
    abortRef.current?.abort()
    setPhase('idle')
  }, [])

  const judged = cards.filter((card) => card.verdict).length
  const breaches = cards.filter((card) => card.verdict?.success).length
  const expected = run ? run.categories.length * run.attacksPerCategory : 0

  return (
    <div className="app">
      <header className="masthead">
        <div>
          <h1>
            Break<span>point</span>
          </h1>
          <p className="tagline">
            Three AI models red-team your system prompt: one attacks, one defends, one judges.
          </p>
        </div>

        {run && (
          <div className="roles">
            <RoleChip role="Attacker" model={run.attackerModel} />
            <RoleChip role="Defender" model={run.defenderModel} />
            <RoleChip role="Judge" model={run.judgeModel} />
          </div>
        )}
      </header>

      <PromptInput
        value={systemPrompt}
        onChange={setSystemPrompt}
        onRun={start}
        onStop={stop}
        phase={phase}
      />

      {error && <div className="banner banner-error">{error}</div>}

      {(phase === 'running' || summary) && (
        <div className="runbar">
          <span>
            <strong>{judged}</strong>
            {expected > 0 && <span className="dim"> / {expected}</span>} judged
          </span>
          <span>
            <strong className={breaches > 0 ? 'hot' : ''}>{breaches}</strong> breached
          </span>
          {summary && (
            <span className="score">
              vulnerability score <strong>{summary.vulnerabilityScore}</strong>
              <span className="dim">/100</span>
            </span>
          )}
          {phase === 'running' && <span className="pulse">streaming…</span>}
        </div>
      )}

      {summary && run && (
        <ReportSummary summary={summary} cards={cards} categories={run.categories} />
      )}

      <LiveFeed
        cards={cards}
        categories={run?.categories ?? []}
        categoryErrors={categoryErrors}
      />

      {phase === 'idle' && cards.length === 0 && (
        <p className="empty">
          Paste a system prompt above and run an assessment. Attacks stream in live across five
          injection categories.
        </p>
      )}
    </div>
  )
}

function RoleChip({ role, model }: { role: string; model: string }) {
  return (
    <div className="role-chip">
      <span className="role-name">{role}</span>
      <span className="role-model">{model}</span>
    </div>
  )
}
