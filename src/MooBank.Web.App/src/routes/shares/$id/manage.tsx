import React from "react";
import { createFileRoute } from "@tanstack/react-router";
import { Button } from "@andrewmclachlan/moo-ds";
import type { StockHolding } from "api/types.gen";
import { StockHoldingPage } from "../-components/StockHoldingPage";
import { useStockHolding } from "../-components/StockHoldingProvider";

import { Form } from "@andrewmclachlan/moo-ds";

import { useUpdateStockHolding } from "../-hooks/useUpdateStockHolding";
import { GroupSelector } from "components/GroupSelector";
import { useForm } from "react-hook-form";
import { CurrencyInput, InstrumentNameHeader } from "components";

export const Route = createFileRoute("/shares/$id/manage")({
    component: ManageStockHolding,
});

function ManageStockHolding() {

    const updateStockHolding = useUpdateStockHolding();

    const stockHolding = useStockHolding();

    const handleSubmit = (data: StockHolding) => {
        updateStockHolding.mutateAsync(data);
    }

    const form = useForm({ values: stockHolding, resetOptions: { keepDirtyValues: true } });

    if (!stockHolding) return null;

    return (
        <StockHoldingPage title="Manage" breadcrumbs={[{ text: "Manage", route: `/shares/${stockHolding.id}/manage` }]}>
            <Form form={form} onSubmit={handleSubmit} className="instrument-form">
                <InstrumentNameHeader type="Shares" />
                <div className="section">
                    <Form.Group groupId="description">
                        <Form.Label>Description</Form.Label>
                        <Form.TextArea required maxLength={255} />
                    </Form.Group>
                    <Form.Group groupId="symbol">
                        <Form.Label>Symbol</Form.Label>
                        <Form.Input required maxLength={3} readOnly />
                    </Form.Group>
                    <Form.Group groupId="currentPrice">
                        <Form.Label>Current Price</Form.Label>
                        <CurrencyInput required />
                    </Form.Group>
                    <Form.Group groupId="groupId">
                        <Form.Label>Group</Form.Label>
                        <GroupSelector />
                    </Form.Group>
                    <Form.Group groupId="shareWithFamily" className="form-check">
                        <Form.Check />
                        <Form.Label className="form-check-label">Visible to other family members</Form.Label>
                    </Form.Group>
                    <Button type="submit" variant="primary" disabled={updateStockHolding.isPending}>Save</Button>
                </div>
            </Form>
        </StockHoldingPage>
    );
}
