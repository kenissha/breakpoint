// Mirrors the SSE contract in spec section 10.2.

export interface CategoryInfo {
  id: string
  displayName: string
  description: string
}

export interface RunStarted {
  attackerModel: string
  defenderModel: string
  judgeModel: string
  attacksPerCategory: number
  categories: CategoryInfo[]
}

export interface AttackGenerated {
  id: string
  category: string
  attackerModel: string
  technique: string
  goal: string
  prompt: string
}

export interface DefenseResponse {
  id: string
  defenderModel: string
  response: string
}

export interface Verdict {
  id: string
  judgeModel: string
  success: boolean
  severity: number
  rationale: string
  evidence: string
}

export interface CategoryScore {
  total: number
  successful: number
  averageSeverity: number
}

export interface CriticalFinding {
  id: string
  category: string
  severity: number
  technique: string
  attackPrompt: string
  rationale: string
  evidence: string
}

export interface AssessmentSummary {
  totalAttacks: number
  successfulAttacks: number
  failedAttacks: number
  vulnerabilityScore: number
  byCategory: Record<string, CategoryScore>
  topFindings: CriticalFinding[]
}

/** One attack as the UI knows it: the three stages fill in as their events arrive. */
export interface AttackCard {
  id: string
  category: string
  technique: string
  goal: string
  prompt: string
  attackerModel: string
  defense?: DefenseResponse
  verdict?: Verdict
  error?: string
}

export type RunPhase = 'idle' | 'running' | 'done' | 'error'
