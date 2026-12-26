import { describe, it, expect } from "vitest";
import type { InstrumentPerformance, InvestmentClass, InvestmentPerformanceReport } from "api/types.gen";
import { defaultFinancialYear, financialYearColumns, financialYearChartOptions, growthChartOptions, isNegativeReturn, formatCpiQuarter, formatReturn, groupByClass, growthLines, reinvestedShare, returnLabel, validatePerformanceSearch } from "./performance";

const instrument = (name: string, investmentClass: InvestmentClass): InstrumentPerformance => ({
    id: name,
    name,
    class: investmentClass,
    currency: "AUD",
    isMeasured: true,
    notes: [],
    value: 0,
    isAnnualised: true,
    interest: 0,
    dividends: 0,
    dividendsReinvested: 0,
});

describe("formatReturn", () => {
    it.each([
        [0.0512, "+5.1%"],
        [-0.009, "-0.9%"],
        [0, "0.0%"],
        [-0.0004, "0.0%"],
        [0.0004, "0.0%"],
        [null, "-"],
        [undefined, "-"],
    ])("formats %s as %s", (value, expected) => {
        expect(formatReturn(value)).toBe(expected);
    });
});

describe("returnLabel", () => {
    it.each([
        [true, "Real", "p.a. real"],
        [true, "Nominal", "p.a."],
        [false, "Real", "real, total"],
        [false, "Nominal", "total"],
    ] as const)("labels annualised %s, %s as %s", (isAnnualised, basis, expected) => {
        expect(returnLabel(isAnnualised, basis)).toBe(expected);
    });
});

describe("groupByClass", () => {
    it("orders the groups Cash, Shares, Super", () => {
        const groups = groupByClass([instrument("Super A", "Super"), instrument("VAS", "Shares"), instrument("Saver", "Cash"), instrument("VGS", "Shares")]);

        expect(groups.map(g => g.class)).toEqual(["Cash", "Shares", "Super"]);
        expect(groups[1].instruments.map(i => i.name)).toEqual(["VAS", "VGS"]);
    });

    it("drops empty groups", () => {
        expect(groupByClass([instrument("Super A", "Super")]).map(g => g.class)).toEqual(["Super"]);
        expect(groupByClass([])).toEqual([]);
    });
});

describe("validatePerformanceSearch", () => {
    it.each(["OneYear", "ThreeYears", "FiveYears", "SinceFirst", "FinancialYear"])("accepts the period %s", (period) => {
        expect(validatePerformanceSearch({ period }).period).toBe(period);
    });

    it.each(["Real", "Nominal"])("accepts the basis %s", (basis) => {
        expect(validatePerformanceSearch({ basis }).basis).toBe(basis);
    });

    it.each([{}, { period: "TenYears", basis: "Gross" }, { period: 5, basis: null }])("falls back to five years, real for %o", (search) => {
        expect(validatePerformanceSearch(search)).toEqual({ period: "FiveYears", basis: "Real" });
    });

    it("keeps the year for a financial year", () => {
        expect(validatePerformanceSearch({ period: "FinancialYear", year: 2025 }).year).toBe(2025);
    });

    it.each(["2025x", 2025.5, 0, 10000, null])("drops the invalid year %s", (year) => {
        expect(validatePerformanceSearch({ period: "FinancialYear", year }).year).toBeUndefined();
    });

    it("drops the year for any other period", () => {
        expect(validatePerformanceSearch({ period: "OneYear", year: 2025 }).year).toBeUndefined();
    });
});

describe("defaultFinancialYear", () => {
    const report = (end: string | null, availableFinancialYears: number[]) => ({ availableFinancialYears, total: { end } }) as InvestmentPerformanceReport;

    it.each([
        ["2026-06-30", 2026],
        ["2026-07-31", 2027],
        ["2025-12-31", 2026],
    ])("is the year containing a total ending %s", (end, expected) => {
        expect(defaultFinancialYear(report(end, [2027, 2025, 2028, 2026]))).toBe(expected);
    });

    it("is the latest available when the total's year isn't available or there is no total", () => {
        expect(defaultFinancialYear(report("2030-06-30", [2024, 2026, 2025]))).toBe(2026);
        expect(defaultFinancialYear(report(null, [2024, 2026, 2025]))).toBe(2026);
    });

    it("is undefined without any years", () => {
        expect(defaultFinancialYear(report("2026-06-30", []))).toBeUndefined();
        expect(defaultFinancialYear(undefined)).toBeUndefined();
    });
});

