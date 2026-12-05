import { useQuery } from "@tanstack/react-query";
import type { PagedResult, SortDirection } from "@andrewmclachlan/moo-ds";
import type { Transaction, SortDirection as GenSortDirection } from "api/types.gen";
import { searchAllTransactionsQueryKey } from "api/@tanstack/react-query.gen";
import { searchAllTransactions } from "api/sdk.gen";
import { searchMinLength } from "../-utils/searchPageSearch";

export const useSearchAllTransactions = (q: string, accountIds: string[] | undefined, pageSize: number, pageNumber: number, sortField: string, sortDirection: SortDirection) => {

    const path = { pageSize, pageNumber };

    const query = {
        Q: q,
        AccountIds: accountIds?.length ? accountIds : undefined,
        SortField: sortField || undefined,
        SortDirection: (sortDirection || "Descending") as GenSortDirection,
    };

    return useQuery({
        queryKey: searchAllTransactionsQueryKey({ path, query }),
        queryFn: async ({ signal }) => {
            const { data, headers } = await searchAllTransactions({ path, query, signal, throwOnError: true });
            return { results: data, total: Number(headers["x-total-count"] ?? 0) } as PagedResult<Transaction>;
        },
        enabled: q.trim().length >= searchMinLength,
    });
};
