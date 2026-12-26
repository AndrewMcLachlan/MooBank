import { useMutation, useQueryClient } from "@tanstack/react-query";
import { toast } from "@andrewmclachlan/moo-ds";
import { updateStockTransactionKindMutation } from "api/@tanstack/react-query.gen";
import type { StockTransactionKind } from "api/types.gen";

export const useUpdateStockTransactionKind = () => {

    const queryClient = useQueryClient();

    const { mutateAsync } = useMutation({
        ...updateStockTransactionKindMutation(),
        onSettled: () => {
            // Id-only partial key matches every cached getStockTransactions query (all pages and instruments).
            queryClient.invalidateQueries({ queryKey: [{ _id: "getStockTransactions" }] });
        }
    });

    const update = (instrumentId: string, transactionId: string, kind: StockTransactionKind) => {
        toast.promise(mutateAsync({ body: { kind } as any, path: { instrumentId, transactionId } } as any), { pending: "Updating transaction", success: "Transaction updated", error: "Failed to update transaction" });
    };

    return update;
}
