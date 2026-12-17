import React from "react";
import { Button } from "@andrewmclachlan/moo-ds";
import { useMatchRoute, useParams } from "@tanstack/react-router";
import { Form } from "@andrewmclachlan/moo-ds";
import type { VirtualInstrument } from "api/types.gen";
import { useUpdateVirtualInstrument } from "routes/accounts/-hooks/useUpdateVirtualInstrument";
import { useVirtualInstrument } from "routes/accounts/-hooks/useVirtualInstrument";
import { AccountPage, InstrumentNameHeader } from "components";
import { RecurringTransactions } from "./RecurringTransactions";
import { useForm } from "react-hook-form";

export const ManageVirtualAccount = () => {

    const { id, virtualId } = useParams({ strict: false });

    const { data: account } = useVirtualInstrument(id, virtualId);

    const matchRoute = useMatchRoute();
    const isDirect = matchRoute({ to: "/accounts/$id/virtual/$virtualId/manage" });

    const updateVirtualInstrument = useUpdateVirtualInstrument();

    const handleSubmit = (data: VirtualInstrument) => {

        updateVirtualInstrument(id, data);
    }

    const form = useForm({ values: account, resetOptions: { keepDirtyValues: true } });

    const breadcrumbs = isDirect ?
        [{ text: "Manage", route: `/accounts/${id}/virtual/${virtualId}/manage` }] :
        [{ text: "Manage", route: `/accounts/${id}/manage` }, { text: account?.name, route: `/accounts/${id}/manage/virtual/${virtualId}` }]

    return (
        <AccountPage title="Manage Virtual Account" breadcrumbs={breadcrumbs}>
            <Form form={form} onSubmit={handleSubmit} className="instrument-form">
                {account && <InstrumentNameHeader type={account.controller === "Virtual" ? "Virtual" : "Reserved Sum"} />}
                <div className="section">
                    <Form.Group groupId="description" >
                        <Form.Label >Description</Form.Label>
                        <Form.TextArea required maxLength={255} />
                    </Form.Group>
                    <Button type="submit" variant="primary">Save</Button>
                </div>
            </Form>
            { account && account.controller === "Virtual" &&
            <RecurringTransactions account={account} />
}
        </AccountPage>
    );
}

ManageVirtualAccount.displayName = "MamageVirtualAccount";
