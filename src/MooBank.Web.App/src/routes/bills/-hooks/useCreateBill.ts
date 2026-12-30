import { useMutation, useQueryClient } from "@tanstack/react-query";
import {
    createBillMutation,
    getAllBillsQueryKey,
    getBillsForAnAccountQueryKey,
    getBillAccountsQueryKey,
} from "api/@tanstack/react-query.gen";
import type { CreateBill } from "models/bills";
import { toast } from "@andrewmclachlan/moo-ds";

export const useCreateBill = () => {
    const queryClient = useQueryClient();

    const { mutateAsync, ...rest } = useMutation({
        ...createBillMutation(),
        onSettled: (_data, _error, variables) => {
            queryClient.invalidateQueries({ queryKey: getAllBillsQueryKey({ query: {} as any }) });
            queryClient.invalidateQueries({ queryKey: getBillsForAnAccountQueryKey({ path: { instrumentId: (variables as any).path!.instrumentId } }) });
            queryClient.invalidateQueries({ queryKey: getBillAccountsQueryKey() });
        },
    });

    return {
        mutateAsync: (accountId: string, bill: CreateBill) =>
            toast.promise(mutateAsync({ body: bill as any, path: { instrumentId: accountId } } as any), { pending: "Adding bill", success: "Bill added", error: "Failed to add bill" }),
        ...rest,
    };
};
