import type { SortDirection } from "@andrewmclachlan/moo-ds";

import { parsePage, parsePageSize, parseSortDirection } from "utils/gridSearch";

export interface SearchPageSearch {
    q: string;
    accounts?: string[];
    page?: number;
    pageSize?: number;
    sortField?: string;
    sortDirection?: SortDirection;
}

export const searchMinLength = 2;
export const searchPageMatchLimit = 100;
export const searchPageSizeKey = "search-transactions-page-size";
export const defaultSearchPageSize = 50;
export const defaultSearchSortField = "TransactionTime";
export const defaultSearchSortDirection: SortDirection = "Descending";

const parseAccounts = (value: unknown): string[] | undefined => {
    const source = Array.isArray(value) ? value : typeof value === "string" ? value.split(",") : [];
    const accounts = source.filter((a): a is string => typeof a === "string" && a.length > 0);
    return accounts.length ? accounts : undefined;
};

export const validateSearchPageSearch = (search: Record<string, unknown>): SearchPageSearch => {
    const result: SearchPageSearch = { q: typeof search.q === "string" ? search.q.trim() : "" };

    const accounts = parseAccounts(search.accounts);
    if (accounts) result.accounts = accounts;

    const page = parsePage(search.page);
    if (page) result.page = page;

    const pageSize = parsePageSize(search.pageSize);
    if (pageSize) result.pageSize = pageSize;

    if (typeof search.sortField === "string" && search.sortField && search.sortField !== defaultSearchSortField) result.sortField = search.sortField;

    const sortDirection = parseSortDirection(search.sortDirection);
    if (sortDirection && sortDirection !== defaultSearchSortDirection) result.sortDirection = sortDirection;

    return result;
};
