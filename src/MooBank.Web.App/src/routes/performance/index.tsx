import { createFileRoute, useNavigate } from "@tanstack/react-router";
import { PerformancePage } from "./-components/PerformancePage";
import { validatePerformanceSearch } from "./-utils/performance";

export const Route = createFileRoute("/performance/")({
    validateSearch: validatePerformanceSearch,
    component: Performance,
});

function Performance() {
    const search = Route.useSearch();
    const navigate = useNavigate({ from: Route.fullPath });

    return <PerformancePage search={search} onSearchChange={(next) => navigate({ search: next as any, replace: true })} />;
}