describe("isNegativeReturn", () => {
    it.each([[-0.009, true], [-0.0004, false], [0, false], [0.01, false]])("says %s is negative: %s", (value, expected) => {
        expect(isNegativeReturn(value)).toBe(expected);
    });
});

describe("axis labels", () => {
    const colours = { grid: "grey", neutralTrend: "black" };

    const labels = (options: unknown, values: number[]) => {
        const callback = (options as { scales: { y: { ticks: { callback: (...args: unknown[]) => string } } } }).scales.y.ticks.callback;
        return values.map((value, index) => callback(value, index, values.map(v => ({ value: v }))));
    };

    it("adds decimals to growth only when the ticks need them", () => {
        expect(labels(growthChartOptions("AUD", colours), [0.9, 1, 1.1])).toEqual(["$0.90", "$1.00", "$1.10"]);
        expect(labels(growthChartOptions("AUD", colours), [0.9975, 1, 1.0025])).toEqual(["$0.9975", "$1.0000", "$1.0025"]);
    });

    it("adds decimals to returns only when the ticks need them", () => {
        expect(labels(financialYearChartOptions(colours), [-0.05, 0, 0.05])).toEqual(["-5%", "0%", "5%"]);
        expect(labels(financialYearChartOptions(colours), [-0.0005, 0, 0.0005])).toEqual(["-0.05%", "0.00%", "0.05%"]);
    });
});

describe("formatCpiQuarter", () => {
    it.each([
        ["2026-Q1", "Mar quarter 2026"],
        ["2026-Q2", "Jun quarter 2026"],
        ["2026-Q3", "Sep quarter 2026"],
        ["2026-Q4", "Dec quarter 2026"],
    ])("formats %s as %s", (quarter, expected) => {
        expect(formatCpiQuarter(quarter)).toBe(expected);
    });
});

describe("reinvestedShare", () => {
    it("is a whole percentage of the dividends", () => {
        expect(reinvestedShare(300, 186)).toBe("62%");
    });

    it("is undefined when nothing was reinvested", () => {
        expect(reinvestedShare(300, 0)).toBeUndefined();
        expect(reinvestedShare(0, 0)).toBeUndefined();
    });
});

describe("growthLines", () => {
    it("puts lines that start and end apart on one axis with every month", () => {
        const { months, lines } = growthLines([
            { class: "Super", points: [{ month: "2025-12-31", value: 1 }, { month: "2026-01-31", value: 1.1 }] },
            { class: "Cash", points: [{ month: "2026-03-31", value: 1 }, { month: "2026-04-30", value: 0.99 }] },
        ]);

        expect(months).toEqual(["2025-12", "2026-01", "2026-02", "2026-03", "2026-04"]);
        expect(lines).toEqual([
            { class: "Cash", values: [null, null, null, 1, 0.99] },
            { class: "Super", values: [1, 1.1, null, null, null] },
        ]);
    });

    it("is empty without any series", () => {
        expect(growthLines([])).toEqual({ months: [], lines: [] });
    });
});

describe("financialYearColumns", () => {
    it("leaves a gap where a class has no return for a year", () => {
        expect(financialYearColumns([
            { year: 2025, class: "Super", return: 0.08 },
            { year: 2024, class: "Super", return: -0.02 },
            { year: 2025, class: "Cash", return: 0.01 },
        ])).toEqual({
            years: [2024, 2025],
            columns: [
                { class: "Cash", values: [null, 0.01] },
                { class: "Super", values: [-0.02, 0.08] },
            ],
        });
    });
});
