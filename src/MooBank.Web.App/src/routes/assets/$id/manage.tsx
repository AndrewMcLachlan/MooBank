import React from "react";
import { Button } from "@andrewmclachlan/moo-ds";
import { createFileRoute } from "@tanstack/react-router";

import { Form } from "@andrewmclachlan/moo-ds";

import type { Asset } from "api/types.gen";
import { AssetPage } from "../-components/AssetPage";
import { useAsset } from "../-components/AssetProvider";

import { useUpdateAsset } from "../-hooks/useUpdateAsset";
import { GroupSelector } from "components/GroupSelector";
import { useForm } from "react-hook-form";
import { CurrencyInput, InstrumentNameHeader } from "components";

export const Route = createFileRoute("/assets/$id/manage")({
    component: ManageAsset,
});

function ManageAsset() {

    const updateAsset = useUpdateAsset();

    const asset = useAsset();

    const handleSubmit = (data: Asset) => {
        updateAsset.mutateAsync(data);
    }

    const form = useForm({ values: asset, resetOptions: { keepDirtyValues: true } });

    return (
        <AssetPage title="Manage" breadcrumbs={[{ text: "Manage", route: `/assets/${asset?.id}/manage` }]}>
            <Form form={form} onSubmit={handleSubmit} className="instrument-form">
                <InstrumentNameHeader type="Asset" />
                <div className="section">
                    <Form.Group groupId="description" >
                        <Form.Label>Description</Form.Label>
                        <Form.TextArea required maxLength={255} />
                    </Form.Group>
                    <Form.Group groupId="purchasePrice" >
                        <Form.Label>Purchase Price</Form.Label>
                        <CurrencyInput required />
                    </Form.Group>
                    <Form.Group groupId="currentBalance" >
                        <Form.Label>Current Value</Form.Label>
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
                    <Button type="submit" variant="primary" disabled={updateAsset.isPending}>Save</Button>
                </div>
            </Form>
        </AssetPage>
    );
}
