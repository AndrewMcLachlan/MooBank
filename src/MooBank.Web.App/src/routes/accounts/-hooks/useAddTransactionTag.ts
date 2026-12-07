import { useMutation, useQueryClient } from "@tanstack/react-query";
import type { PagedResult } from "@andrewmclachlan/moo-ds";
import type { Transaction, Tag } from "api/types.gen";
import { addTag } from "api/sdk.gen";
import { useTransactionSearch } from "../-transactions/hooks/useTransactionSearch";
import { emptyGuid, toast } from "@andrewmclachlan/moo-ds";
import { buildTransactionsQueryKey, invalidateTransactionLists, restoreTransactionPages, updateSearchTransactionLists, updateTransactionInPage } from "./transactionKeys";

// Mirror backend Transaction.AddOrUpdateSplit: tags live on splits, so keep splits[0] in sync
// so the detail modal — which initialises from transaction.splits — sees the new tag and
// doesn't overwrite it on save.
const addTagToTransaction = (tr: Transaction, tag: Tag): Transaction => {
    const simpleTag = { id: tag.id, name: tag.name };
    const splits = tr.splits?.length
        ? tr.splits.map((s, i) => i === 0 && !s.tags.some(t => t.id === simpleTag.id)
            ? { ...s, tags: [...s.tags, simpleTag] }
            : s)
        : [{
            id: emptyGuid,
            tags: [simpleTag],
            amount: Math.abs(tr.amount),
            offsetBy: [],
        }];

    return { ...tr, tags: [...tr.tags, tag], splits };
};

export const useAddTransactionTag = () => {

    const queryClient = useQueryClient();

    const { filter, page, pageSize, sortField, sortDirection } = useTransactionSearch();

    const { mutateAsync } = useMutation({
        mutationFn: (variables: { accountId: string, transactionId: string, tag: Tag }) =>
            addTag({ path: { instrumentId: variables.accountId, id: variables.transactionId, tagId: variables.tag.id }, throwOnError: true }),
        onMutate: async (variables) => {

            const update = updateTransactionInPage(variables.transactionId, tr => addTagToTransaction(tr, variables.tag));
            const searchSnapshot = await updateSearchTransactionLists(queryClient, update);

            const queryKey = buildTransactionsQueryKey(variables.accountId, filter, pageSize, page, sortField, sortDirection);
            await queryClient.cancelQueries({ queryKey });

            const previous = queryClient.getQueryData<PagedResult<Transaction>>(queryKey);
            if (!previous?.results) return { queryKey, previous: undefined, searchSnapshot };

            queryClient.setQueryData<PagedResult<Transaction>>(queryKey, update(previous));

            return { queryKey, previous, searchSnapshot };
        },
        onError: (_error, _variables, context) => {
            if (context?.previous) {
                queryClient.setQueryData(context.queryKey, context.previous);
            }
            restoreTransactionPages(queryClient, context?.searchSnapshot);
        },
        onSettled: () => invalidateTransactionLists(queryClient),
    });

    return {
        mutate: (variables: { accountId: string, transactionId: string, tag: Tag }) =>
            toast.promise(mutateAsync(variables), { pending: "Adding tag", success: "Tag added", error: "Failed to add tag" }),
    };
}
