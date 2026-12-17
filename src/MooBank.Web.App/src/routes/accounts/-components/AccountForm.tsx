import React from "react";
import { Button } from "@andrewmclachlan/moo-ds";
import { useForm } from "react-hook-form";
import { useNavigate } from "@tanstack/react-router";

import { Form, FormComboBox } from "@andrewmclachlan/moo-ds";

import { CurrencySelector, InstitutionSelector } from "components";
import { GroupSelector } from "components/GroupSelector";
import type { AccountType, LogicalAccount, CreateAccount } from "api/types.gen";
import { Controllers } from "models/instruments";
import { InstrumentNameHeader } from "components/InstrumentNameHeader";
import { useCreateAccount } from "../-hooks/useCreateAccount";
import { useUpdateAccount } from "../-hooks/useUpdateAccount";
import { useUser } from "hooks/useUser";
import { CurrencyInput } from "components/CurrencyInput";
import { formatDate } from "date-fns";

export const AccountForm: React.FC<{ account?: LogicalAccount, accountType?: AccountType }> = ({ account = null, accountType: initialAccountType }) => {

    const navigate = useNavigate();

    const createAccount = useCreateAccount();
    const updateAccount = useUpdateAccount();
    const { data: user } = useUser();

    const isPending = createAccount.isPending || updateAccount.isPending;

    const handleSubmit = (data: CreateAccount) => {

        if (!account) {
            createAccount.mutateAsync(data);
            navigate({ to: "/accounts" });
        } else {
            updateAccount.mutateAsync(data as any);
        }
    }

    const form = useForm<CreateAccount>({
        values: (account ?? {
            currency: user?.currency,
            accountType: initialAccountType,
        }) as CreateAccount,
        resetOptions: { keepDirtyValues: true },
    });

    if (!account) {
        form.register("institutionId", { required: "Please select an institution" });
    }

    const accountType = form.watch("accountType");

    return (
        <Form form={form} onSubmit={handleSubmit} className="instrument-form">
            {account && <InstrumentNameHeader type={account.accountType} />}
            <div className="section">
                <Form.Group groupId="name" show={!account}>
                    <Form.Label>Name</Form.Label>
                    <Form.Input type="text" required maxLength={50} />
                </Form.Group>
                <Form.Group groupId="description" >
                    <Form.Label>Description</Form.Label>
                    <Form.TextArea required maxLength={255} />
                </Form.Group>
                <Form.Group groupId="institutionId" show={!account}>
                    <Form.Label>Institution</Form.Label>
                    <InstitutionSelector accountType={accountType} />
                    {form.formState.errors.institutionId && <p className="form-error">{form.formState.errors.institutionId.message}</p>}
                </Form.Group>
                <Form.Group groupId="currency">
                    <Form.Label>Currency</Form.Label>
                    <CurrencySelector />
                </Form.Group>
                <Form.Group groupId="balance" show={!account}>
                    <Form.Label>Opening Balance</Form.Label>
                    <CurrencyInput required defaultValue={0} />
                </Form.Group>
                <Form.Group groupId="openedDate" show={!account}>
                    <Form.Label>Date Opened</Form.Label>
                    <Form.Input type="date" required defaultValue={formatDate(new Date(), 'yyyy-MM-dd')} />
                </Form.Group>
                <Form.Group groupId="groupId">
                    <Form.Label>Group</Form.Label>
                    <GroupSelector />
                </Form.Group>
                <Form.Group groupId="controller">
                    <Form.Label>Controller</Form.Label>
                    <FormComboBox items={Controllers} labelField={i => i} valueField={i => i} />
                </Form.Group>
                <Form.Group groupId="includeInBudget" className="form-check">
                    <Form.Check />
                    <Form.Label className="form-check-label">Include this account in the budget</Form.Label>
                </Form.Group>
                <Form.Group groupId="shareWithFamily" className="form-check">
                    <Form.Check />
                    <Form.Label className="form-check-label">Visible to other family members</Form.Label>
                </Form.Group>
                <Button type="submit" variant="primary" disabled={isPending}>Save</Button>
            </div>
        </Form>
    );
};
