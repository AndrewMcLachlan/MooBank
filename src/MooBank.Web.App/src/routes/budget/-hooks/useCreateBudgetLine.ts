import { useMutation, useQueryClient } from "@tanstack/react-query";
import { createBudgetLineMutation, getBudgetQueryKey } from "api/@tanstack/react-query.gen";
import type { BudgetLine } from "api/types.gen";
import { toast } from "@andrewmclachlan/moo-ds";

export const useCreateBudgetLine = () => {
    const queryClient = useQueryClient();

    const { mutateAsync } = useMutation({
        ...createBudgetLineMutation(),
        onSettled: (_data, _error, variables) => {
            queryClient.invalidateQueries({ queryKey: getBudgetQueryKey({ path: { year: variables.path!.year } }) });
        },
    });

    const create = (year: number, budgetLine: BudgetLine) => {
        toast.promise(mutateAsync({ body: budgetLine, path: { year } }), { pending: "Adding budget line", success: "Budget line added", error: "Failed to add budget line" });
    };

    return create;
};
