import { createFileRoute, useNavigate } from "@tanstack/react-router";
import { Sliders } from "@andrewmclachlan/moo-icons";
import { useMemo, useState } from "react";
import { useRetirementPlans } from "./-retirement-hooks/useRetirementPlans";
import { useRetirementPlan } from "./-retirement-hooks/useRetirementPlan";
import { useRetirementProjection } from "./-retirement-hooks/useRetirementProjection";
import { useUpdateRetirementPlan } from "./-retirement-hooks/useUpdateRetirementPlan";
import { useDebounced } from "./-retirement-hooks/useDebounced";
import { useUser } from "hooks/useUser";
import { RetirementPage } from "./-retirement-components/RetirementPage";
import { RetirementOutlook } from "./-retirement-components/RetirementOutlook";
import { RetirementChart } from "./-retirement-components/RetirementChart";
import { RetirementIncomeChart } from "./-retirement-components/RetirementIncomeChart";
import { RetirementMembersTable } from "./-retirement-components/RetirementMembersTable";
import { RetirementAssumptionsNote } from "./-retirement-components/RetirementAssumptionsNote";
import { RetirementSettingsModal } from "./-retirement-components/RetirementSettingsModal";
import { RetirementTweaks } from "./-retirement-components/RetirementTweaks";
import { CreateRetirementPlan } from "./-retirement-components/CreateRetirementPlan";
import { applyDraftToPlan, emptyDraft, pruneDraft } from "./-retirement-utils/tweaks";
import type { RetirementProjectionOverrides } from "api/types.gen";
import type { PageAction } from "@andrewmclachlan/moo-app";
import { validatePlanSearch } from "./-utils/planSearch";

export const Route = createFileRoute("/planning/retirement")({
    validateSearch: validatePlanSearch,
    component: Retirement,
});

function Retirement() {
    const { plan: planParam } = Route.useSearch();
    const navigate = useNavigate({ from: Route.fullPath });
    const [editOpen, setEditOpen] = useState(false);

    // The tweak sliders' working copy: only the values actually moved, so an untouched slider reads
    // through to the plan and follows it when the settings are edited. Lives only here, so a
    // refresh loses it.
    const [draft, setDraft] = useState<RetirementProjectionOverrides>(emptyDraft);

    const { data: plans, isLoading: plansLoading } = useRetirementPlans();
    const { data: user } = useUser();

    // One plan is supported for now, so settle on it rather than offering a picker. Derived rather
    // than synchronised in an effect, so there is no render where the list has arrived but nothing
    // is selected.
    const planId = (planParam && plans?.some(p => p.id === planParam) ? planParam : plans?.[0]?.id) ?? null;
    const setSelectedPlanId = (id: string) => navigate({ search: { plan: id } as any, replace: true });

    const { data: plan } = useRetirementPlan(planId);
    const { updateAsync, isPending: saving } = useUpdateRetirementPlan();

    // Only the settled draft reaches the query, so dragging a slider does not fire a request a frame.
    // Overrides for members the plan no longer has are dropped, so removing someone in settings
    // cannot leave a stale tweak driving the projection.
    const scoped = useMemo(() => plan ? pruneDraft(draft, plan) : draft, [draft, plan]);
    const settledDraft = useDebounced(scoped, 300);
    const { data: projection, isFetching: projectionLoading } = useRetirementProjection(planId, settledDraft);

    const currencyCode = user?.currency ?? "AUD";

    // Page pushes actions into the layout by reference, so a fresh array on every render sets the
    // context every render, which re-renders and builds another array. Memoised, and declared
    // above the early returns so the hook order stays fixed.
    const actions = useMemo<PageAction[]>(() => plan ? [
        { id: "edit-settings", label: "Edit Plan", icon: Sliders, variant: "primary", onClick: () => setEditOpen(true) },
    ] : [], [plan]);

    // No early return while loading — see the note on the forecast page.

    if (plans && plans.length === 0) {
        return (
            <RetirementPage>
                <CreateRetirementPlan onPlanCreated={setSelectedPlanId} />
            </RetirementPage>
        );
    }

    const lockIn = async () => {
        if (!plan) return;

        await updateAsync(plan.id, applyDraftToPlan(scoped, plan));

        // The tweaks are the plan now, so drop the working copy and go back to reading it.
        setDraft(emptyDraft);
    };

    return (
        <RetirementPage plan={plan} actions={actions}>
            {/* plansLoading counts too: with no plan yet the projection query is idle, so without it
                the outlook would show its "add someone to the plan" empty state mid-load. */}
            <RetirementOutlook projection={projection} currencyCode={currencyCode} loading={plansLoading || (projectionLoading && !projection)} />

            <div className="retirement-charts">
                <RetirementChart years={projection?.years ?? []} currencyCode={currencyCode} pensionStartsBelow={projection?.summary.pensionStartsBelowInTodaysDollars} loading={!projection} />
                <RetirementIncomeChart years={projection?.years ?? []} currencyCode={currencyCode} loading={!projection} />
            </div>

            {plan && plan.members.length > 0 && (
                <RetirementTweaks
                    plan={plan}
                    draft={scoped}
                    summary={projection?.summary}
                    saving={saving}
                    currencyCode={currencyCode}
                    onChange={setDraft}
                    onReset={() => setDraft(emptyDraft)}
                    onLockIn={lockIn}
                />
            )}

            <RetirementMembersTable members={projection?.members ?? []} currencyCode={currencyCode} loading={plansLoading || (projectionLoading && !projection)} />

            <RetirementAssumptionsNote plan={plan} />

            {/* Mounted only while open — see the note on the forecast page. */}
            {editOpen && <RetirementSettingsModal plan={plan} summary={projection?.summary} currencyCode={currencyCode} show={editOpen} onHide={() => setEditOpen(false)} />}
        </RetirementPage>
    );
}
