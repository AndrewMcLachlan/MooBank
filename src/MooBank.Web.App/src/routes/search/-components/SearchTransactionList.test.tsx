import { beforeEach, describe, expect, it, vi } from "vitest";
import { act, render, renderHook, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import type { PagedResult } from "@andrewmclachlan/moo-ds";
import type { LogicalAccount, Tag, Transaction } from "api/types.gen";
import { emptyAccount } from "models/accounts";

const mocks = vi.hoisted(() => ({ searchAllTransactions: vi.fn(), getAccounts: vi.fn(), getTags: vi.fn(), addTag: vi.fn(), deleteTransaction: vi.fn(), navigate: vi.fn() }));

vi.mock("api/sdk.gen", () => ({ searchAllTransactions: mocks.searchAllTransactions, getAccounts: mocks.getAccounts, getTags: mocks.getTags, addTag: mocks.addTag, deleteTransaction: mocks.deleteTransaction }));
vi.mock("@tanstack/react-router", () => ({ useNavigate: () => mocks.navigate, useSearch: () => ({}) }));

import { invalidateTransactionLists } from "routes/accounts/-hooks/transactionKeys";
import { searchAllTransactionsQueryKey } from "api/@tanstack/react-query.gen";
import { useAddTransactionTag } from "routes/accounts/-hooks/useAddTransactionTag";
import { useDeleteTransaction } from "routes/accounts/-hooks/useDeleteTransaction";
import { SearchTransactionList, type SearchTransactionListProps } from "./SearchTransactionList";

const accounts: LogicalAccount[] = [
    { ...emptyAccount, id: "acc-1", name: "Everyday", controller: "Import", virtualInstruments: [
        { ...emptyAccount, id: "virt-1", parentId: "acc-1", name: "Holiday Fund", controller: "Virtual", virtualInstruments: [] },
    ] },
    { ...emptyAccount, id: "acc-2", name: "Credit Card", controller: "Import" },
];

const transaction = (id: string, accountId: string, description: string): Transaction => ({
    id, accountId, description, amount: -120, netAmount: -120, excludeFromReporting: false, transactionTime: "2026-11-02T10:00:00", transactionType: "Debit", tags: [], splits: [], offsetFor: [],
} as Transaction);

const results = [transaction("t1", "acc-2", "PLUMBER PTY LTD"), transaction("t2", "virt-1", "Plumber deposit")];

const renderList = (props: Partial<SearchTransactionListProps> = {}) => {
    const client = new QueryClient({ defaultOptions: { queries: { retry: false } } });
    const handlers = { onPageChange: vi.fn(), onPageSizeChange: vi.fn(), onSort: vi.fn() };
    render(
        <QueryClientProvider client={client}>
            <SearchTransactionList q="plumber" pageNumber={1} pageSize={50} sortField="TransactionTime" sortDirection="Descending" {...handlers} {...props} />
        </QueryClientProvider>
    );
    return { client, ...handlers, user: userEvent.setup() };
};

beforeEach(() => {
    vi.clearAllMocks();
    mocks.searchAllTransactions.mockResolvedValue({ data: results, headers: { "x-total-count": "120" } });
    mocks.getAccounts.mockResolvedValue({ data: accounts });
    mocks.getTags.mockResolvedValue({ data: [] });
});

const rowFor = async (description: string) => (await screen.findByText(description)).closest("tr");

describe("SearchTransactionList", () => {

    /** Given search results across a real and a virtual account, When rendered, Then each row shows its account name from useAccounts. */
    it("renders the account column from the accounts list", async () => {
        renderList();

        expect(within(await rowFor("PLUMBER PTY LTD")).getByText("Credit Card")).toBeInTheDocument();
        expect(within(await rowFor("Plumber deposit")).getByText("Holiday Fund")).toBeInTheDocument();
    });

    /** Given a term, accounts and grid state, When rendered, Then the search endpoint is called with them. */
    it("requests the search endpoint with the term, accounts and sort", async () => {
        renderList({ accountIds: ["acc-2"], pageNumber: 2, sortField: "AccountName", sortDirection: "Ascending" });

        await rowFor("PLUMBER PTY LTD");
        expect(mocks.searchAllTransactions.mock.lastCall[0].path).toEqual({ pageSize: 50, pageNumber: 2 });
        expect(mocks.searchAllTransactions.mock.lastCall[0].query).toEqual({ Q: "plumber", AccountIds: ["acc-2"], SortField: "AccountName", SortDirection: "Ascending" });
    });

    /** Given a term under two characters, When rendered, Then no request is made. */
    it("does not search below two characters", async () => {
        renderList({ q: "p" });

        await waitFor(() => expect(mocks.getAccounts).toHaveBeenCalled());
        expect(mocks.searchAllTransactions).not.toHaveBeenCalled();
    });

    /** Given a rendered row, When it is clicked, Then the transaction details open for it. */
    it("opens the details when a row is clicked", async () => {
        const { user } = renderList();

        await user.click(await rowFor("PLUMBER PTY LTD"));

        const dialog = await screen.findByRole("dialog");
        expect(within(dialog).getByText("Transaction")).toBeInTheDocument();
        expect(within(dialog).getByText("PLUMBER PTY LTD")).toBeInTheDocument();
    });

    /** Given an imported account's transaction, When the details open, Then delete is not offered (the row's account context applies). */
    it("provides the row's account to the details", async () => {
        const { user } = renderList();

        await user.click(await rowFor("PLUMBER PTY LTD"));
        const imported = await screen.findByRole("dialog");
        expect(within(imported).queryByRole("button", { name: "Delete" })).not.toBeInTheDocument();
    });

    /** Given a virtual account's transaction, When the details open, Then delete is offered. */
    it("provides a virtual account to the details", async () => {
        const { user } = renderList();

        await user.click(await rowFor("Plumber deposit"));
        expect((await screen.findAllByRole("button", { name: "Delete" })).length).toBeGreaterThan(0);
    });

    /** Given 120 results at 50 per page, When page 2 is chosen, Then onPageChange is called with 2. */
    it("pages to page 2", async () => {
        const { user, onPageChange } = renderList();

        await rowFor("PLUMBER PTY LTD");
        expect(screen.getByText("Page 1 of 3 (120 transactions)")).toBeInTheDocument();

        await user.click(screen.getAllByText("2")[0]);

        expect(onPageChange).toHaveBeenCalledWith(2);
    });

    /** Given a sortable header, When it is clicked, Then onSort is called with that field ascending. */
    it("sorts by account", async () => {
        const { user, onSort } = renderList();

        await rowFor("PLUMBER PTY LTD");
        await user.click(screen.getByText("Account"));

        expect(onSort).toHaveBeenCalledWith("AccountName", "Ascending");
    });

    /** Given a cached search grid, When invalidateTransactionLists runs, Then the search key is invalidated and refetched. */
    it("is invalidated with the transaction lists", async () => {
        const { client } = renderList();

        await rowFor("PLUMBER PTY LTD");
        const spy = vi.spyOn(client, "invalidateQueries");

        await invalidateTransactionLists(client);

        expect(spy).toHaveBeenCalledWith({ queryKey: [{ _id: searchAllTransactionsQueryKey({ path: { pageSize: 50, pageNumber: 1 }, query: { Q: "plumber", SortDirection: "Descending" } })[0]._id }] });
        await waitFor(() => expect(mocks.searchAllTransactions).toHaveBeenCalledTimes(2));
    });

    describe("cache writes", () => {

        const cachedPage = (client: QueryClient) => client.getQueryData<PagedResult<Transaction>>(searchAllTransactionsQueryKey({ path: { pageSize: 50, pageNumber: 1 }, query: { Q: "plumber", SortField: "TransactionTime", SortDirection: "Descending" } }));

        const hookWrapper = (client: QueryClient) => ({ children }: { children: React.ReactNode }) => <QueryClientProvider client={client}>{children}</QueryClientProvider>;

        /** Given a cached search page, When a tag is added to one of its rows, Then the cached row carries the tag in both tags and splits[0] before the server responds. */
        it("writes an added tag into the cached search page", async () => {
            mocks.addTag.mockReturnValue(new Promise(() => {}));
            const { client } = renderList();
            await rowFor("PLUMBER PTY LTD");

            const { result } = renderHook(() => useAddTransactionTag(), { wrapper: hookWrapper(client) });
            const tag = { id: 9, name: "Trades" } as Tag;
            act(() => { result.current.mutate({ accountId: "acc-2", transactionId: "t1", tag }); });

            await waitFor(() => expect(cachedPage(client).results.find(t => t.id === "t1").tags).toEqual([tag]));
            const row = cachedPage(client).results.find(t => t.id === "t1");
            expect(row.splits[0].tags).toEqual([{ id: 9, name: "Trades" }]);
            expect(cachedPage(client).results.find(t => t.id === "t2").tags).toEqual([]);
        });

        /** Given a cached search page, When adding a tag fails, Then the cached page is restored. */
        it("rolls the search page back when adding a tag fails", async () => {
            mocks.addTag.mockRejectedValue(new Error("nope"));
            const { client } = renderList();
            await rowFor("PLUMBER PTY LTD");
            mocks.searchAllTransactions.mockReturnValue(new Promise(() => {}));

            const { result } = renderHook(() => useAddTransactionTag(), { wrapper: hookWrapper(client) });
            act(() => { result.current.mutate({ accountId: "acc-2", transactionId: "t1", tag: { id: 9, name: "Trades" } as Tag }); });

            await waitFor(() => expect(mocks.addTag).toHaveBeenCalled());
            await waitFor(() => expect(cachedPage(client).results.find(t => t.id === "t1").tags).toEqual([]));
        });

        /** Given a cached search page, When one of its transactions is deleted, Then the row leaves the cached page and the total drops. */
        it("removes a deleted transaction from the cached search page", async () => {
            mocks.deleteTransaction.mockReturnValue(new Promise(() => {}));
            const { client } = renderList();
            await rowFor("PLUMBER PTY LTD");

            const { result } = renderHook(() => useDeleteTransaction(), { wrapper: hookWrapper(client) });
            act(() => { result.current.mutateAsync("acc-2", "t1"); });

            await waitFor(() => expect(cachedPage(client).results.map(t => t.id)).toEqual(["t2"]));
            expect(cachedPage(client).total).toBe(119);
        });
    });
});
