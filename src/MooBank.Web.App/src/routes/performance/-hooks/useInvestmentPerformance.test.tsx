import type { PropsWithChildren } from "react";
import { describe, it, expect, vi, beforeEach } from "vitest";
import { act, renderHook, waitFor } from "@testing-library/react";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { investmentPerformanceReport } from "api/sdk.gen";
import type { PerformanceSearch } from "../-utils/performance";
import { useInvestmentPerformance } from "./useInvestmentPerformance";

vi.mock("api/sdk.gen", async (importOriginal) => ({ ...await importOriginal<typeof import("api/sdk.gen")>(), investmentPerformanceReport: vi.fn() }));

const api = vi.mocked(investmentPerformanceReport);

/** Answers with the query it was asked, so a test can tell which report is showing. */
const respondWith = (availableFinancialYears: number[]) =>
    api.mockImplementation((async (options: any) => ({ data: { availableFinancialYears, total: { end: "2026-06-30" }, query: options.query } })) as any);

const renderReport = (initialProps: PerformanceSearch) => {
    const client = new QueryClient({ defaultOptions: { queries: { retry: false } } });
    const wrapper = ({ children }: PropsWithChildren) => <QueryClientProvider client={client}>{children}</QueryClientProvider>;

    return renderHook((search: PerformanceSearch) => useInvestmentPerformance(search), { wrapper, initialProps });
};

const shownQuery = (report: unknown) => (report as { query: unknown } | undefined)?.query;

describe("useInvestmentPerformance", () => {
    beforeEach(() => { api.mockReset(); });

    it("uses the year the total ends in when a financial year has none", async () => {
        respondWith([2024, 2025, 2026, 2027]);
        const { result } = renderReport({ period: "FinancialYear", basis: "Real" });

        await waitFor(() => expect(shownQuery(result.current.report)).toEqual({ Period: "FinancialYear", Basis: "Real", FinancialYear: 2026 }));
        expect(result.current.financialYear).toBe(2026);
    });

    it("shows five years when there are no financial years", async () => {
        respondWith([]);
        const { result } = renderReport({ period: "FinancialYear", basis: "Real" });

        await waitFor(() => expect(shownQuery(result.current.report)).toMatchObject({ Period: "FiveYears" }));
    });

    it("keeps the previous report while a changed period loads", async () => {
        respondWith([2026]);
        const { result, rerender } = renderReport({ period: "FiveYears", basis: "Real" });
        await waitFor(() => expect(result.current.report).toBeDefined());

        rerender({ period: "OneYear", basis: "Real" });

        expect(shownQuery(result.current.report)).toMatchObject({ Period: "FiveYears" });
        expect(result.current.isUpdating).toBe(true);
        await waitFor(() => expect(shownQuery(result.current.report)).toMatchObject({ Period: "OneYear" }));
        expect(result.current.isUpdating).toBe(false);
    });

    it("keeps the year while a changed basis loads", async () => {
        respondWith([2026, 2027]);
        const { result, rerender } = renderReport({ period: "FinancialYear", basis: "Real" });
        await waitFor(() => expect(result.current.report).toBeDefined());

        rerender({ period: "FinancialYear", basis: "Nominal" });

        expect(result.current.financialYear).toBe(2026);
        await waitFor(() => expect(shownQuery(result.current.report)).toEqual({ Period: "FinancialYear", Basis: "Nominal", FinancialYear: 2026 }));
    });

    it("remembers the available years after a failure, and can try again", async () => {
        respondWith([2026]);
        const { result, rerender } = renderReport({ period: "FiveYears", basis: "Real" });
        await waitFor(() => expect(result.current.report).toBeDefined());

        api.mockRejectedValue(new Error("nope"));
        rerender({ period: "OneYear", basis: "Real" });
        await waitFor(() => expect(result.current.isError).toBe(true));
        expect(result.current.latestReport.availableFinancialYears).toEqual([2026]);

        respondWith([2026]);
        act(() => { result.current.retry(); });
        await waitFor(() => expect(shownQuery(result.current.report)).toMatchObject({ Period: "OneYear" }));
        expect(result.current.isError).toBe(false);
    });

    it("can try again to find the available years", async () => {
        api.mockRejectedValue(new Error("nope"));
        const { result } = renderReport({ period: "FinancialYear", basis: "Real" });
        await waitFor(() => expect(result.current.isError).toBe(true));

        respondWith([2026]);
        act(() => { result.current.retry(); });

        await waitFor(() => expect(shownQuery(result.current.report)).toMatchObject({ FinancialYear: 2026 }));
    });

    it("reports a failure to find the available years", async () => {
        api.mockRejectedValue(new Error("nope"));
        const { result } = renderReport({ period: "FinancialYear", basis: "Real" });

        await waitFor(() => expect(result.current.isError).toBe(true));
    });
});
