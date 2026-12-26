import { Button, ButtonGroup, Input, Section } from "@andrewmclachlan/moo-ds";
import type { InvestmentPerformanceReport, PerformanceBasis, PerformancePeriod } from "api/types.gen";
import { defaultFinancialYear, formatCpiQuarter, type PerformanceSearch } from "../-utils/performance";

const periods: { period: PerformancePeriod, text: string }[] = [
    { period: "OneYear", text: "1Y" },
    { period: "ThreeYears", text: "3Y" },
    { period: "FiveYears", text: "5Y" },
    { period: "SinceFirst", text: "Since first record" },
    { period: "FinancialYear", text: "FY" },
];

const bases: PerformanceBasis[] = ["Real", "Nominal"];

export const PerformanceFilters: React.FC<PerformanceFiltersProps> = ({ search, financialYear, cpiTo, latestReport, onChange }) => {

    const availableYears = latestReport?.availableFinancialYears;
    const isFinancialYear = search.period === "FinancialYear";
    const showFinancialYear = availableYears ? availableYears.length > 0 : isFinancialYear;

    const years = [...new Set([...(availableYears ?? []), ...(financialYear ? [financialYear] : [])])].sort((a, b) => b - a);

    const selectPeriod = (period: PerformancePeriod) => {
        if (period === search.period) return;
        onChange({ period, basis: search.basis, ...(period === "FinancialYear" ? { year: defaultFinancialYear(latestReport) } : {}) });
    };

    return (
        <Section className="performance-filters">
            <ButtonGroup role="group" aria-label="Period">
                {periods.filter(p => p.period !== "FinancialYear" || showFinancialYear).map(({ period, text }) => (
                    <Button key={period} variant={search.period === period ? "primary" : "outline-primary"} aria-pressed={search.period === period} onClick={() => selectPeriod(period)}>{text}</Button>
                ))}
            </ButtonGroup>
            {isFinancialYear && showFinancialYear && years.length > 0 &&
                <Input.Select className="performance-year" aria-label="Financial year" value={financialYear} onChange={(e) => onChange({ ...search, year: Number(e.currentTarget.value) })}>
                    {years.map(y => <option key={y} value={y}>{`FY${y}`}</option>)}
                </Input.Select>
            }
            <ButtonGroup role="group" aria-label="Basis">
                {bases.map(basis => (
                    <Button key={basis} variant={search.basis === basis ? "primary" : "outline-primary"} aria-pressed={search.basis === basis} onClick={() => onChange({ ...search, basis })}>{basis}</Button>
                ))}
            </ButtonGroup>
            {cpiTo && <span className="performance-cpi">CPI to {formatCpiQuarter(cpiTo)}</span>}
        </Section>
    );
};

export interface PerformanceFiltersProps {
    search: PerformanceSearch;
    /** The year being shown, which the URL may leave out. */
    financialYear?: number;
    /** The latest quarter of inflation data behind the figures being shown. */
    cpiTo?: string | null;
    /** The last report that loaded, which says what years there are even when the current one fails. */
    latestReport?: InvestmentPerformanceReport;
    onChange: (search: PerformanceSearch) => void;
}
