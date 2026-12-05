import { createFileRoute } from "@tanstack/react-router";
import { useQuery } from "@tanstack/react-query";
import { Page } from "@andrewmclachlan/moo-app";
import { ComboBox, Section } from "@andrewmclachlan/moo-ds";

import { searchOptions } from "api/@tanstack/react-query.gen";
import type { TransactionAccountMatch } from "api/types.gen";
import { useGridPageSize, useGridSearch } from "hooks/useGridSearch";
import { SearchMatches } from "./-components/SearchMatches";
import { SearchTransactionList } from "./-components/SearchTransactionList";
import { defaultSearchPageSize, defaultSearchSortDirection, defaultSearchSortField, searchMinLength, searchPageMatchLimit, searchPageSizeKey, validateSearchPageSearch, type SearchPageSearch } from "./-utils/searchPageSearch";

export const Route = createFileRoute("/search/")({
    validateSearch: validateSearchPageSearch,
    component: SearchPage,
});

function SearchPage() {

    const { q, accounts } = Route.useSearch();
    const searchable = q.length >= searchMinLength;

    const { page, sortField, sortDirection, setPage, setSort, setFilter } = useGridSearch<SearchPageSearch>({ sortField: defaultSearchSortField, sortDirection: defaultSearchSortDirection });
    const [pageSize, setPageSize] = useGridPageSize(searchPageSizeKey, defaultSearchPageSize);

    const { data } = useQuery({ ...searchOptions({ query: { Q: q, Limit: searchPageMatchLimit } }), enabled: searchable });

    const accountOptions = data?.transactions.accounts ?? [];
    const selectedAccounts = accountOptions.filter(a => accounts?.includes(a.instrumentId));

    return (
        <Page title="Search" breadcrumbs={[{ text: "Search", route: "/search" }]}>
            {!searchable && <Section className="search-prompt">Type at least {searchMinLength} characters in the search box to search.</Section>}
            {searchable &&
                <>
                    <SearchMatches groups={data?.groups ?? []} />
                    <Section header="Transactions" headerSize={3} className="search-transactions-section">
                        <div className="search-account-filter">
                            <ComboBox<TransactionAccountMatch>
                                id="search-accounts"
                                multiSelect
                                clearable
                                placeholder="All accounts"
                                items={accountOptions}
                                selectedItems={selectedAccounts}
                                labelField={a => a ? `${a.name} (${a.count})` : ""}
                                valueField={a => a?.instrumentId}
                                onChange={items => setFilter({ accounts: items.length ? items.map(a => a.instrumentId) : undefined })}
                            />
                        </div>
                        <SearchTransactionList q={q} accountIds={accounts} pageNumber={page} pageSize={pageSize} sortField={sortField} sortDirection={sortDirection} onPageChange={setPage} onPageSizeChange={setPageSize} onSort={setSort} />
                    </Section>
                </>
            }
        </Page>
    );
}

