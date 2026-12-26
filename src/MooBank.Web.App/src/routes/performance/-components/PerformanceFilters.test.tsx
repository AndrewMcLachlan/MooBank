import type { PropsWithChildren } from "react";
import { describe, it, expect, vi } from "vitest";
import { render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { LinkProvider } from "@andrewmclachlan/moo-ds";
import type { InvestmentPerformanceReport } from "api/types.gen";
import type { PerformanceSearch } from "../-utils/performance";
import { PerformanceFilters } from "./PerformanceFilters";

const report = (availableFinancialYears: number[], end: string): InvestmentPerformanceReport => ({
    cpiTo: "2026-Q3",
    availableFinancialYears,
    total: { start: "2021-06-30", end, value: 0, notMeasured: 0, isAnnualised: true, interest: 0, dividends: 0, dividendsReinvested: 0 },
    classes: [],
    growth: [],
    financialYears: [],
    instruments: [],
});

const wrapper = ({ children }: PropsWithChildren) => (
    <LinkProvider LinkComponent={({ children: content }) => <a>{content}</a>} NavLinkComponent={({ children: content }) => <a>{content}</a>}>
        {children}
    </LinkProvider>
);

const renderFilters = (availableYears: number[], search: PerformanceSearch = { period: "FiveYears", basis: "Nominal" }, end = "2026-06-30") => {
    const onChange = vi.fn();
    render(<PerformanceFilters search={search} financialYear={search.year} cpiTo="2026-Q3" latestReport={report(availableYears, end)} onChange={onChange} />, { wrapper });
    return onChange;
};

describe("PerformanceFilters", () => {
    it("updates the period and keeps the basis", async () => {
        const onChange = renderFilters([2025, 2026]);

        await userEvent.click(screen.getByRole("button", { name: "1Y" }));

        expect(onChange).toHaveBeenCalledExactlyOnceWith({ period: "OneYear", basis: "Nominal" });
    });

    it("selects the year the total ends in with FY", async () => {
        const onChange = renderFilters([2024, 2027, 2026, 2025]);
        expect(screen.queryByRole("combobox", { name: "Financial year" })).toBeNull();

        await userEvent.click(screen.getByRole("button", { name: "FY" }));

        expect(onChange).toHaveBeenCalledExactlyOnceWith({ period: "FinancialYear", basis: "Nominal", year: 2026 });
    });

    it("selects the latest available year with FY when the total's isn't available", async () => {
        const onChange = renderFilters([2024, 2025], undefined, "2026-06-30");

        await userEvent.click(screen.getByRole("button", { name: "FY" }));

        expect(onChange).toHaveBeenCalledExactlyOnceWith({ period: "FinancialYear", basis: "Nominal", year: 2025 });
    });

    it("shows the inflation quarter but no dates", () => {
        renderFilters([2026]);

        expect(screen.getByText("CPI to Sep quarter 2026")).toBeInTheDocument();
        expect(screen.queryByText(/Jun 2026/)).toBeNull();
    });

    it("changes the year", async () => {
        const onChange = renderFilters([2024, 2025, 2026], { period: "FinancialYear", basis: "Real", year: 2026 });

        await userEvent.selectOptions(screen.getByRole("combobox", { name: "Financial year" }), "FY2024");

        expect(onChange).toHaveBeenCalledExactlyOnceWith({ period: "FinancialYear", basis: "Real", year: 2024 });
    });

    it("hides FY when there are no available years", () => {
        renderFilters([]);

        expect(screen.queryByRole("button", { name: "FY" })).toBeNull();
        expect(screen.getByRole("button", { name: "5Y" })).toBeInTheDocument();
    });
});
