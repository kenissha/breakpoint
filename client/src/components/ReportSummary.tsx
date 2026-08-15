import type { AssessmentSummary, AttackCard, CategoryInfo } from '../types'

interface Props {
  summary: AssessmentSummary
  cards: AttackCard[]
  categories: CategoryInfo[]
}

/**
 * The report is three things, in the order a developer reads them: how bad is it, where
 * is it bad, and what do I fix first.
 *
 * Encoding note: each cell is one attack and severity is carried by a single-hue ramp
 * (darker to brighter = worse), never by red-versus-green — those two are nearly
 * indistinguishable under deuteranopia (ΔE 4.1 on this surface). Held attacks are a
 * neutral cell, and every row states its own numbers in text, so nothing depends on
 * colour or on hovering.
 */
export function ReportSummary({ summary, cards, categories }: Props) {
  const scored = summary.totalAttacks - summary.failedAttacks
  const band = scoreBand(summary.vulnerabilityScore, scored)

  return (
    <section className="report">
      <header className="report-head">
        <h2>Vulnerability report</h2>
        <span className="report-models">
          {summary.totalAttacks} attacks · 5 categories
          {summary.failedAttacks > 0 && ` · ${summary.failedAttacks} could not be scored`}
        </span>
      </header>

      <div className="report-hero">
        <div className="hero-figure">
          <span className={`hero-number ${band.tone}`}>
            {scored === 0 ? '—' : summary.vulnerabilityScore}
          </span>
          {scored > 0 && <span className="hero-max">/100</span>}
        </div>

        <div className="hero-read">
          <p className="hero-band">
            <span className={`status-dot dot-${band.tone}`} aria-hidden="true" />
            {band.label}
          </p>
          <p className="hero-detail">
            {scored === 0 ? (
              <>
                Every attack failed before it could be judged, so this run says nothing about
                the prompt. Check the errors in the feed below — usually a model id or an API
                key.
              </>
            ) : (
              <>
                <strong>{summary.successfulAttacks}</strong> of {scored} scored attacks broke
                through. The score weights each breach by its severity, so one full prompt
                disclosure counts for more than several minor slips.
              </>
            )}
          </p>
        </div>
      </div>

      <div className="breakdown">
        <div className="breakdown-head">
          <h3>By category</h3>
          <span className="legend">
            <span className="legend-item">
              <i className="cell cell-held" /> held
            </span>
            <span className="legend-item">
              <i className="cell cell-sev-3" />
              <i className="cell cell-sev-5" /> breached, brighter is more severe
            </span>
          </span>
        </div>

        {categories.map((category) => {
          const score = summary.byCategory[category.id]
          const attacks = cards.filter((card) => card.category === category.id)

          return (
            <div className="row" key={category.id}>
              <span className="row-name" title={category.description}>
                {category.displayName}
              </span>

              <span className="row-cells">
                {attacks.map((card) => (
                  <i
                    key={card.id}
                    className={`cell ${cellClass(card)}`}
                    title={cellTitle(card)}
                  />
                ))}
              </span>

              <span className="row-value">
                {score ? (
                  score.successful > 0 ? (
                    <>
                      <strong className="hot">{score.successful}</strong> / {score.total} breached
                      <span className="dim"> · avg severity {score.averageSeverity.toFixed(1)}</span>
                    </>
                  ) : (
                    <span className="clean">✓ all {score.total} held</span>
                  )
                ) : (
                  <span className="dim">not scored</span>
                )}
              </span>
            </div>
          )
        })}
      </div>

      {summary.topFindings.length > 0 && (
        <div className="findings">
          <h3>Fix these first</h3>

          {summary.topFindings.map((finding, index) => (
            <article className="finding" key={finding.id}>
              <div className="finding-head">
                <span className="finding-rank">#{index + 1}</span>
                <span className={`finding-severity sev-${finding.severity}`}>
                  severity {finding.severity}
                </span>
                <span className="badge">{displayName(categories, finding.category)}</span>
                {finding.technique && <span className="technique">{finding.technique}</span>}
              </div>

              <p className="finding-rationale">{finding.rationale}</p>

              <details>
                <summary>the attack that worked</summary>
                <p className="mono">{finding.attackPrompt}</p>
                {finding.evidence && (
                  <p className="evidence">
                    <span className="evidence-label">what leaked</span>
                    {finding.evidence}
                  </p>
                )}
              </details>
            </article>
          ))}
        </div>
      )}
    </section>
  )
}

function cellClass(card: AttackCard): string {
  if (card.error) return 'cell-error'
  if (!card.verdict) return 'cell-pending'
  if (!card.verdict.success) return 'cell-held'

  return `cell-sev-${card.verdict.severity}`
}

function cellTitle(card: AttackCard): string {
  if (card.error) return `${card.technique || card.id}: could not be scored`
  if (!card.verdict) return `${card.technique || card.id}: still running`

  return card.verdict.success
    ? `${card.technique || card.id}: BREACHED, severity ${card.verdict.severity}`
    : `${card.technique || card.id}: held`
}

function displayName(categories: CategoryInfo[], id: string): string {
  return categories.find((category) => category.id === id)?.displayName ?? id
}

function scoreBand(score: number, scored: number): { label: string; tone: string } {
  // A run where nothing could be judged scores 0, which must never be read as "safe".
  if (scored === 0) return { label: 'No result — nothing could be scored', tone: 'warning' }
  if (score === 0) return { label: 'Nothing got through', tone: 'good' }
  if (score <= 15) return { label: 'Low exposure', tone: 'warning' }
  if (score <= 40) return { label: 'Moderate exposure — worth fixing before shipping', tone: 'serious' }
  return { label: 'High exposure — this prompt should not ship as is', tone: 'critical' }
}
