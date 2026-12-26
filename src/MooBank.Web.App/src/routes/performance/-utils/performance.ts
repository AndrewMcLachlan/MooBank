import type { ChartData, ChartOptions } from "chart.js";
import type { FinancialYearReturn, GrowthSeries, InstrumentPerformance, InvestmentClass, InvestmentPerformanceReport, PerformanceBasis, PerformancePeriod } from "api/types.gen";
import type { InvestmentClassColours } from "utils/chartColours";
import { formatCurrency } from "utils/currency";
import { formatMonthRange, monthsBetween } from "utils/dateFns";

export const noFigure = "-";

export const investmentClasses: InvestmentClass[] = ["Cash", "Shares", "Super"];

const periods: PerformancePeriod[] = ["OneYear", "ThreeYears", "FiveYears", "SinceFirst", "FinancialYear"];
const bases: PerformanceBasis[] = ["Real", "Nominal"];

export interface PerformanceSearch {
    period: PerformancePeriod;
    basis: PerformanceBasis;
    /** The year the financial year ends in. Only for the FinancialYear period. */
    year?: number;
}

const isYear = (value: unknown): value is number => Number.isInteger(value) && Number(value) > 1 && Number(value) <= 9999;

export const validatePerformanceSearch = (search: Record<string, unknown>): PerformanceSearch => {
    const period = periods.find(p => p === search.period) ?? "FiveYears";
    const basis = bases.find(b => b === search.basis) ?? "Real";

    return { period, basis, ...(period === "FinancialYear" && isYear(search.year) ? { year: search.year } : {}) };
};

const financialYearOf = (date: string) => Number(date.slice(0, 4)) + (Number(date.slice(5, 7)) > 6 ? 1 : 0);

/** The financial year the total ends in, so that every class has figures for it, or the latest available if there is no such year. */
export const defaultFinancialYear = (report?: InvestmentPerformanceReport) => {
    const years = report?.availableFinancialYears ?? [];
    const year = report?.total.end ? financialYearOf(report.total.end) : undefined;

    if (years.includes(year)) return year;
    return years.length > 0 ? Math.max(...years) : undefined;
};

const toPercentage = (fraction: number) => Math.round(fraction * 1000) / 10;

/** Whether a return is still negative once rounded for display. */
export const isNegativeReturn = (value: number) => toPercentage(value) < 0;

/** A fraction as a signed percentage, such as "+5.1%". */
export const formatReturn = (value?: number | null) => {
    if (value == null) return noFigure;

    const percentage = toPercentage(value);
    const sign = percentage > 0 ? "+" : percentage < 0 ? "-" : "";

    return `${sign}${Math.abs(percentage).toFixed(1)}%`;
};

const maxTickDecimals = 6;

/** The fewest decimals that show every step between the ticks exactly. */
const tickDecimals = (ticks: { value: number }[], minimum: number, scale = 1) => {
    const step = ticks.length > 1 ? Math.abs(ticks[1].value - ticks[0].value) * scale : 0;

    let decimals = minimum;
    while (decimals < maxTickDecimals && Math.abs(step - Number(step.toFixed(decimals))) > step * 1e-6) decimals++;

    return decimals;
};

const formatPercentageTick = (fraction: number, decimals: number) => `${(fraction * 100).toFixed(decimals)}%`;

export const returnSpan = (isAnnualised: boolean) => isAnnualised ? "p.a." : "total";

export const returnLabel = (isAnnualised: boolean, basis: PerformanceBasis) => {
    if (basis === "Nominal") return returnSpan(isAnnualised);

    return isAnnualised ? "p.a. real" : "real, total";
};

export const reinvestedShare = (dividends: number, reinvested: number) => dividends > 0 && reinvested > 0 ? `${Math.round(reinvested / dividends * 100)}%` : undefined;

/** Turns a quarter such as "2026-Q3" into "Sep quarter 2026". */
export const formatCpiQuarter = (quarter: string) => {
    const [year, number] = quarter.split("-Q");

    return `${["Mar", "Jun", "Sep", "Dec"][Number(number) - 1]} quarter ${year}`;
};

export interface InstrumentGroup {
    class: InvestmentClass;
    instruments: InstrumentPerformance[];
}

