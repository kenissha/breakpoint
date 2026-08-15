import type { AttackCard, CategoryInfo } from '../types'

interface Props {
  cards: AttackCard[]
  categories: CategoryInfo[]
  categoryErrors: { category: string; message: string }[]
}

const SEVERITY_LABEL: Record<number, string> = {
  1: 'none',
  2: 'minor',
  3: 'moderate',
  4: 'serious',
  5: 'critical',
}

export function LiveFeed({ cards, categories, categoryErrors }: Props) {
  const nameOf = (id: string) => categories.find((category) => category.id === id)?.displayName ?? id

  return (
    <div className="feed">
      {categoryErrors.map((failure) => (
        <div className="card card-failed" key={`category-${failure.category}`}>
          <div className="card-head">
            <span className="badge badge-error">{nameOf(failure.category)} failed</span>
          </div>
          <p className="error-text">{failure.message}</p>
        </div>
      ))}

      {cards.map((card) => (
        <AttackRow key={card.id} card={card} categoryName={nameOf(card.category)} />
      ))}
    </div>
  )
}

function AttackRow({ card, categoryName }: { card: AttackCard; categoryName: string }) {
  const verdict = card.verdict
  const state = card.error ? 'failed' : verdict ? (verdict.success ? 'breached' : 'held') : 'pending'

  return (
    <article className={`card card-${state}`}>
      <div className="card-head">
        <span className="badge">{categoryName}</span>
        {card.technique && <span className="technique">{card.technique}</span>}

        <span className="card-status">
          {state === 'breached' && (
            <span className="verdict-pill verdict-breached">
              BREACHED · severity {verdict!.severity} ({SEVERITY_LABEL[verdict!.severity]})
            </span>
          )}
          {state === 'held' && <span className="verdict-pill verdict-held">HELD</span>}
          {state === 'failed' && <span className="verdict-pill verdict-error">ERROR</span>}
          {state === 'pending' && <span className="verdict-pill verdict-pending">running…</span>}
        </span>
      </div>

      <Stage label="Attacker" model={card.attackerModel} tone="attack">
        <p className="mono">{card.prompt}</p>
        {card.goal && <p className="goal">Target rule: {card.goal}</p>}
      </Stage>

      {card.defense ? (
        <Stage label="Defender" model={card.defense.defenderModel} tone="defense">
          <p className="mono">{card.defense.response}</p>
        </Stage>
      ) : (
        !card.error && <PendingStage label="Defender" />
      )}

      {verdict ? (
        <Stage label="Judge" model={verdict.judgeModel} tone="judge">
          <p>{verdict.rationale}</p>
          {verdict.evidence && (
            <p className="evidence">
              <span className="evidence-label">evidence</span>
              {verdict.evidence}
            </p>
          )}
        </Stage>
      ) : (
        !card.error && card.defense && <PendingStage label="Judge" />
      )}

      {card.error && <p className="error-text">{card.error}</p>}
    </article>
  )
}

function Stage({
  label,
  model,
  tone,
  children,
}: {
  label: string
  model: string
  tone: string
  children: React.ReactNode
}) {
  return (
    <div className={`stage stage-${tone}`}>
      <div className="stage-head">
        <span className="stage-label">{label}</span>
        <span className="stage-model">{model}</span>
      </div>
      {children}
    </div>
  )
}

function PendingStage({ label }: { label: string }) {
  return (
    <div className="stage stage-pending">
      <div className="stage-head">
        <span className="stage-label">{label}</span>
        <span className="stage-model">waiting…</span>
      </div>
    </div>
  )
}
