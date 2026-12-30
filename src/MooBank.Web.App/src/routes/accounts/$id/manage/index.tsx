import { createFileRoute } from "@tanstack/react-router";
import { useNavigate } from "@tanstack/react-router";

import { useIdParams } from "@andrewmclachlan/moo-app";
import { Icon, IconLinkButton, SectionTable } from "@andrewmclachlan/moo-ds";

import { AccountPage, useAccount } from "components";
import type { Controller, InstitutionAccount, LogicalAccount } from "api/types.gen";
import { useCloseVirtualAccount } from "routes/accounts/-hooks/useCloseVirtualAccount";
import { useReprocessTransactions } from "routes/accounts/-hooks/useReprocessTransactions";
import { useVirtualInstruments } from "routes/accounts/-hooks/useVirtualInstruments";
import { AccountForm } from "../../-components/AccountForm";
import { InstitutionAccountRow } from "./-components/InstitutionAccountRow";
import { useState } from "react";
import { InstitutionAccountEdit } from "./-components/InstitutionAccountEdit";
import { ReportTagSettings } from "./-components/ReportTagSettings";
import { ReprocessModal } from "./-components/ReprocessModal";
import type { PageAction } from "@andrewmclachlan/moo-app";

export const Route = createFileRoute("/accounts/$id/manage/")({
    component: ManageAccount,
});

function ManageAccount() {

    const reprocessTransactions = useReprocessTransactions();
    const closeVirtualAccount = useCloseVirtualAccount();
    const [showReprocessModal, setShowReprocessModal] = useState(false);
    const navigate = useNavigate();
    const id = useIdParams();

    const [showDetails, setShowDetails] = useState(false);
    const [selectedInstitutionAccount, setSelectedInstitutionAccount] = useState<InstitutionAccount>(undefined);

    const account = useAccount() as LogicalAccount;
    const { data: virtualInstruments } = useVirtualInstruments(account?.id ?? id);

    const reprocessClick = (instrumentId: string) => {
        if (!account) return;
        if (account.controller !== "Import") return;
        const openAccounts = account.institutionAccounts.filter(ia => ia.closedDate === null);
        if (openAccounts.length === 0) return;
        if (openAccounts.length === 1) {
            reprocessTransactions(instrumentId, openAccounts[0].id);
        } else {
            setShowReprocessModal(true);
        }
    }

    const getActions = (accountController: Controller) => {

        const actions: PageAction[] = [];

        if (accountController === "Import") {
            actions.push({ id: "rpt", label: "Reprocess Transactions", icon: "arrows-rotate", group: "write", onClick: () => reprocessClick(id) });
        }

        return actions;
    }

    const institutionAccountClick = (institutionAccount: InstitutionAccount) => {
        setSelectedInstitutionAccount(institutionAccount);
        setShowDetails(true);
    }

    const handleEditVirtualInstrument = (virtualInstrumentId: string) => {
        navigate({ to: `/accounts/${account?.id}/manage/virtual/${virtualInstrumentId}` });
    }

    const handleCloseVirtualInstrument = async (virtualInstrumentId: string) => {
        if (confirm("Are you sure you want to close this virtual account?")) {
            await closeVirtualAccount.mutateAsync(account?.id ?? id, virtualInstrumentId);
        }
    }

    return (
        <AccountPage title="Manage" breadcrumbs={[{ text: "Manage", route: `/accounts/${account?.id}/manage` }]} actions={getActions(account?.controller)}>
            <AccountForm key={account?.id} account={account as LogicalAccount} />
            <ReportTagSettings account={account as LogicalAccount} />
            {showReprocessModal && <ReprocessModal instrumentId={account?.id ?? id} onClose={() => setShowReprocessModal(false)} />}
            <SectionTable
                header="Bank Accounts"
                headerActions={<IconLinkButton icon="plus" size="sm" variant="primary" to={`/accounts/${id}/manage/bank/create`} aria-label="Add bank account">Add</IconLinkButton>}
                striped
                hover
            >
                <thead>
                    <tr>
                        <th>Bank</th>
                        <th>Name</th>
                        <th>Opened Date</th>
                        <th>Closed Date</th>
                        <th className="row-action column-5"></th>
                    </tr>
                </thead>
                <tbody>
                    <InstitutionAccountEdit key={selectedInstitutionAccount?.id} institutionAccount={selectedInstitutionAccount} show={showDetails} onHide={() => setShowDetails(false)} onSave={() => setShowDetails(false)} />
                    {account?.institutionAccounts.map(a => (
                        <InstitutionAccountRow key={a.id} institutionAccount={a} onClick={institutionAccountClick} />
                    ))}
                </tbody>
            </SectionTable>
            <SectionTable
                header="Virtual Accounts"
                headerActions={<IconLinkButton icon="plus" size="sm" variant="primary" to={`/accounts/${id}/manage/virtual/create`} aria-label="Add virtual account">Add</IconLinkButton>}
                striped
                hover
            >
                <thead>
                    <tr>
                        <th>Name</th>
                        <th>Description</th>
                        <th>Type</th>
                        <th className="row-action column-5"></th>
                    </tr>
                </thead>
                <tbody>
                    {virtualInstruments && virtualInstruments.map(a => (
                        <tr key={a.id}>
                            <td>{a.name}</td>
                            <td>{a.description}</td>
                            <td>{a.controller === "Virtual" ? "Virtual" : "Reserved Sum"}</td>
                            <td className="row-action">
                                <Icon icon="pen-to-square" title="Edit" onClick={() => handleEditVirtualInstrument(a.id)} />
                                <Icon icon="door-closed" title="Close" onClick={() => handleCloseVirtualInstrument(a.id)} />
                            </td>
                        </tr>
                    ))}
                </tbody>
            </SectionTable>
        </AccountPage>
    );
}
