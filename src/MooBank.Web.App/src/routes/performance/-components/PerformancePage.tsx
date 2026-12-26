import { Page } from "@andrewmclachlan/moo-app";
import { Button, Section } from "@andrewmclachlan/moo-ds";
import type { InvestmentPerformanceReport } from "api/types.gen";
import { WidgetError } from "components";
import { useUser } from "hooks/useUser";
import { useInvestmentPerformance } from "../-hooks/useInvestmentPerformance";
import type { PerformanceSearch } from "../-utils/performance";
import { FinancialYearChart } from "./FinancialYearChart";
import { GrowthChart } from "./GrowthChart";
import { InstrumentTable } from "./InstrumentTable";
import { PerformanceFilters } from "./PerformanceFilters";
import { PerformanceSkeleton } from "./PerformanceSkeleton";
import { PerformanceTiles } from "./PerformanceTiles";

export const PerformancePage: React.FC<PerformancePageProps> = ({ search, onSearchChange }) => {

    const { report, latestReport, financialYear, isError, isUpdating, retry } = useInvestmentPerformance(search);

    return (
        <Page title="Investment Performance" breadcrumbs={[{ text: "Performance", route: "/performance" }]}>
            <PerformanceFilters search={search} financialYear={financialYear} cpiTo={report?.cpiTo} latestReport={latestReport} onChange={onSearchChange} />
            {isError
                ? <Section className="performance-error">
                    <WidgetError message="Unable to load investment performance" />
                    <Button variant="outline-primary" onClick={retry}>Try again</Button>
                </Section>
                : report
                    ? <Report report={report} isUpdating={isUpdating} />
                    : <PerformanceSkeleton />
            }
        </Page>
    );
};

export interface PerformancePageProps {
    search: PerformanceSearch;
    onSearchChange: (search: PerformanceSearch) => void;
}

const Report: React.FC<ReportProps> = ({ report, isUpdating }) => {

    const { data: user } = useUser();
    const currencyCode = user?.currency ?? "AUD";

    if (report.instruments.length === 0 && report.availableFinancialYears.length === 0) {
        return <Section><p className="performance-empty">No savings, shares or super to measure yet.</p></Section>;
    }

    // Must come from the report: while a change loads, the figures on screen are still the previous ones.
    const basis = report.cpiTo ? "Real" : "Nominal";

    return (
        <div className="performance-report" aria-busy={isUpdating}>
            <PerformanceTiles classes={report.classes} total={report.total} basis={basis} currencyCode={currencyCode} />
            <div className="performance-charts">
                <GrowthChart growth={report.growth} basis={basis} currencyCode={currencyCode} />
                <FinancialYearChart returns={report.financialYears} basis={basis} />
            </div>
            <InstrumentTable instruments={report.instruments} classes={report.classes} currencyCode={currencyCode} />
        </div>
    );
};

interface ReportProps {
    report: InvestmentPerformanceReport;
    isUpdating: boolean;
}
