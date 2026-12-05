import { useMutation, useQueryClient } from "@tanstack/react-query";
import type { PagedResult } from "@andrewmclachlan/moo-ds";
import type { Transaction } from "api/types.gen";
import type { TransactionUpdate } from "models/transactions";
import { toast } from "@andrewmclachlan/moo-ds";
import { updateTransactionMutation } from "api/@tanstack/react-query.gen";
import { useTransactionSearch } from "../-transactions/hooks/useTransactionSearch";
import { buildTransactionsQueryKey, invalidateTransactionLists, restoreTransactionPages, updateSearchTransactionLists, updateTransactionInPage } from "./transactionKeys";

const applyTransactionUpdate = (tr: Transaction, body: TransactionUpdate): Transaction => ({
    ...tr,
    notes: body.notes,
    splits: body.splits,
    excludeFromReporting: body.excludeFromReporting,
    tags: body.splits.flatMap(s => s.tags),
});

export const useUpdateTransaction = () => {

    const queryClient = useQueryClient();

    const { filter, page, pageSize, sortField, sortDirection } = useTransactionSearch();

    const { mutateAsync, ...rest } = useMutation({
        ...updateTransactionMutation(),
        onMutate: async (variables) => {

            const body = variables.body as TransactionUpdate;
            const update = updateTransactionInPage((variables as any).path!.id, tr => applyTransactionUpdate(tr, body));
            const searchSnapshot = await updateSearchTransactionLists(queryClient, update);

            const queryKey = buildTransactionsQueryKey((variables as any).path!.instrumentId, filter, pageSize, page, sortField, sortDirection);
            await queryClient.cancelQueries({ queryKey });

            const previous = queryClient.getQueryData<PagedResult<Transaction>>(queryKey);
            if (!previous?.results) return { queryKey, previous: undefined, searchSnapshot };

            queryClient.setQueryData<PagedResult<Transaction>>(queryKey, update(previous));

            return { queryKey, previous, searchSnapshot };
        },
        onError: (_error, _variables, context: any) => {
            if (context?.previous) {
                queryClient.setQueryData(context.queryKey, context.previous);
            }
            restoreTransactionPages(queryClient, context?.searchSnapshot);
        },
        onSettled: () => invalidateTransactionLists(queryClient),
    });

    return {
        mutateAsync: (accountId: string, transactionId: string, transaction: TransactionUpdate) =>
            toast.promise(mutateAsync({ body: transaction as any, path: { instrumentId: accountId, id: transactionId } } as any), { pending: "Updating transaction", success: "Transaction updated", error: "Failed to update transaction" }),
        ...rest,
    };
};
