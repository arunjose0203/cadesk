// What the button on a plan card does (Sprint 78.1). The firm's own plan can always be paid for again,
// so a subscription can be renewed before or after it ends.
export type PlanAction = 'pay' | 'renew' | 'downgrade'

const RANK: Record<string, number> = { STARTER: 1, GROWTH: 2, ENTERPRISE: 3 }

export function planAction(
  cardTier: string,
  status: { planTier: string; status: string; isTrialActive: boolean } | null,
): PlanAction {
  if (!status || status.isTrialActive || status.status.toLowerCase() !== 'active') return 'pay'
  const current = RANK[status.planTier.toUpperCase()] ?? 0
  const card = RANK[cardTier.toUpperCase()] ?? 0
  if (current > 0 && card === current) return 'renew'
  return card > 0 && card < current ? 'downgrade' : 'pay'
}
