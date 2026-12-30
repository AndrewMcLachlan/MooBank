import { useMutation, useQueryClient } from "@tanstack/react-query";
import { createStockHoldingMutation, getAccountsQueryKey } from "api/@tanstack/react-query.gen";
import type { CreateStock } from "api/types.gen";
import { toast } from "@andrewmclachlan/moo-ds";

export const useCreateStockHolding = () => {

    const queryClient = useQueryClient();

    const { mutateAsync, ...rest } = useMutation({
        ...createStockHoldingMutation(),
        onSettled: () => {
            queryClient.invalidateQueries({ queryKey: getAccountsQueryKey() });
        },
    });

    return {
        mutateAsync: (account: CreateStock) =>
            toast.promise(mutateAsync({ body: account }), { pending: "Adding shares", success: "Shares added", error: "Failed to add shares" }),
        ...rest
    };
}
