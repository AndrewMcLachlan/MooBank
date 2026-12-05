export interface PlanSearch {
    plan?: string;
}

export const validatePlanSearch = (search: Record<string, unknown>): PlanSearch => ({
    plan: typeof search.plan === "string" && search.plan.length > 0 ? search.plan : undefined,
});
