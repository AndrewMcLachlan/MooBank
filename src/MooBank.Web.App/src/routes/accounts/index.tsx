import React, { useState } from "react";
import { createFileRoute } from "@tanstack/react-router";

import { AccountList } from "../../components";
import { Page } from "@andrewmclachlan/moo-app";
import { AddAccountDialog } from "./-components/AddAccountDialog";

export const Route = createFileRoute("/accounts/")({
    component: Accounts,
});

function Accounts() {

    const [showAddAccount, setShowAddAccount] = useState(false);

    return (
        <Page title="Accounts" breadcrumbs={[{ text: "Accounts", route: "/accounts" }]} actions={[
                { id: "add-account", label: "Add Account", icon: "plus", variant: "primary", onClick: () => setShowAddAccount(true) },
            ]}>
            <AccountList />
            <AddAccountDialog show={showAddAccount} onHide={() => setShowAddAccount(false)} />
        </Page>
    );
}
