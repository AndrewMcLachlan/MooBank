import React, { useMemo, useState } from "react";
import { getNumberOfPages, LoadingTableRows, PageSize, Pagination, PaginationControls, PaginationTh, SectionTable, SortableTh } from "@andrewmclachlan/moo-ds";
import type { SortDirection } from "@andrewmclachlan/moo-ds";

import type { LogicalAccount, Transaction, VirtualInstrument } from "api/types.gen";
import { AccountProvider } from "components";
import { Amount } from "components/Amount";
import { useAccounts } from "hooks/useAccounts";
import { usePageInRange } from "hooks/useGridSearch";
import { TransactionDetails } from "routes/accounts/-transactions/details/TransactionDetails";
import { TransactionTagPanel } from "routes/accounts/-transactions/components/TransactionTagPanel";
import { emptyAccount } from "models/accounts";
import { formatDisplayDate } from "utils/dateFns";
import { useSearchAllTransactions } from "../-hooks/useSearchAllTransactions";

type Instrument = LogicalAccount | VirtualInstrument;

const columns = 5;

const indexInstruments = (instruments: Instrument[], map: Map<string, Instrument>) => {
    instruments?.forEach(i => {
        map.set(i.id, i);
        indexInstruments(i.virtualInstruments, map);
    });
    return map;
};

const unknownInstrument = (id: string): Instrument => ({ ...emptyAccount, id, controller: "Import" });

export const SearchTransactionList: React.FC<SearchTransactionListProps> = ({ q, accountIds, pageNumber, pageSize, sortField, sortDirection, onPageChange, onPageSizeChange, onSort }) => {

    const { data: accounts } = useAccounts();
    const instruments = useMemo(() => indexInstruments(accounts ?? [], new Map()), [accounts]);
    const instrumentFor = (id: string) => instruments.get(id) ?? unknownInstrument(id);

    const transactionsQuery = useSearchAllTransactions(q, accountIds, pageSize, pageNumber, sortField, sortDirection);
    const transactions = accounts ? transactionsQuery.data?.results : undefined;
    const total = transactionsQuery.data?.total ?? 0;
    const numberOfPages = getNumberOfPages(total, pageSize);
    usePageInRange(pageNumber, numberOfPages, !!transactionsQuery.data);

    const [selected, setSelected] = useState<Transaction>(undefined);
    const [showDetails, setShowDetails] = useState(false);
    const [detailsOpenCount, setDetailsOpenCount] = useState(0);

    const rowClick = (transaction: Transaction) => {
        setSelected(transaction);
        setDetailsOpenCount(c => c + 1);
        setShowDetails(true);
    };

    const detailsTransaction = transactions?.find(t => t.id === selected?.id) ?? selected;

    const sort = (field: string) => onSort(field, field === sortField && sortDirection === "Ascending" ? "Descending" : "Ascending");

    const pageChange = (_current: number, newPage: number) => onPageChange(newPage);

    return (
        <>
            {detailsTransaction &&
                <AccountProvider account={instrumentFor(detailsTransaction.accountId)}>
                    <TransactionDetails key={detailsOpenCount} transaction={detailsTransaction} show={showDetails} onHide={() => setShowDetails(false)} onSave={() => setShowDetails(false)} />
                </AccountProvider>
            }
            <SectionTable className="search-transactions">
                <thead>
                    <tr>
                        <SortableTh field="TransactionTime" sortField={sortField} sortDirection={sortDirection} onSort={sort}>Date</SortableTh>
                        <SortableTh field="AccountName" sortField={sortField} sortDirection={sortDirection} onSort={sort}>Account</SortableTh>
                        <SortableTh field="Description" sortField={sortField} sortDirection={sortDirection} onSort={sort}>Description</SortableTh>
                        <SortableTh field="Amount" sortField={sortField} sortDirection={sortDirection} onSort={sort}>Amount</SortableTh>
                        <PaginationTh pageNumber={pageNumber} numberOfPages={numberOfPages} onChange={pageChange}>Tags</PaginationTh>
                    </tr>
                </thead>
                <tbody>
                    {transactions?.map(t => {
                        const instrument = instrumentFor(t.accountId);
                        return (
                            <AccountProvider key={t.id} account={instrument}>
                                <tr className="clickable transaction-row" onClick={() => rowClick(t)} title={t.notes}>
                                    <td className="search-transaction-date">{formatDisplayDate(t.transactionTime)}</td>
                                    <td className="search-transaction-account">{instrument.name}</td>
                                    <td className="description">{t.description}</td>
                                    <td className="transaction-amount"><Amount amount={t.amount} minus negativeColour /></td>
                                    <TransactionTagPanel as="td" transaction={t} />
                                </tr>
                            </AccountProvider>
                        );
                    })}
                    {transactions?.length === 0 && <tr><td colSpan={columns} className="search-empty">No matching transactions</td></tr>}
                    {!transactions && <LoadingTableRows rows={pageSize} cols={columns} />}
                </tbody>
                <tfoot>
                    <tr>
                        <td colSpan={2} className="page-totals">Page {pageNumber} of {numberOfPages} ({total} transactions)</td>
                        <td colSpan={columns - 2}>
                            <PaginationControls>
                                <PageSize value={pageSize} onChange={onPageSizeChange} />
                                <Pagination pageNumber={pageNumber} numberOfPages={numberOfPages} onChange={pageChange} />
                            </PaginationControls>
                        </td>
                    </tr>
                </tfoot>
            </SectionTable>
        </>
    );
};

export interface SearchTransactionListProps {
    q: string;
    accountIds?: string[];
    pageNumber: number;
    pageSize: number;
    sortField: string;
    sortDirection: SortDirection;
    onPageChange: (page: number) => void;
    onPageSizeChange: (pageSize: number) => void;
    onSort: (field: string, direction: SortDirection) => void;
}
