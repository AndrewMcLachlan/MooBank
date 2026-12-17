import React from "react";
import { Link } from "@tanstack/react-router";
import { Icon, LinkBox } from "@andrewmclachlan/moo-ds";
import type { AccountType } from "api/types.gen";
import { ResponsiveDialog } from "components/ResponsiveDialog";
import { accountTypeHues } from "utils/accountTypeHues";
import { accountTypeIcons } from "utils/accountTypeIcons";

interface AccountOption {
    type: AccountType | "Shares" | "Asset";
    label: string;
    description: string;
    to?: string;
}

interface AccountOptionGroup {
    title: string;
    options: AccountOption[];
}

const accountOptionGroups: AccountOptionGroup[] = [
    {
        title: "Banking",
        options: [
            { type: "Transaction", label: "Bank account", description: "Everyday spending and income" },
            { type: "Savings", label: "Savings", description: "Money set aside, earning interest" },
            { type: "Credit", label: "Credit card", description: "Purchases and repayments" },
            { type: "Mortgage", label: "Mortgage", description: "A home or investment property loan" },
            { type: "Loan", label: "Loan", description: "Car, personal and other loans" },
        ],
    },
    {
        title: "Investments and assets",
        options: [
            { type: "Superannuation", label: "Super", description: "Retirement savings" },
            { type: "Investment", label: "Investment", description: "An account with a broker or fund" },
            { type: "Shares", label: "Shares", description: "A single holding, tracked by price", to: "/shares/create" },
            { type: "Asset", label: "Asset", description: "Property, vehicles and valuables", to: "/assets/create" },
        ],
    },
];

export interface AddAccountDialogProps {
    show: boolean;
    onHide: () => void;
}

export const AddAccountDialog: React.FC<AddAccountDialogProps> = ({ show, onHide }) => (
    <ResponsiveDialog show={show} onHide={onHide} size="xl" className="add-account-dialog" aria-label="Add Account">
        <ResponsiveDialog.Body>
            {accountOptionGroups.map(({ title, options }) =>
                <div key={title} className="add-account-group">
                    <h3>{title}</h3>
                    <div className="add-account-types">
                        {options.map(({ type, label, description, to }) =>
                            <Link
                                key={type}
                                to={to ?? "/accounts/create"}
                                search={(to ? undefined : { type }) as any}
                                style={{ "--tile-hue": `var(--hue-${accountTypeHues[type]})` } as React.CSSProperties}
                                onClick={onHide}
                            >
                                <LinkBox image={<Icon icon={accountTypeIcons[type]} />}>
                                    {label}
                                    <span className="account-type-description">{description}</span>
                                </LinkBox>
                            </Link>
                        )}
                    </div>
                </div>
            )}
        </ResponsiveDialog.Body>
    </ResponsiveDialog>
);
