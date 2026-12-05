import { createFileRoute, useNavigate } from "@tanstack/react-router";
import { Sliders } from "@andrewmclachlan/moo-icons";
import { useMemo, useState } from "react";
import { useForecastPlans } from "./-hooks/useForecastPlans";
import { useForecastPlan } from "./-hooks/useForecastPlan";
import { useForecastResult } from "./-hooks/useForecastResult";
import { useAccounts } from "hooks/useAccounts";
import { useUser } from "hooks/useUser";
import { ForecastPage } from "./-components/ForecastPage";
import { ForecastOutlook } from "./-components/ForecastOutlook";
import { ForecastIncomeExpenseCharts } from "./-components/ForecastIncomeExpenseCharts";
import { PlannedItemsTable } from "./-components/PlannedItemsTable";
import { ForecastSettingsModal } from "./-components/ForecastSettingsModal";
import { CreateForecastPlan } from "./-components/CreateForecastPlan";
import type { PageAction } from "@andrewmclachlan/moo-app";
import { validatePlanSearch } from "./-utils/planSearch";

export const Route = createFileRoute("/planning/forecast")({
    validateSearch: validatePlanSearch,
    component: Forecast,
});

function Forecast() {
    const { plan: planParam } = Route.useSearch();
    const navigate = useNavigate({ from: Route.fullPath });
    const [editOpen, setEditOpen] = useState(false);

    const { data: plans, isLoading: plansLoading } = useForecastPlans();
    const { data: accounts, isLoading: accountsLoading } = useAccounts();
    const { data: user } = useUser();

    const planId = (planParam && plans?.some(p => p.id === planParam) ? planParam : plans?.[0]?.id) ?? null;
    const setPlanId = (id: string) => navigate({ search: { plan: id } as any, replace: true });

    const { data: plan } = useForecastPlan(planId);
    const { data: result, isFetching: resultLoading } = useForecastResult(planId);

    // The forecast is denominated in the plan's currency, falling back to the user's preferred currency.
    const currencyCode = plan?.currencyCode ?? user?.currency ?? "AUD";

    // Page pushes actions into the layout by reference, so a fresh array on every render sets the
    // context every render, which re-renders and builds another array. Memoised, and declared
    // above the early returns so the hook order stays fixed.
    const actions = useMemo<PageAction[]>(() => plan ? [
        { id: "edit-settings", label: "Edit Settings", icon: Sliders, variant: "primary", onClick: () => setEditOpen(true) },
    ] : [], [plan]);

    // No early return while loading: the page below renders its own placeholders in place, so the
    // layout holds its shape instead of blanking to a spinner and jumping in all at once.

    // No plan exists - show account selection screen
    if (plans && plans.length === 0 && accounts) {
        return (
            <ForecastPage>
                <CreateForecastPlan accounts={accounts} onPlanCreated={setPlanId} />
            </ForecastPage>
        );
    }

    return (
        <ForecastPage plan={plan} actions={actions}>
            <ForecastOutlook plan={plan} summary={result?.summary} months={result?.months ?? []} currencyCode={currencyCode} loading={resultLoading} />

            {/* Keyed off the absence of a result rather than isFetching, so a refetch keeps the
                drawn charts on screen instead of flicking back to placeholders. */}
            <ForecastIncomeExpenseCharts months={result?.months ?? []} currencyCode={currencyCode} loading={!result} />

            <PlannedItemsTable plan={plan} currencyCode={currencyCode} progress={result?.plannedItems} />

            {/* Mounted only while open. A closed modal still runs its hooks, which put a second
                subscription on the accounts query; with two subscribers and a failing request the
                two components' re-renders feed each other and the query refetches without end. */}
            {editOpen && <ForecastSettingsModal plan={plan} show={editOpen} onHide={() => setEditOpen(false)} />}
        </ForecastPage>
    );
}
