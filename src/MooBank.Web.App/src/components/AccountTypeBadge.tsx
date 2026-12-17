import React from "react";
import { Badge } from "@andrewmclachlan/moo-ds";
import { accountTypeHues } from "utils/accountTypeHues";

export interface AccountTypeBadgeProps {
    type: string | null | undefined;
}

export const AccountTypeBadge: React.FC<AccountTypeBadgeProps> = ({ type }) => {
    if (!type) return null;
    const hue = accountTypeHues[type];
    if (hue) {
        return <Badge bg={hue} muted pill>{type}</Badge>;
    }
    return <Badge bg="secondary" muted pill>{type}</Badge>;
};

AccountTypeBadge.displayName = "AccountTypeBadge";
