import { useMutation, useQueryClient } from "@tanstack/react-query";
import type { PagedResult } from "@andrewmclachlan/moo-ds";
import type { Transaction, Tag } from "api/types.gen";
import { removeTag } from "api/sdk.gen";
import { useTransactionSearch } from "../-transactions/hooks/useTransactionSearch";
import { toast } from "@andrewmclachlan/moo-ds";
import { buildTransactionsQueryKey, invalidateTransactionLists, restoreTransactionPages, updateSearchTransactionLists, updateTransactionInPage } from "./transactionKeys";

// Mirror backend Transaction.UpdateOrRemoveSplit: drop the tag from the split that holds
// it; if that empties the split and there's more than one, drop the split.
const removeTagFromTransaction = (tr: Transaction, tag: Tag): Transaction => {
    let splits = tr.splits ?? [];
    const splitIndex = splits.findIndex(s => s.tags.some(t => t.id === tag.id));
    if (splitIndex !== -1) {
        const split = splits[splitIndex];
        const splitTags = split.tags.filter(t => t.id !== tag.id);
        splits = splitTags.length === 0 && splits.length > 1
            ? splits.filter((_, i) => i !== splitIndex)
            : splits.map((s, i) => i === splitIndex ? { ...s, tags: splitTags } : s);
    }

    return { ...tr, tags: tr.tags.filter(t => t.id !== tag.id), splits };
};

export const useRemoveTransactionTag = () => {

    const queryClient = useQueryClient();

    const { filter, page, pageSize, sortField, sortDirection } = useTransactionSearch();

    const { mutateAsync } = useMutation({
        mutationFn: (variables: { accountId: string, transactionId: string, tag: Tag }) =>
            removeTag({ path: { instrumentId: variables.accountId, id: variables.transactionId, tagId: variables.tag.id }, throwOnError: true }),
        onMutate: async (variables) => {

            const update = updateTransactionInPage(variables.transactionId, tr => removeTagFromTransaction(tr, variables.tag));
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
            toast.promise(mutateAsync(variables), { pending: "Removing tag", success: "Tag removed", error: "Failed to remove tag" }),
    };
}
