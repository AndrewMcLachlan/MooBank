import { useMutation, useQueryClient } from "@tanstack/react-query";
import { createGroupMutation, getAllGroupsQueryKey } from "api/@tanstack/react-query.gen";
import type { Group } from "api/types.gen";
import { toast } from "@andrewmclachlan/moo-ds";

export const useCreateGroup = () => {
    const queryClient = useQueryClient();

    const { mutateAsync, ...rest } = useMutation({
        ...createGroupMutation(),
        onSettled: () => {
            queryClient.invalidateQueries({ queryKey: getAllGroupsQueryKey() });
        },
    });

    return {
        mutateAsync: (group: Group) =>
            toast.promise(mutateAsync({ body: { name: group.name, description: group.description ?? "", showTotal: group.showTotal, colour: group.colour } }), { pending: "Adding group", success: "Group added", error: "Failed to add group" }),
        ...rest,
    };
};
