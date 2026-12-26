import { useState } from "react";
import { keepPreviousData, useQuery } from "@tanstack/react-query";
import { investmentPerformanceReportOptions } from "api/@tanstack/react-query.gen";
import type { InvestmentPerformanceReport } from "api/types.gen";
import { defaultFinancialYear, type PerformanceSearch } from "../-utils/performance";

/**
 * The report for the period and basis in the URL.
 *
 * The API needs a year for a financial year. A URL without one gets the default, which only another
 * period's report can say. That is the same whatever the basis, so changing the basis keeps the year.
 */
export const useInvestmentPerformance = ({ period, basis, year }: PerformanceSearch) => {
    const needsYear = period === "FinancialYear" && year === undefined;

    const years = useQuery({
        ...investmentPerformanceReportOptions({ query: { Period: "FiveYears", Basis: "Real" } }),
        enabled: needsYear,
    });

    const financialYear = period === "FinancialYear" ? year ?? defaultFinancialYear(years.data) : undefined;
    const hasNoYears = needsYear && !!years.data && financialYear === undefined;

    const report = useQuery({
        ...investmentPerformanceReportOptions({ query: { Period: hasNoYears ? "FiveYears" : period, Basis: basis, FinancialYear: financialYear } }),
        enabled: !needsYear || !!years.data,
        placeholderData: keepPreviousData,
    });

    const [lastLoaded, setLastLoaded] = useState<InvestmentPerformanceReport>();
    if (report.data && report.data !== lastLoaded) setLastLoaded(report.data);

    const yearsFailed = needsYear && years.isLoadingError;

    return {
        report: report.data,
        /** The last report that loaded, kept after a later one fails. */
        latestReport: report.data ?? lastLoaded ?? years.data,
        financialYear,
        isError: report.isLoadingError || yearsFailed,
        isUpdating: report.isPlaceholderData,
        retry: () => { void (yearsFailed ? years.refetch() : report.refetch()); },
    };
};