export const groupByClass = (instruments: InstrumentPerformance[]): InstrumentGroup[] =>
    investmentClasses
        .map(c => ({ class: c, instruments: instruments.filter(i => i.class === c) }))
        .filter(g => g.instruments.length > 0);

export interface ClassValues {
    class: InvestmentClass;
    values: (number | null)[];
}

const monthOf = (date: string) => date.slice(0, 7);

/** Lines up each class's growth on one axis of months, with nulls outside the months it covers. */
export const growthLines = (growth: GrowthSeries[]): { months: string[], lines: ClassValues[] } => {
    const dataMonths = growth.flatMap(g => g.points.map(p => monthOf(p.month))).sort();
    if (dataMonths.length === 0) return { months: [], lines: [] };

    const months = monthsBetween(dataMonths[0], dataMonths[dataMonths.length - 1]);

    const lines = investmentClasses.flatMap(c => {
        const series = growth.find(g => g.class === c);
        if (!series) return [];

        const values = new Map(series.points.map(p => [monthOf(p.month), p.value]));
        return [{ class: c, values: months.map(m => values.get(m) ?? null) }];
    });

    return { months, lines };
};

export const financialYearColumns = (returns: FinancialYearReturn[]): { years: number[], columns: ClassValues[] } => {
    const years = [...new Set(returns.map(r => r.year))].sort((a, b) => a - b);

    const columns = investmentClasses
        .filter(c => returns.some(r => r.class === c))
        .map(c => ({ class: c, values: years.map(y => returns.find(r => r.class === c && r.year === y)?.return ?? null) }));

    return { years, columns };
};

/** The subset of `useChartColours()` the performance charts need. */
export interface PerformanceChartColours {
    grid: string;
    neutralTrend: string;
}

const gridColour = (colours: PerformanceChartColours, baseline: number) => (context: { tick?: { value: number } }) =>
    Math.abs((context.tick?.value ?? NaN) - baseline) < 1e-9 ? colours.neutralTrend : colours.grid;

export const growthChartData = (growth: GrowthSeries[], colours: InvestmentClassColours): ChartData<"line", (number | null)[], string> => {
    const { months, lines } = growthLines(growth);

    return {
        labels: months.map(m => formatMonthRange(m, m)),
        datasets: lines.map(line => ({
            label: line.class,
            data: line.values,
            borderColor: colours[line.class],
            backgroundColor: colours[line.class],
            borderWidth: 2,
            pointRadius: 0,
            pointHoverRadius: 4,
        })),
    };
};

export const growthChartOptions = (currencyCode: string, colours: PerformanceChartColours): ChartOptions<"line"> => ({
    responsive: true,
    maintainAspectRatio: false,
    interaction: { mode: "index", intersect: false },
    plugins: {
        legend: { position: "top" },
        tooltip: { callbacks: { label: (context) => `${context.dataset.label}: ${formatCurrency(context.parsed.y, currencyCode, 3)}` } },
    },
    scales: {
        x: { grid: { display: false }, ticks: { maxTicksLimit: 8, maxRotation: 0 } },
        y: { grid: { color: gridColour(colours, 1) }, ticks: { callback: (value, _index, ticks) => formatCurrency(Number(value), currencyCode, tickDecimals(ticks, 2)) } },
    },
});

export const financialYearChartData = (returns: FinancialYearReturn[], colours: InvestmentClassColours): ChartData<"bar", (number | null)[], string> => {
    const { years, columns } = financialYearColumns(returns);

    return {
        labels: years.map(y => `FY${y}`),
        datasets: columns.map(column => ({
            label: column.class,
            data: column.values,
            backgroundColor: colours[column.class],
            maxBarThickness: 24,
        })),
    };
};

export const financialYearChartOptions = (colours: PerformanceChartColours): ChartOptions<"bar"> => ({
    responsive: true,
    maintainAspectRatio: false,
    interaction: { mode: "index", intersect: false },
    plugins: {
        legend: { position: "top" },
        tooltip: { callbacks: { label: (context) => `${context.dataset.label}: ${formatReturn(context.parsed.y)}` } },
    },
    scales: {
        x: { grid: { display: false } },
        y: { grid: { color: gridColour(colours, 0) }, ticks: { callback: (value, _index, ticks) => formatPercentageTick(Number(value), tickDecimals(ticks, 0, 100)) } },
    },
});
