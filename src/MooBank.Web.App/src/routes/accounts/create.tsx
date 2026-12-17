import { createFileRoute, redirect } from "@tanstack/react-router";
import { Page } from "@andrewmclachlan/moo-app";
import type { AccountType } from "api/types.gen";
import { AccountTypes } from "models/accounts";
import { AccountForm } from "./-components/AccountForm";

export interface CreateAccountSearch {
    type?: AccountType;
}

export const Route = createFileRoute("/accounts/create")({
    validateSearch: (search: Record<string, unknown>): CreateAccountSearch => ({
        type: AccountTypes.find(t => t !== "NotSet" && t === search.type),
    }),
    beforeLoad: ({ search }) => {
        if (!search.type) {
            throw redirect({ to: "/accounts" } as any);
        }
    },
    component: CreateAccount,
});

function CreateAccount() {

    const { type } = Route.useSearch();

    return (
        <Page title="Create Account" breadcrumbs={[{ text: "Accounts", route: "/accounts" }, { text: "Create Account", route: "/accounts/create" }]}>
            <AccountForm accountType={type} />
        </Page>
    );
}
